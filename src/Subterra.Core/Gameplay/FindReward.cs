using System;
using Subterra.Core.Radar;

namespace Subterra.Core.Gameplay
{
    /// <summary>
    /// How much a cave find is worth, as a share of a world's "find" science (the game side multiplies it by the world's
    /// landed science value). A sure radar find is worth 1, a first hint <see cref="HintShare"/>; the n-th sure find on the
    /// same world gives 1 / (1 + n / <see cref="Falloff"/>) of the first, so the many hidden caves of a world add up slowly
    /// (the first 20 give about 9 times one find, the first 100 about 18). A named site counts twice. [Claude, revisar]
    /// </summary>
    public static class FindReward
    {
        public const double HintShare = 0.3;

        /// <summary>Sure finds on a world after which a find gives half of the first.</summary>
        public const double Falloff = 5;

        /// <summary>The share for a radar find at <paramref name="level"/>, after <paramref name="earlier"/> sure finds on its world.</summary>
        public static double Radar(DetectionLevel level, int earlier, bool named)
        {
            double full = (named ? 2 : 1) / (1 + Math.Max(0, earlier) / Falloff);
            return level == DetectionLevel.Detected ? full : level == DetectionLevel.Hint ? full * HintShare : 0;
        }

        /// <summary>Science for entering a network for the first time, from the world's landed science value.</summary>
        public static double Entry(double landedValue, bool named) => Math.Max(2, 3 * landedValue) * (named ? 2 : 1);

        /// <summary>Funds that come with an entry's science in career.</summary>
        public const double FundsPerScience = 1500;

        /// <summary>Reputation for entering a network for the first time.</summary>
        public static double EntryReputation(bool named) => named ? 8 : 3;
    }
}
