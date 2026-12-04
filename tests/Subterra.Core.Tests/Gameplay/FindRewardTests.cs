using System.Linq;
using Subterra.Core.Gameplay;
using Subterra.Core.Radar;
using Xunit;

namespace Subterra.Core.Tests.Gameplay
{
    // Lucas wanted a career for Subterra: finding caves pays, less and less on the same world.
    public class FindRewardTests
    {
        [Fact]
        public void AHintIsWorthLessThanASureFind()
        {
            Assert.Equal(1, FindReward.Radar(DetectionLevel.Detected, 0, false), 6);
            Assert.Equal(FindReward.HintShare, FindReward.Radar(DetectionLevel.Hint, 0, false), 6);
            Assert.Equal(0, FindReward.Radar(DetectionLevel.None, 0, false));
        }

        [Fact]
        public void EachFindOnAWorldIsWorthLess()
        {
            Assert.Equal(0.5, FindReward.Radar(DetectionLevel.Detected, 5, false), 6);
            double first20 = Enumerable.Range(0, 20).Sum(n => FindReward.Radar(DetectionLevel.Detected, n, false));
            double first100 = Enumerable.Range(0, 100).Sum(n => FindReward.Radar(DetectionLevel.Detected, n, false));
            Assert.InRange(first20, 7, 11);
            Assert.InRange(first100, 14, 22);
        }

        [Fact]
        public void NamedSitesPayDouble()
        {
            Assert.Equal(2, FindReward.Radar(DetectionLevel.Detected, 0, true), 6);
            Assert.Equal(2 * FindReward.Entry(4, false), FindReward.Entry(4, true), 6);
            // A world worth little still pays something.
            Assert.Equal(2, FindReward.Entry(0.3, false), 6);
        }
    }
}
