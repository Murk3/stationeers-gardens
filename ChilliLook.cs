namespace Murk.Gardens
{
    /// <summary>What a chilli looks like and how hot it is, from its plant's genes.</summary>
    internal struct ChilliLook
    {
        /// <summary>0 long, 1 cone, 2 round, 3 lantern.</summary>
        public int Shape;
        /// <summary>The fruit's scale, 1 being the art's size.</summary>
        public float Size;
        /// <summary>The fruit's colour unripe, turning and ripe.</summary>
        public Rgb Unripe, Turning, Ripe;
        /// <summary>0 to 1, and the band it falls in.</summary>
        public float Heat;
        public string HeatName, ShapeName, RipeName;
        public bool StaysGreen, Direct;
    }

    /// <summary>
    /// The chilli's fruit from its genes (DRAFT numbers, none agreed yet). The axes are not the rose's, the poppy's or the maple's.
    /// Ripe colour follows the real three-gene model (a lost gene takes a step away from red, all three lost is white), with each "locus" a gene
    /// that only drifts, so the colours are found by selective breeding and not by stress. Purple unripe fruit come from suffocation stress,
    /// brown ripe fruit from cold stress (red kept under green), a heavier dose of suffocation stress keeping the purple into the ripe fruit, the fruit shape from the two pressure genes, the size from a drifting gene,
    /// and how the fruit ripens from the growth speed gene. Heat comes from the dry stress (drought tolerance up, water use down) and, for
    /// some lines, from warm stress too: which way warmth pushes the heat is the sign of the high temperature tolerance gene.
    /// </summary>
    internal static class ChilliColours
    {
        internal const float Lost = -0.12f; // a locus gene below this is the recessive form

        private static readonly Rgb Green = new Rgb(0.18f, 0.48f, 0.12f);
        private static readonly Rgb Purple = new Rgb(0.32f, 0.10f, 0.38f);
        private static readonly Rgb Red = new Rgb(0.86f, 0.08f, 0.05f);
        private static readonly Rgb Yellow = new Rgb(0.98f, 0.80f, 0.10f);
        private static readonly Rgb Orange = new Rgb(0.95f, 0.45f, 0.06f);
        private static readonly Rgb PaleYellow = new Rgb(0.97f, 0.90f, 0.55f);
        private static readonly Rgb Peach = new Rgb(0.98f, 0.72f, 0.50f);
        private static readonly Rgb Cream = new Rgb(0.96f, 0.93f, 0.78f);
        private static readonly Rgb White = new Rgb(0.97f, 0.97f, 0.93f);
        private static readonly Rgb Brown = new Rgb(0.33f, 0.16f, 0.08f);

        /// <summary>
        /// The heat score in Scoville heat units, on a logarithmic scale as real heat is (a DRAFT scale): none at a score under 0.02, otherwise 100 at 0 to
        /// 2 million at 1, about two significant figures. For comparison a bell pepper is 0, a jalapeno about 5,000, a cayenne about 40,000.
        /// </summary>
        internal static int Scoville(float heat)
        {
            if (heat < 0.02f) return 0;
            double units = 100.0 * System.Math.Pow(20000.0, heat);
            double step = System.Math.Pow(10.0, System.Math.Floor(System.Math.Log10(units)) - 1.0);
            return (int)(System.Math.Round(units / step) * step);
        }

        private static float Ramp(float v, float from, float to) => Rgb.Clamp01((v - from) / (to - from));

        internal static ChilliLook From(RoseGenes g)
        {
            var look = new ChilliLook();

            // ripe colour: Y lost (darkness tolerance), C2 lost (light tolerance), C1 lost (light per day)
            bool y = g.DarknessTolerance < Lost, c2 = g.LightTolerance < Lost, c1 = g.LightPerDay < Lost;
            Rgb ripe;
            string name;
            if (y && c2 && c1) { ripe = White; name = "white"; }
            else if (c1 && y) { ripe = Cream; name = "cream"; }
            else if (c1 && c2) { ripe = Peach; name = "peach"; }
            else if (y && c2) { ripe = PaleYellow; name = "pale yellow"; }
            else if (c1) { ripe = Peach; name = "peach"; }
            else if (c2) { ripe = Orange; name = "orange"; }
            else if (y) { ripe = Yellow; name = "yellow"; }
            else { ripe = Red; name = "red"; }
            // cold stress (low temperature tolerance) keeps the green under the red: brown
            float brown = Ramp(g.LowTemperatureTolerance, 0.10f, 0.30f);
            if (brown > 0f) { ripe = Rgb.Lerp(ripe, Brown, brown); if (brown > 0.5f) name = "brown"; }
            // heavy suffocation stress (above the dose that only turns the unripe fruit purple) keeps the purple into the ripe fruit
            float purple = Ramp(g.Suffocation, 0.30f, 0.50f);
            if (purple > 0f) { ripe = Rgb.Lerp(ripe, Purple, purple); if (purple > 0.5f) name = "purple"; }
            look.Ripe = ripe;
            look.RipeName = name;

            // unripe colour: suffocation stress turns the green fruit purple
            look.Unripe = Rgb.Lerp(Green, Purple, Ramp(g.Suffocation, 0.10f, 0.30f));

            // the way it ripens: slow growth never ripens (stays green), fast goes straight to the ripe colour
            look.StaysGreen = g.GrowthSpeed < -0.15f;
            look.Direct = g.GrowthSpeed > 0.15f;
            if (look.StaysGreen) { look.Ripe = look.Unripe; look.Turning = look.Unripe; }
            else if (look.Direct) look.Turning = look.Unripe;
            else look.Turning = Rgb.Lerp(Rgb.Lerp(look.Unripe, Yellow, 0.7f), look.Ripe, 0.5f); // through yellow, as the real ones do

            // shape: long from a high high-pressure gene, lantern from a high low-pressure gene, round from a low one, otherwise the cone
            float longer = g.HighPressure, lantern = g.LowPressure, round = -g.HighPressure;
            float best = 0.12f;
            look.Shape = 1;
            if (longer > best) { best = longer; look.Shape = 0; }
            if (lantern > best) { best = lantern; look.Shape = 3; }
            if (round > best) { look.Shape = 2; }
            look.ShapeName = look.Shape == 0 ? "long" : look.Shape == 1 ? "cone" : look.Shape == 2 ? "round" : "lantern";

            // size: a drifting gene, from 0.7 to 1.3 of the art's
            look.Size = 1f + 1.0f * (g.DarkPerDay < -0.3f ? -0.3f : g.DarkPerDay > 0.3f ? 0.3f : g.DarkPerDay);

            // heat: dry stress (drought tolerance up, water use down) plus, for lines where warmth pushes it, warm stress
            float dry = 0.30f + 1.2f * g.DroughtTolerance - 0.6f * g.WaterUsage;
            float slope = g.HighTemperatureTolerance >= 0f ? 1f : -1f; // which way warmth pushes this line
            look.Heat = Rgb.Clamp01(dry + slope * 1.5f * g.Heat);
            look.HeatName = look.Heat < 0.02f ? "none" : look.Heat < 0.25f ? "mild" : look.Heat < 0.50f ? "medium" : look.Heat < 0.75f ? "hot" : "extreme";
            return look;
        }
    }
}
