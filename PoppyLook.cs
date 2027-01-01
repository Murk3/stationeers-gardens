using System;

namespace Murk.Gardens
{
    /// <summary>What a poppy looks like: its colours by zone, and how strongly the blotch at the petal base and the edge show.</summary>
    internal struct PoppyLook
    {
        public Rgb Body, Blotch, Edge;
        public float BlotchStrength, EdgeStrength;
        /// <summary>The poppy type the genes are closest to (0 to 1: 1 inside its core) and its name.</summary>
        public string TypeName;
        public float TypeNearness;
    }

    /// <summary>
    /// The poppy's colour from its genes (DRAFT numbers). Red is the baseline, and the colours change in sharper steps than the rose's. The axes are
    /// arranged differently from the rose's on purpose, so that what is learnt breeding one does not carry over to the other: heat fades the red
    /// to pink and white, cold shifts it to plum and violet, thick air switches on a yellow (so red, orange, yellow), thin air shrinks the black
    /// blotch at the petal base, and a gene that only drifts (dark per day) gives a pale edge. The poppy types (Iceland, Oriental, Optimum, Shirley)
    /// are zones of the same plant's genes, found where several genes are all near chosen values.
    /// </summary>
    internal static class PoppyColours
    {
        internal const float Core = 0.12f, Approach = 0.35f;

        private static readonly Rgb Red = new Rgb(0.93f, 0.06f, 0.03f); // the red the old poppy was painted
        private static readonly Rgb Plum = new Rgb(0.45f, 0.10f, 0.45f);
        private static readonly Rgb Yellow = new Rgb(1.00f, 0.78f, 0.10f);
        private static readonly Rgb Black = new Rgb(0.06f, 0.02f, 0.04f);

        private struct Type
        {
            public string Name;
            public (Func<RoseGenes, float> Gene, float Target)[] Window;
            public Func<PoppyLook, float, PoppyLook> Blend;
        }

        private static readonly Type[] Types =
        {
            new Type
            {
                Name = "Iceland", // pale yellow, orange or white, no blotch
                Window = new (Func<RoseGenes, float>, float)[] { (g => g.HighPressureTolerance, 0.5f), (g => g.LowTemperatureTolerance, 0.5f), (g => g.GasResistance, 0.35f) },
                Blend = (look, w) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(1.00f, 0.86f, 0.40f), 0.7f * w);
                    look.BlotchStrength *= 1f - w;
                    return look;
                },
            },
            new Type
            {
                Name = "Oriental", // large, scarlet to salmon, with a big black blotch
                Window = new (Func<RoseGenes, float>, float)[] { (g => g.HighTemperatureTolerance, 0.5f), (g => g.LowPressureTolerance, 0.5f), (g => g.LightPerDay, 0.35f) },
                Blend = (look, w) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(0.93f, 0.33f, 0.10f), w);
                    look.BlotchStrength = Math.Max(look.BlotchStrength, w);
                    return look;
                },
            },
            new Type
            {
                Name = "Optimum", // mauve, lilac or white, with a dark eye
                Window = new (Func<RoseGenes, float>, float)[] { (g => g.LowTemperatureTolerance, 0.5f), (g => g.UndesiredGasTolerance, 0.5f), (g => g.LightTolerance, 0.35f) },
                Blend = (look, w) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(0.72f, 0.55f, 0.80f), w);
                    look.Blotch = Rgb.Lerp(look.Blotch, new Rgb(0.15f, 0.03f, 0.12f), w);
                    look.BlotchStrength = Math.Max(look.BlotchStrength, w);
                    return look;
                },
            },
            new Type
            {
                Name = "Shirley", // pink or white, with a pale picotee edge
                Window = new (Func<RoseGenes, float>, float)[] { (g => g.GasProduction, 0.5f), (g => g.Suffocation, 0.5f), (g => g.LightPerDay, -0.35f) },
                Blend = (look, w) =>
                {
                    look.Body = Rgb.Lerp(look.Body, new Rgb(0.96f, 0.62f, 0.68f), w);
                    look.Edge = Rgb.Lerp(look.Edge, Rgb.White, w);
                    look.EdgeStrength = Math.Max(look.EdgeStrength, w);
                    look.BlotchStrength *= 1f - 0.6f * w;
                    return look;
                },
            },
        };

        internal static PoppyLook From(RoseGenes g)
        {
            var body = Red;
            body = Rgb.Lerp(body, Plum, 0.85f * Ramp(g.Cold, 0.15f, 0.35f));     // cold shifts the red toward plum and violet
            body = Rgb.Lerp(body, Yellow, Ramp(g.HighPressure, 0.10f, 0.25f));   // thick air switches on yellow: red, orange, yellow
            body = Rgb.Lerp(body, Rgb.White, Ramp(g.Heat, 0.10f, 0.30f));        // heat then fades whatever it is to pale, and white

            var look = new PoppyLook
            {
                Body = body,
                Blotch = Black,
                BlotchStrength = 1f - Ramp(g.LowPressure, 0.10f, 0.30f),         // thin air shrinks the blotch away
                Edge = Rgb.White,
                EdgeStrength = Ramp(g.DarkPerDay, 0.15f, 0.30f),                 // a gene that only drifts gives a pale edge
            };

            int best = -1;
            float bestWeight = 0f;
            for (int i = 0; i < Types.Length; i++)
            {
                float far = 0f;
                foreach (var (gene, target) in Types[i].Window) far = Math.Max(far, Math.Abs(gene(g) - target));
                float w = Rgb.Clamp01((Approach - far) / (Approach - Core));
                if (w > bestWeight) { bestWeight = w; best = i; }
            }
            if (best >= 0)
            {
                look = Types[best].Blend(look, bestWeight);
                look.TypeName = Types[best].Name;
                look.TypeNearness = bestWeight;
            }
            return look;
        }

        private static float Ramp(float value, float from, float to) => Rgb.Clamp01((value - from) / (to - from));
    }
}
