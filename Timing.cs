using System.Collections.Generic;
using System.Diagnostics;

namespace Murk.Gardens
{
    /// <summary>Adds up the time spent in each part of the mod's setup, for one line in the log.</summary>
    internal static class Timing
    {
        private static readonly Stopwatch Clock = new Stopwatch();
        private static readonly List<string> Parts = new List<string>();
        private static long _last;

        public static void Start() { Parts.Clear(); _last = 0; Clock.Restart(); }

        /// <summary>Names the work done since the last mark.</summary>
        public static void Mark(string part)
        {
            long now = Clock.ElapsedMilliseconds;
            Parts.Add($"{part} {now - _last}");
            _last = now;
        }

        public static string Report() => string.Join(", ", Parts) + " (ms)";
    }
}
