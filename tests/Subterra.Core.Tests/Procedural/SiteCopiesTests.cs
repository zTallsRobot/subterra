using System.Collections.Generic;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Numerics;
using Subterra.Core.Procedural;
using Xunit;

namespace Subterra.Core.Tests.Procedural
{
    // Lucas: no feature unique to a planet; the named one open from the surface, sealed copies elsewhere.
    public class SiteCopiesTests
    {
        private const double R = 600000;

        private static SiteSpec Lake(int copies) => new SiteSpec
        {
            Name = "KerbinLakeKostok",
            DisplayName = "#Subterra_Site_KerbinLakeKostok",
            IsNamed = true,
            Copies = copies,
            Nodes = { new NodeSpec { Lat = -84.5, Lon = 40, Depth = 2200, Width = 1750, Height = 220, Feature = NodeFeature.Lake, SkylightRadius = 12 } },
        };

        [Fact]
        public void CopiesAreSealedNumberedAndInTheirBand()
        {
            SiteSpec lake = Lake(3);
            List<SiteSpec> copies = SiteCopies.Make(lake, new List<SiteSpec> { lake }, R);
            Assert.Equal(3, copies.Count);
            for (int i = 0; i < copies.Count; i++)
            {
                SiteSpec c = copies[i];
                Assert.Equal("KerbinLakeKostok_" + (i + 2), c.Name);
                Assert.Equal(lake.DisplayName, c.DisplayName);
                Assert.Equal(0, c.Nodes[0].SkylightRadius);
                Assert.Equal(NodeFeature.Lake, c.Nodes[0].Feature);
                Assert.InRange(c.Nodes[0].Lat, -89.5, -69.5);
                Assert.Equal(2200, c.Nodes[0].Depth);
            }
        }

        [Fact]
        public void CopiesKeepAwayFromOtherSitesAndEachOther()
        {
            SiteSpec lake = Lake(4);
            List<SiteSpec> copies = SiteCopies.Make(lake, new List<SiteSpec> { lake }, R);
            var all = new List<SiteSpec>(copies) { lake };
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    Vec3d a = BodyFrame.Direction(all[i].Nodes[0].Lat, all[i].Nodes[0].Lon);
                    Vec3d b = BodyFrame.Direction(all[j].Nodes[0].Lat, all[j].Nodes[0].Lon);
                    double metres = System.Math.Acos(System.Math.Min(1, Vec3d.Dot(a, b))) * R;
                    Assert.True(metres > SiteCopies.KeepOut, $"{all[i].Name} and {all[j].Name} {metres:F0} m apart");
                }
            }
        }

        [Fact]
        public void TheSameInEveryGame()
        {
            List<SiteSpec> a = SiteCopies.Make(Lake(2), new List<SiteSpec>(), R);
            List<SiteSpec> b = SiteCopies.Make(Lake(2), new List<SiteSpec>(), R);
            Assert.Equal(a[0].Nodes[0].Lat, b[0].Nodes[0].Lat);
            Assert.Equal(a[1].Nodes[0].Lon, b[1].Nodes[0].Lon);
        }

        [Fact]
        public void SkylightsAndPortalsAreClosedAndAltitudeSitesNotCopied()
        {
            var cave = new SiteSpec
            {
                Name = "Cave",
                IsNamed = true,
                Copies = 1,
                Nodes =
                {
                    new NodeSpec { Lat = 10, Lon = 10, Depth = 30, Width = 40, Height = 20, Feature = NodeFeature.Skylight, SkylightRadius = 10, Ramp = true },
                    new NodeSpec { Lat = 10, Lon = 10.2, Depth = 30, Width = 40, Height = 20, Feature = NodeFeature.Portal },
                },
                Edges = { new EdgeSpec { From = 0, To = 1 } },
            };
            SiteSpec copy = SiteCopies.Make(cave, new List<SiteSpec> { cave }, R)[0];
            Assert.All(copy.Nodes, n => Assert.Equal(NodeFeature.None, n.Feature));
            Assert.All(copy.Nodes, n => Assert.False(n.Ramp));
            Assert.Single(copy.Edges);

            cave.Nodes[0].Altitude = -200;
            Assert.Empty(SiteCopies.Make(cave, new List<SiteSpec> { cave }, R));
        }

        [Fact]
        public void ACopyTellsItsTemplatesStory()
        {
            Assert.Equal("KerbinLakeKostok", SiteCopies.TemplateName("KerbinLakeKostok_3"));
            Assert.Equal("GillyOlivineBlock1", SiteCopies.TemplateName("GillyOlivineBlock1"));
            Assert.Equal("Site_A", SiteCopies.TemplateName("Site_A"));
        }
    }
}
