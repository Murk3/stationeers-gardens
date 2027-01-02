namespace Murk.Gardens
{
    /// <summary>What a maple's leaves look like: two leaf colours in summer (the second for variegated trees) and the two it turns in autumn.</summary>
    internal struct MapleLook
    {
        public Rgb SummerA, SummerB, AutumnA, AutumnB;
        public string Kind;

        /// <summary>The leaf colours at a stage of the turn: 0 = summer, 1 = turning, 2 = full autumn.</summary>
        public Rgb A(int turn) => Rgb.Lerp(SummerA, AutumnA, turn * 0.5f);
        public Rgb B(int turn) => Rgb.Lerp(SummerB, AutumnB, turn * 0.5f);
    }

    /// <summary>
    /// The maple's leaf colours from its genes (DRAFT numbers). A maple starts green and turns red in autumn. The axes are not the rose's or the
    /// poppy's: the genes that only the dry stress pushes give the purple-leaved trees, and genes that only drift (growth speed, light per day)
    /// give the golden and crimson autumns and the variegated leaves, so those need selective breeding over several generations.
    /// </summary>
    internal static class MapleColours
    {
        private static readonly Rgb Green = new Rgb(0.22f, 0.52f, 0.14f);
        private static readonly Rgb PurpleLeaf = new Rgb(0.42f, 0.08f, 0.16f);
        private static readonly Rgb Cream = new Rgb(0.80f, 0.85f, 0.60f);
        private static readonly Rgb Red = new Rgb(0.90f, 0.18f, 0.04f);
        private static readonly Rgb Gold = new Rgb(0.98f, 0.72f, 0.08f);
        private static readonly Rgb Crimson = new Rgb(0.58f, 0.04f, 0.10f);
        private static readonly Rgb Yellow = new Rgb(1.00f, 0.80f, 0.10f);

        private static float Ramp(float v, float from, float to) => Rgb.Clamp01((v - from) / (to - from));

        internal static MapleLook From(RoseGenes g)
        {
            var look = new MapleLook();
            // summer: drought tolerance (pushed up by dry stress) turns the green leaf to a red-purple one
            look.SummerA = Rgb.Lerp(Green, PurpleLeaf, Ramp(g.DroughtTolerance, 0.10f, 0.30f));
            // light per day (drifts only) pales the second set of leaves to cream, for variegated trees
            look.SummerB = Rgb.Lerp(look.SummerA, Cream, Ramp(g.LightPerDay, 0.15f, 0.35f));
            // autumn: growth speed (drifts only) decides gold (fast) or crimson (slow); the middle is red
            var autumn = Rgb.Lerp(Rgb.Lerp(Red, Gold, Ramp(g.GrowthSpeed, 0.15f, 0.35f)), Crimson, Ramp(-g.GrowthSpeed, 0.15f, 0.35f));
            look.AutumnA = autumn;
            look.AutumnB = Rgb.Lerp(autumn, Yellow, 0.45f);
            look.Kind = Ramp(g.DroughtTolerance, 0.10f, 0.30f) > 0.5f ? "purple-leaved" : Ramp(g.LightPerDay, 0.15f, 0.35f) > 0.5f ? "variegated" : "green";
            return look;
        }
    }
}
