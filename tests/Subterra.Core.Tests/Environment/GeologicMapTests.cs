using System.Collections.Generic;
using System.Linq;
using Subterra.Core.Environment;
using Subterra.Core.Model;
using Xunit;

namespace Subterra.Core.Tests.Environment
{
    // Lucas: a geologic map in SCANsat ("deberías hacerlo"); the rock under an AD crater carries that crater's age.
    public class GeologicMapTests
    {
        private const double R = 200000;

        private static LayerSpec Layer(string name, double top, double bottom, params string[] where)
        {
            var layer = new LayerSpec { Name = name, Top = top, Bottom = bottom, Hardness = 0.5, Density = 2.8 };
            layer.Where.AddRange(where);
            return layer;
        }

        private static readonly LayerSpec Regolith = Layer("Regolith", 0, 10);
        private static readonly LayerSpec Mare = Layer("MareBasalt", 10, 500, "Midlands");
        private static readonly LayerSpec Highland = Layer("Anorthosite", 10, 500, "Highlands");
        private static readonly LayerSpec Crust = Layer("Gabbro", 500, 1e9);

        private static Strata Mun() => new Strata(new List<LayerSpec> { Regolith, Mare, Highland, Crust }, null, R);

        [Fact]
        public void TheMapShowsTheRockUnderTheRegolith()
        {
            Strata strata = Mun();
            Assert.Same(Mare, GeologicMap.ColumnRock(strata, "Mun", "Midlands"));
            Assert.Same(Highland, GeologicMap.ColumnRock(strata, "Mun", "Highlands"));
            // A biome with no layer of its own under the regolith: the next one down.
            Assert.Same(Crust, GeologicMap.ColumnRock(strata, "Mun", "Poles"));
        }

        [Fact]
        public void OnlyLooseCoverIsSetAside()
        {
            // A column of nothing but regolith still shows it; ice and frost are rock on a map.
            var dust = new Strata(new List<LayerSpec> { Layer("Regolith", 0, 1e9) }, null, R);
            Assert.Equal("Regolith", GeologicMap.ColumnRock(dust, "Mun", null).Name);
            var frost = new Strata(new List<LayerSpec> { Layer("NitrogenIce", 0, 5), Layer("WaterIce", 5, 1e9) }, null, R);
            Assert.Equal("NitrogenIce", GeologicMap.ColumnRock(frost, "Pluto", null).Name);
        }

        [Fact]
        public void TheAgeLayerReadsHundredsOfMillionsOfYears()
        {
            // Mean of the rock's span: a mare basalt of 3.9 to 3.1 Gyr reads 35 (%), 3.5 Gyr.
            Assert.Equal(35, GeologicMap.AgePercent(new LayerAge(3900, 3100, "Volcanic")), 6);
            Assert.Equal(0.35, GeologicMap.AgeShare(new LayerAge(3900, 3100, "Volcanic")), 6);
            // Rock made during the game is not left blank on SCANsat's coarse map.
            Assert.Equal(GeologicMap.LeastShare, GeologicMap.AgeShare(new LayerAge(0, 0, "Impact")));
            Assert.Equal(45.67, GeologicMap.MaxPercent, 6);
        }

        [Fact]
        public void AFreshCratersBrecciaShowsAtTheGroundAndIsYoung()
        {
            Strata strata = Mun();
            var impact = new ImpactSpec { Id = "a", Lat = 5, Lon = 40, Radius = 300, FloorDepth = 40, Impactor = "Stony", Biome = "Midlands" };
            strata.SetExternal("AD", ImpactUnderground.Make(new[] { impact }, strata));
            // The ground: the crater's floor at its centre, the plain round it elsewhere.
            List<ExposedBlock> exposed = GeologicMap.Exposed(strata, (lat, lon) => R - 40);
            ExposedBlock breccia = Assert.Single(exposed, b => b.Layer.Name == "ImpactBreccia");
            Assert.InRange(breccia.Radius, 50, 300);
            Assert.Equal("ImpactBreccia", GeologicMap.RockAt(strata, exposed, "Mun", "Midlands", 5, 40).Name);
            // Far from the crater, the mare again.
            Assert.Same(Mare, GeologicMap.RockAt(strata, exposed, "Mun", "Midlands", 5, 41));
            LayerAge age = GeologicTime.AgeOf(breccia.Layer, "Mun");
            Assert.Equal("Impact", age.Unit);
            Assert.Equal(0, age.OldMyr);
        }

        [Fact]
        public void AnOldImpactGivesItsBrecciaItsAge()
        {
            Strata strata = Mun();
            var impact = new ImpactSpec { Id = "b", Lat = 0, Lon = 0, Radius = 300, FloorDepth = 40, Impactor = "Icy", AgeMyr = 800, Biome = "Midlands" };
            InclusionSpec lens = ImpactUnderground.Make(new[] { impact }, strata).Single(b => b.Layer.Name.Contains("Breccia"));
            Assert.Equal(800, GeologicTime.AgeOf(lens.Layer, "Mun").OldMyr);
        }

        [Fact]
        public void BuriedBlocksDoNotShow()
        {
            var deep = new InclusionSpec { Name = "lump", Lat = 0, Lon = 0, Depth = 5000, Radius = 400, Layer = Layer("IronCore", 0, 0) };
            var strata = new Strata(new List<LayerSpec> { Regolith, Crust }, new List<InclusionSpec> { deep }, R);
            Assert.Empty(GeologicMap.Exposed(strata, (lat, lon) => R));
        }

        [Fact]
        public void TheRasterListsEachRockOnceWithItsArea()
        {
            Strata strata = Mun();
            UnitRaster raster = GeologicMap.Build(36, 18, (lat, lon) => lat > 0 ? "Highlands" : "Midlands", strata, "Mun", null);
            Assert.Equal(2, raster.Rocks.Count);
            Assert.Equal(36 * 9, raster.Counts[raster.Rocks.IndexOf(Highland)]);
            Assert.Equal(36 * 9, raster.Counts[raster.Rocks.IndexOf(Mare)]);
            Assert.Equal("AncientCrust", raster.Ages[raster.Rocks.IndexOf(Highland)].Unit);
            // Row 0 is the south.
            Assert.Equal(raster.Rocks.IndexOf(Mare) + 1, raster.Cells[0]);
        }

        [Fact]
        public void ASmallBlockStillMarksTheCellUnderItsCentre()
        {
            Strata strata = Mun();
            var impact = new ImpactSpec { Id = "c", Lat = 45, Lon = 45, Radius = 60, FloorDepth = 10, Impactor = "Icy", Biome = "Midlands" };
            strata.SetExternal("AD", ImpactUnderground.Make(new[] { impact }, strata));
            List<ExposedBlock> exposed = GeologicMap.Exposed(strata, (lat, lon) => R - 10);
            Assert.NotEmpty(exposed);
            UnitRaster raster = GeologicMap.Build(36, 18, (lat, lon) => "Midlands", strata, "Mun", exposed);
            int brecciaCode = raster.Rocks.FindIndex(r => r.Name.Contains("Breccia")) + 1;
            Assert.True(brecciaCode > 0);
            Assert.Equal(1, raster.Counts[brecciaCode - 1]);
            Assert.Equal(brecciaCode, raster.Cells[Subterra.Core.Radar.OverlayPainter.RowOf(18, 45) * 36 + Subterra.Core.Radar.OverlayPainter.ColumnOf(36, 45)]);
            Assert.Equal(36 * 18 - 1, raster.Counts[raster.Rocks.IndexOf(Mare)]);
        }

        [Fact]
        public void ThePictureShowsOnlySurveyedGround()
        {
            UnitRaster raster = GeologicMap.Build(8, 4, (lat, lon) => "Midlands", Mun(), "Mun", null);
            byte[] pixels = GeologicMap.Paint(raster, (lat, lon) => lon < 0, 180);
            (byte r, byte g, byte b) red = GeologicMap.UnitColour("Volcanic");
            Assert.Equal(red.r, pixels[0]);
            Assert.Equal(180, pixels[3]);
            // East of longitude 0, not surveyed: transparent, its colour kept for the edge.
            int east = (0 * 8 + 7) * 4;
            Assert.Equal(0, pixels[east + 3]);
            Assert.Equal(red.r, pixels[east]);
        }

        [Fact]
        public void EveryUnitHasItsOwnColour()
        {
            var colours = GeologicTime.Units.Select(GeologicMap.UnitColour).ToList();
            Assert.Equal(colours.Count, colours.Distinct().Count());
        }
    }
}
