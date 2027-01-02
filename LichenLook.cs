namespace Murk.Gardens
{
    /// <summary>What a lichen looks like when the air is clean, how fast and how far it bleaches in polluted air, and how fast it recovers.</summary>
    internal struct LichenLook
    {
        public Rgb Body, Rim;
        /// <summary>How many times its ordinary speed the bleaching runs (more for a delicate strain), and how far it goes, 0 to 1.</summary>
        public float BleachSpeed, BleachDepth;
        public string Kind;
    }

    /// <summary>
    /// The lichen's colour and reaction from its genes (DRAFT numbers, none agreed yet). The colour varieties come from genes that only drift, so they
    /// are found by selective breeding: darkness tolerance gives orange, light per day gives yellow, and slow growth gives a pale grey. The reaction comes
    /// from the game's undesired gas tolerance gene, which pollution stress pushes up: a delicate strain (low) bleaches fast and deep, a hardy one
    /// (high) slowly and only a little. The game's own undesired gas resistance gene, also pushed up by pollution, moves the limit at which polluted air is
    /// flagged at all, and is the game's doing, not read here.
    /// </summary>
    internal static class LichenColours
    {
        private static readonly Rgb GreyGreen = new Rgb(0.62f, 0.76f, 0.50f);
        private static readonly Rgb Orange = new Rgb(1.00f, 0.60f, 0.16f);
        private static readonly Rgb Yellow = new Rgb(0.98f, 0.90f, 0.30f);
        private static readonly Rgb PaleGrey = new Rgb(0.80f, 0.82f, 0.80f);
        private static readonly Rgb Cream = new Rgb(0.98f, 0.96f, 0.85f);
        internal static readonly Rgb Bleached = new Rgb(0.90f, 0.90f, 0.86f);

        private static float Ramp(float v, float from, float to) => Rgb.Clamp01((v - from) / (to - from));

        internal static LichenLook From(RoseGenes g)
        {
            var look = new LichenLook();
            var body = GreyGreen;
            float orange = Ramp(g.DarknessTolerance, 0.15f, 0.35f), yellow = Ramp(g.LightPerDay, 0.15f, 0.35f), grey = Ramp(-g.GrowthSpeed, 0.15f, 0.35f);
            body = Rgb.Lerp(body, Orange, orange);
            body = Rgb.Lerp(body, Yellow, yellow * (1f - orange));
            body = Rgb.Lerp(body, PaleGrey, grey);
            look.Body = body;
            look.Rim = Rgb.Lerp(body, Cream, 0.55f);
            look.Kind = orange > 0.5f ? "orange" : yellow > 0.5f ? "yellow" : grey > 0.5f ? "pale grey" : "grey-green";
            float tolerance = g.UndesiredGasTolerance < -0.5f ? -0.5f : g.UndesiredGasTolerance > 0.5f ? 0.5f : g.UndesiredGasTolerance;
            look.BleachSpeed = (float)System.Math.Pow(2.0, -4.0 * tolerance); // 4 times as fast at -0.5, a quarter at +0.5
            look.BleachDepth = Rgb.Clamp01(0.85f - 1.0f * tolerance);
            return look;
        }
    }
}
