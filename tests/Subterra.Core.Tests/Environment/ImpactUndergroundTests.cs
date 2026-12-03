using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Gameplay;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Numerics;
using Xunit;

namespace Subterra.Core.Tests.Environment
{
    // Lucas: connect AsteroidalDetail and Subterra. AD's craters leave rock under them: breccia, the uplift, the impactor.
    public class ImpactUndergroundTests
    {
        private const double R = 600000;

        private static readonly LayerSpec Regolith = new LayerSpec
        {
            Name = "Regolith", Top = 0, Bottom = 200, Hardness = 0.2, Density = 1.8, Tint = new[] { 0.6f, 0.6f, 0.6f },
            Yields = { ["Ore"] = 0.01 },
        };

        private static readonly LayerSpec Basalt = new LayerSpec { Name = "Basalt", Top = 200, Bottom = 3000, Hardness = 0.6, Density = 3.0 };
        private static readonly LayerSpec Gabbro = new LayerSpec { Name = "Gabbro", Top = 3000, Bottom = 1e9, Hardness = 0.8, Density = 3.1 };
        private static readonly LayerSpec Ice = new LayerSpec { Name = "WaterIce", Top = 0, Bottom = 1e9, Hardness = 0.3, Density = 0.95 };

        private static Strata Rocky() => new Strata(new List<LayerSpec> { Regolith, Basalt, Gabbro }, null, R);

        private static Vec3d At(ImpactSpec impact, double depth) => BodyFrame.Direction(impact.Lat, impact.Lon) * (R - depth);

        [Fact]
        public void ASmallIronCraterKeepsItsImpactorInABrecciaLens()
        {
            var impact = new ImpactSpec
            {
                Id = "a", Lat = 10, Lon = 20, Radius = 400, FloorDepth = 80, Impactor = "Iron",
                Composition = new Dictionary<string, double> { ["MetallicOre"] = 60, ["Ore"] = 20 },
            };
            List<InclusionSpec> blocks = ImpactUnderground.Make(new[] { impact }, Rocky());
            Assert.Equal(2, blocks.Count);
            Assert.Equal("IronImpactor", blocks[0].Layer.Name);
            Assert.Equal(0.09, blocks[0].Layer.Yields["MetallicOre"], 6);
            Assert.Equal("ImpactBreccia", blocks[1].Layer.Name);
            // The breccia holds the impactor's resources (40%) on top of the crushed rock's own.
            Assert.True(blocks[1].Layer.Yields["MetallicOre"] > 0.03);

            var strata = Rocky();
            strata.SetExternal("AD", blocks);
            Assert.Equal("IronImpactor", strata.LayerAt(blocks[0].Centre(R), 0, null).Name);
            Assert.Equal("ImpactBreccia", strata.InclusionAt(At(impact, 80 + 0.15 * 400 - 60))?.Name);
            Assert.Null(strata.InclusionAt(At(impact, 80 + 400)));
        }

        [Fact]
        public void LargeCratersLoseTheirImpactorAndWeakOnesSoonest()
        {
            ImpactSpec Crater(string kind, double radius) => new ImpactSpec { Id = kind, Lat = 0, Lon = 0, Radius = radius, FloorDepth = 100, Impactor = kind };
            Assert.Contains(ImpactUnderground.Make(new[] { Crater("Iron", 900) }, Rocky()), b => b.Layer.Name == "IronImpactor");
            Assert.DoesNotContain(ImpactUnderground.Make(new[] { Crater("Iron", 1500) }, Rocky()), b => b.Layer.Name == "IronImpactor");
            Assert.Contains(ImpactUnderground.Make(new[] { Crater("Stony", 100) }, Rocky()), b => b.Layer.Name == "StonyImpactor");
            Assert.DoesNotContain(ImpactUnderground.Make(new[] { Crater("Stony", 300) }, Rocky()), b => b.Layer.Name == "StonyImpactor");
            Assert.DoesNotContain(ImpactUnderground.Make(new[] { Crater("Carbonaceous", 100) }, Rocky()), b => b.Layer.Name == "CarbonaceousImpactor");
            Assert.DoesNotContain(ImpactUnderground.Make(new[] { Crater("Icy", 10) }, Rocky()), b => b.Layer.Name.EndsWith("Impactor"));
            Assert.Empty(ImpactUnderground.Make(new[] { Crater("Iron", 3) }, Rocky()));
        }

        [Fact]
        public void AComplexCraterRaisesDeeperRockUnderItsCentre()
        {
            var impact = new ImpactSpec { Id = "big", Lat = -30, Lon = 100, Radius = 6000, FloorDepth = 500, Complex = true };
            List<InclusionSpec> blocks = ImpactUnderground.Make(new[] { impact }, Rocky());
            InclusionSpec uplift = blocks.Find(b => b.Name == "big/uplift");
            Assert.NotNull(uplift);
            Assert.Same(Gabbro, uplift.Layer);
            Assert.Equal("ImpactMeltBreccia", blocks[blocks.Count - 1].Layer.Name);
            // The uplift wins over the melt where both hold the point.
            var strata = Rocky();
            strata.SetExternal("AD", blocks);
            Assert.Same(Gabbro, strata.InclusionAt(uplift.Centre(R)));
        }

        [Fact]
        public void OnIceTheBrecciaIsIcy()
        {
            var impact = new ImpactSpec { Id = "i", Lat = 0, Lon = 0, Radius = 200, FloorDepth = 30 };
            List<InclusionSpec> blocks = ImpactUnderground.Make(new[] { impact }, new Strata(new List<LayerSpec> { Ice }, null, R));
            Assert.Equal("IcyImpactBreccia", blocks[blocks.Count - 1].Layer.Name);
        }

        [Fact]
        public void BlocksFromAModReplaceItsLastAndCanBeTakenAway()
        {
            var own = new InclusionSpec { Name = "Own", Lat = 50, Lon = 50, Depth = 1000, Radius = 300, Layer = new LayerSpec { Name = "Own" } };
            var strata = new Strata(new List<LayerSpec> { Regolith, Basalt, Gabbro }, new List<InclusionSpec> { own }, R);
            var impact = new ImpactSpec { Id = "a", Lat = 0, Lon = 0, Radius = 400, FloorDepth = 80, Impactor = "Iron" };
            strata.SetExternal("AD", ImpactUnderground.Make(new[] { impact }, strata));
            Assert.Equal(3, strata.Inclusions.Count);
            Assert.Single(strata.OwnInclusions);
            strata.SetExternal("AD", ImpactUnderground.Make(new[] { impact }, strata));
            Assert.Equal(3, strata.Inclusions.Count);
            strata.SetExternal("AD", null);
            Assert.Single(strata.Inclusions);
            Assert.Same(own.Layer, strata.InclusionAt(own.Centre(R)));
        }

        [Fact]
        public void OnlyTheBlocksNearAChunkAreTried()
        {
            var strata = Rocky();
            var impact = new ImpactSpec { Id = "a", Lat = 0, Lon = 0, Radius = 400, FloorDepth = 80, Impactor = "Iron" };
            List<InclusionSpec> blocks = ImpactUnderground.Make(new[] { impact }, strata);
            strata.SetExternal("AD", blocks);
            Assert.Null(strata.InclusionsNear(BodyFrame.Direction(45, 45) * R, 100));
            System.Func<Vec3d, LayerSpec> near = strata.InclusionsNear(blocks[0].Centre(R), 50);
            Assert.NotNull(near);
            Assert.Equal("IronImpactor", near(blocks[0].Centre(R)).Name);
        }

        [Fact]
        public void DugHolesInImpactRockHaveTheirBiomes()
        {
            var body = new BodySpec { Body = "Mun" };
            Assert.Equal("IronImpactor", BiomeIds.LayerOf(BiomeIds.ForLayer("IronImpactor"), body)?.Name);
            Assert.Equal("ImpactBreccia", BiomeIds.LayerOf(BiomeIds.ForLayer("ImpactBreccia"), body)?.Name);
        }

        [Fact]
        public void CompositionsAreReadForgivingly()
        {
            Dictionary<string, double> c = ImpactUnderground.ParseComposition("Ore:12.5; MetallicOre:60;bad;Water:-1;:3");
            Assert.Equal(2, c.Count);
            Assert.Equal(12.5, c["Ore"]);
            Assert.Equal(60, c["MetallicOre"]);
        }
    }
}
