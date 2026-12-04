using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Model;
using Xunit;

namespace Subterra.Core.Tests.Environment
{
    // Lucas: geologic units and time scales, like AsteroidalDetail's meteorites.
    public class GeologicTimeTests
    {
        private static LayerSpec L(string name) => new LayerSpec { Name = name };

        [Fact]
        public void WorldsUseAsteroidalDetailsScales()
        {
            Assert.Equal("Imbrikan", GeologicTime.Interval("Mun", 3500));
            Assert.Equal("Kerpernican", GeologicTime.Interval("Mun", 500));
            Assert.Equal("Kambrian", GeologicTime.Interval("Kerbin", 500));
            Assert.Equal("Hesperikan", GeologicTime.Interval("Duna", 3500));
            // Any other solid world: the general airless scale (Tylo's); beyond the oldest bound, the oldest span.
            Assert.Equal("Basinian", GeologicTime.Interval("Vall", 4000));
            Assert.Equal("PreTylonian", GeologicTime.Interval("Vall", 4567));
        }

        [Fact]
        public void AScaleRunsOldestFirstWithoutGaps()
        {
            List<GeologicSpan> mun = GeologicTime.Scale("Mun");
            Assert.Equal("PreMunectarian", mun[0].Key);
            Assert.Equal(0, mun[mun.Count - 1].ToMyr);
            for (int i = 1; i < mun.Count; i++)
            {
                Assert.Equal(mun[i - 1].ToMyr, mun[i].FromMyr);
            }
        }

        [Fact]
        public void LayersAreDatedByNameAndWorld()
        {
            LayerAge mare = GeologicTime.AgeOf(L("MareBasalt"), "Mun");
            Assert.Equal("Volcanic", mare.Unit);
            Assert.InRange(mare.OldMyr, 3800, 4000);
            Assert.Equal("Differentiation", GeologicTime.AgeOf(L("IronCore"), "Duna").Unit);
            Assert.Equal("Primordial", GeologicTime.AgeOf(L("IronImpactor"), "Mun").Unit);
            Assert.Equal("Impact", GeologicTime.AgeOf(L("ImpactMeltBreccia"), "Mun").Unit);
            Assert.Equal("Bombardment", GeologicTime.AgeOf(L("Megaregolith"), "Mun").Unit);
            Assert.Equal("Surface", GeologicTime.AgeOf(L("Regolith"), "Mun").Unit);
            Assert.Equal("Primordial", GeologicTime.AgeOf(L("AmorphousIce"), "Lon").Unit);
            // Kerbin's sediments are young, Duna's ancient.
            Assert.True(GeologicTime.AgeOf(L("Limestone"), "Kerbin").OldMyr < 1000);
            Assert.True(GeologicTime.AgeOf(L("LayeredSediments"), "Duna").OldMyr > 3000);
            // "IcyCrust" is ice, not a granite crust.
            Assert.Equal("Ice", GeologicTime.AgeOf(L("IcyCrust"), "Vall").Unit);
        }

        [Fact]
        public void TheCfgsAgeWins()
        {
            LayerAge age = GeologicTime.AgeOf(new LayerSpec { Name = "MareBasalt", AgeOldMyr = 1200, AgeYoungMyr = 1000 }, "Mun");
            Assert.Equal(1200, age.OldMyr);
            Assert.Equal(1000, age.YoungMyr);
            Assert.Equal("Volcanic", age.Unit);
        }

        [Fact]
        public void EachMareFloodedAtItsOwnTime()
        {
            // Lucas: do the outer layers have different ages by place? Regional rock does.
            LayerSpec mare = L("MareBasalt");
            LayerAge whole = GeologicTime.AgeOf(mare, "Mun");
            var seen = new HashSet<double>();
            foreach (string biome in new[] { "Midlands", "Lowlands", "East Crater", "Northwest Crater", "Farside Crater", "Twin Craters" })
            {
                LayerAge here = GeologicTime.AgeOf(mare, "Mun", biome);
                Assert.InRange(here.OldMyr, whole.YoungMyr, whole.OldMyr + 1e-9);
                Assert.InRange(here.YoungMyr, whole.YoungMyr - 1e-9, whole.OldMyr);
                Assert.Equal(GeologicTime.PlaceShare * (whole.OldMyr - whole.YoungMyr), here.OldMyr - here.YoungMyr, 6);
                // The same place always gives the same age.
                Assert.Equal(here.OldMyr, GeologicTime.AgeOf(mare, "Mun", biome).OldMyr);
                seen.Add(here.OldMyr);
            }

            Assert.True(seen.Count >= 5, seen.Count + " different ages");
        }

        [Fact]
        public void GlobalUnitsAndTheCfgsAgesDoNotVary()
        {
            Assert.Equal(GeologicTime.AgeOf(L("IronCore"), "Duna").OldMyr, GeologicTime.AgeOf(L("IronCore"), "Duna", "Highlands").OldMyr);
            Assert.Equal(GeologicTime.AgeOf(L("Regolith"), "Mun").OldMyr, GeologicTime.AgeOf(L("Regolith"), "Mun", "Midlands").OldMyr);
            var set = new LayerSpec { Name = "MareBasalt", AgeOldMyr = 1200, AgeYoungMyr = 1000 };
            Assert.Equal(1200, GeologicTime.AgeOf(set, "Mun", "Midlands").OldMyr);
            Assert.Equal(GeologicTime.AgeOf(L("MareBasalt"), "Mun").OldMyr, GeologicTime.AgeOf(L("MareBasalt"), "Mun", null).OldMyr);
        }

        [Fact]
        public void RockStillFormingStaysYoungEverywhere()
        {
            // Kerbin's sediments are still being laid down: each place began at its own time and goes on to now.
            LayerAge here = GeologicTime.AgeOf(L("Limestone"), "Kerbin", "Shores");
            Assert.Equal(0, here.YoungMyr);
            Assert.InRange(here.OldMyr, 0.4 * 540, 540);
        }
    }
}
