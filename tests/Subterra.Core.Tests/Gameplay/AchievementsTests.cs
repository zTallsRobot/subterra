using System;
using System.IO;
using System.Linq;
using Subterra.Core.Gameplay;
using Xunit;

namespace Subterra.Core.Tests.Gameplay
{
    // Lucas asked for Subterra's achievements (part 7): goals reached once per game.
    public class AchievementsTests
    {
        private static string RepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "Subterra.sln")))
            {
                dir = Path.GetDirectoryName(dir);
            }

            return dir ?? throw new DirectoryNotFoundException("Subterra.sln not found above the test folder");
        }

        [Fact]
        public void NothingDoneMeetsNothing()
        {
            Assert.Empty(Achievements.Met(default));
        }

        [Fact]
        public void CountsMeetTheirSteps()
        {
            var p = new Achievements.Progress { CavesEntered = 12, WorldsWithCaves = 3, Depth = 150 };
            Assert.Equal(new[] { "FirstCave", "Caves10", "Worlds3", "Deep100" }, Achievements.Met(p));
        }

        [Fact]
        public void EveryGoalCanBeMetAndIsListed()
        {
            var p = new Achievements.Progress
            {
                CavesEntered = 50, WorldsWithCaves = 8, NamedCavesEntered = 5, Depth = 1000, WorldCentres = 1, AsteroidCentres = 1,
                RadarFinds = 10, LayersSampled = 10, InOcean = true, InLake = true, InCrystalRoom = true, OnFootInCave = true, InOwnTunnel = true,
            };
            Assert.Equal(Achievements.Ids.OrderBy(i => i), Achievements.Met(p).OrderBy(i => i));
        }

        [Fact]
        public void EachHasATitleAndADescriptionInBothLanguages()
        {
            foreach (string lang in new[] { "en-us", "es-es" })
            {
                string text = File.ReadAllText(Path.Combine(RepoRoot(), "GameData", "Subterra", "Localization", lang + ".cfg"));
                foreach (string id in Achievements.Ids)
                {
                    Assert.Contains("#Subterra_Ach_" + id + "_title =", text);
                    Assert.Contains("#Subterra_Ach_" + id + "_desc =", text);
                }
            }
        }
    }
}
