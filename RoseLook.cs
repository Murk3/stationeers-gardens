using System;

namespace Murk.Gardens
{
    /// <summary>A plain colour, so that the rules below need nothing from Unity.</summary>
    internal struct Rgb
    {
        public float R, G, B;
        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }
        public static Rgb Lerp(Rgb a, Rgb b, float t)
        {
            t = Clamp01(t);
            return new Rgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
        }
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static readonly Rgb White = new Rgb(1f, 1f, 1f), Black = new Rgb(0f, 0f, 0f);
    }

    /// <summary>The gene values the rose's colour is read from, each from -1 to +1.</summary>
    internal struct RoseGenes
    {
        public float Cold;          // LowTemperatureResistance: red pigment
        public float Heat;          // HighTemperatureResistance: yellow pigment
        public float LowPressure;   // LowPressureResistance: depth, with the next
        public float HighPressure;  // HighPressureResistance
        public float GasResistance; // UndesiredGasResistance: the edge
        public float GasProduction; // GasProduction: the colour of the edge, heart and stripes
        public float Suffocation;   // SuffocationTolerance: stripes
        public float LightPerDay;   // LightPerDay: tilts the edge, heart and stripe colours, cool to warm
        public float LightTolerance;    // LightTolerance: the heart's colour
        public float DarknessTolerance; // DarknessTolerance: how strong the heart shows
        public float LowPressureTolerance, HighPressureTolerance, LowTemperatureTolerance, HighTemperatureTolerance; // for the hidden roses only
        public float DarkPerDay, UndesiredGasTolerance; // used by the poppy only
        public float DroughtTolerance, WaterUsage, GrowthSpeed; // the maple: summer leaf colour, (WaterUsage unused so far), autumn colour
    }

    /// <summary>What a rose looks like: its colours by zone, and how strongly the edge, heart and stripes show.</summary>
    internal struct RoseLook
    {
        public Rgb Body, Edge, Heart, Stripe;
        public float EdgeStrength, HeartStrength, StripeStrength;
        /// <summary>The hidden rose that the genes are closest to (0 to 1: 1 inside its core) and its name.</summary>
        public string HiddenName;
        public float HiddenNearness;
    }

    /// <summary>
    /// The rose's colour from its genes (DRAFT numbers, to be calibrated by play testing). Two pigments, red from the cold gene and yellow from the heat gene,
    /// make the body (neither is white, both is orange); the pressure genes lighten or darken it; the gas genes give an edge or a heart and stripes.
    /// Hidden roses sit where several genes are all near chosen values; the body blends toward them as the genes approach.
    /// </summary>
    internal static class RoseColours
    {
        // A hidden rose is met inside Core on every one of its genes, and felt from Approach out.
        internal const float Core = 0.15f, Approach = 0.40f;

        private static readonly Rgb YellowPigment = new Rgb(1.00f, 0.83f, 0.12f);
        private static readonly Rgb RedPigment = new Rgb(0.80f, 0.04f, 0.09f);

        // the edge and heart colour by the gas production gene, then the stripe colour
        private static readonly (float G, Rgb C)[] EdgeStops =
        {
            (-0.3f, new Rgb(1.00f, 1.00f, 1.00f)), (0.0f, new Rgb(0.95f, 0.55f, 0.65f)),
            (0.25f, new Rgb(0.85f, 0.10f, 0.15f)), (0.5f, new Rgb(0.55f, 0.03f, 0.10f)),
        };
        private static readonly (float G, Rgb C)[] StripeStops =
        {
            (-0.3f, new Rgb(1.00f, 1.00f, 1.00f)), (0.0f, new Rgb(1.00f, 0.93f, 0.70f)),
            (0.3f, new Rgb(1.00f, 0.85f, 0.15f)), (0.5f, new Rgb(1.00f, 0.55f, 0.10f)),
        };
        // the heart colour by the light tolerance gene
        private static readonly (float G, Rgb C)[] HeartStops =
        {
            (-0.3f, new Rgb(1.00f, 1.00f, 1.00f)), (0.0f, new Rgb(1.00f, 0.93f, 0.70f)),
            (0.25f, new Rgb(1.00f, 0.75f, 0.40f)), (0.5f, new Rgb(1.00f, 0.50f, 0.12f)),
        };
        // the purple family by depth (the average of the two pressure genes; high is pale)
        private static readonly (float D, Rgb C)[] PurpleStops =
        {
            (-0.5f, new Rgb(0.20f, 0.02f, 0.12f)), (-0.2f, new Rgb(0.50f, 0.10f, 0.35f)),
            (0.0f, new Rgb(0.75f, 0.45f, 0.70f)), (0.3f, new Rgb(0.72f, 0.62f, 0.85f)),
        };

        private struct Hidden
        {
            public string Name;
            public (int Gene, float Target)[] Window; // index into Read()
            public Func<RoseLook, float, RoseGenes, RoseLook> Blend;
        }

        private const int Cold = 0, Heat = 1, GasRes = 2, LowTempTol = 3, HighPressTol = 4, LowPressTol = 5, Suffocation = 6, HighTempTol = 7;

        private static float Read(RoseGenes g, int gene)
        {
            switch (gene)
            {
                case Cold: return g.Cold;
                case Heat: return g.Heat;
                case GasRes: return g.GasResistance;
                case LowTempTol: return g.LowTemperatureTolerance;
                case HighPressTol: return g.HighPressureTolerance;
                case LowPressTol: return g.LowPressureTolerance;
                case HighTempTol: return g.HighTemperatureTolerance;
                default: return g.Suffocation;
            }
        }

        private static readonly Hidden[] HiddenRoses =
        {
            new Hidden
            {
                Name = "Purple",
                Window = new[] { (Cold, 0.6f), (Heat, 0.6f), (HighTempTol, 0.4f) }, // a third gene keeps plain orange clear of it
                // lilac to near-black by depth, keeping whatever edge, heart and stripes the other genes give
                Blend = (look, w, g) => { look.Body = Rgb.Lerp(look.Body, Stops(PurpleStops, (g.LowPressure + g.HighPressure) / 2f), w); return look; },
            },
            new Hidden
            {
                Name = "Frostbite", // white, purple edge
                Window = new[] { (Cold, 0.5f), (GasRes, 0.5f), (LowTempTol, 0.4f) },
                Blend = (look, w, g) =>
                {
                    look.Body = Rgb.Lerp(look.Body, Rgb.White, w);
                    look.Edge = Rgb.Lerp(look.Edge, new Rgb(0.55f, 0.25f, 0.75f), w);
                    look.EdgeStrength = Math.Max(look.EdgeStrength, w);
                    return look;
                },
            },
            new Hidden
            {
                Name = "Copper", // tan-brown, orange edge
                Window = new[] { (Heat, 0.6f), (Cold, 0.2f), (HighPressTol, 0.5f) },
                Blend = (look, w, g) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(0.80f, 0.50f, 0.30f), w);
                    look.Edge = Rgb.Lerp(look.Edge, new Rgb(0.90f, 0.45f, 0.12f), w);
                    look.EdgeStrength = Math.Max(look.EdgeStrength, 0.7f * w);
                    return look;
                },
            },
            new Hidden
            {
                Name = "Midnight", // near-black burgundy, yellow stripes
                Window = new[] { (Cold, 0.6f), (LowPressTol, -0.5f), (Suffocation, 0.5f) },
                Blend = (look, w, g) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(0.22f, 0.02f, 0.07f), w);
                    look.Stripe = Rgb.Lerp(look.Stripe, new Rgb(1.00f, 0.85f, 0.15f), w);
                    look.StripeStrength = Math.Max(look.StripeStrength, w);
                    return look;
                },
            },
        };

        /// <summary>The rose for these genes.</summary>
        internal static RoseLook From(RoseGenes g)
        {
            float red = Pigment(g.Cold, 0.12f), yellow = Pigment(g.Heat, 0.05f); // a starting seed is a light pink with a trace of yellow
            var body = Rgb.Lerp(Rgb.White, YellowPigment, yellow);
            body = Rgb.Lerp(body, RedPigment, red * 0.9f);

            // pale is the high end of the pressure genes, which stress pushes toward; deep is the low end
            float depth = (g.LowPressure + g.HighPressure) / 2f;
            if (depth > 0f) body = Rgb.Lerp(body, Rgb.White, 0.6f * Rgb.Clamp01(depth / 0.3f));
            else body = Rgb.Lerp(body, Rgb.Black, 0.55f * Rgb.Clamp01(-depth / 0.5f) * Math.Max(red, yellow)); // only a pigmented rose darkens: a white one would go grey

            var look = new RoseLook
            {
                Body = body,
                // the light gene tilts all three from cool (violet) to warm (orange)
                Edge = Tilt(Stops(EdgeStops, g.GasProduction), g.LightPerDay), Heart = Tilt(Stops(HeartStops, g.LightTolerance), g.LightPerDay), Stripe = Tilt(Stops(StripeStops, g.GasProduction), g.LightPerDay),
                EdgeStrength = Rgb.Clamp01((g.GasResistance - 0.2f) / 0.3f),
                HeartStrength = Rgb.Clamp01((g.DarknessTolerance - 0.2f) / 0.3f),
                StripeStrength = Rgb.Clamp01((g.Suffocation - 0.4f) / 0.3f),
            };
            look.EdgeStrength *= 1f - look.StripeStrength; // stripes take the place of an edge

            // the hidden rose nearest the genes, felt more the closer they are
            int best = -1;
            float bestWeight = 0f;
            for (int i = 0; i < HiddenRoses.Length; i++)
            {
                float far = 0f;
                foreach (var (gene, target) in HiddenRoses[i].Window) far = Math.Max(far, Math.Abs(Read(g, gene) - target));
                float w = Rgb.Clamp01((Approach - far) / (Approach - Core));
                if (w > bestWeight) { bestWeight = w; best = i; }
            }
            if (best >= 0)
            {
                look.HiddenName = HiddenRoses[best].Name;
                look.HiddenNearness = bestWeight;
                look = HiddenRoses[best].Blend(look, bestWeight, g);
                look.HiddenName = HiddenRoses[best].Name;
                look.HiddenNearness = bestWeight;
            }
            return look;
        }

        /// <summary>A colour leaned toward violet (light gene below zero) or orange (above), up to 60% by +-0.5.</summary>
        private static Rgb Tilt(Rgb c, float light)
        {
            float t = Math.Min(1f, Math.Abs(light) / 0.5f) * 0.6f;
            return light < 0f ? Rgb.Lerp(c, new Rgb(0.70f, 0.20f, 0.65f), t) : Rgb.Lerp(c, new Rgb(1.00f, 0.50f, 0.12f), t);
        }

        /// <summary>A pigment from its gene: none at or below -start, all from 0.6 - start. Red starts at 0.12 (a light pink at a starting seed's zero), yellow at 0.05 (a trace).</summary>
        private static float Pigment(float gene, float start) => Rgb.Clamp01((gene + start) / 0.6f);

        private static Rgb Stops((float G, Rgb C)[] stops, float at)
        {
            if (at <= stops[0].G) return stops[0].C;
            for (int i = 1; i < stops.Length; i++)
                if (at <= stops[i].G)
                    return Rgb.Lerp(stops[i - 1].C, stops[i].C, (at - stops[i - 1].G) / (stops[i].G - stops[i - 1].G));
            return stops[stops.Length - 1].C;
        }
    }
}
