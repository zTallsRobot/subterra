using Subterra.Core.Radar;
using Xunit;

namespace Subterra.Core.Tests.Radar
{
    // Lucas: integrate the radar with SCANsat. The radar's coverage, folded into SCANsat's 1-degree grid.
    public class ScanFoldTests
    {
        [Fact]
        public void AScannedCellCoversItsDegreeInScansatsIndexing()
        {
            var grid = new CoverageGrid();
            // A narrow swath at latitude 10.1, longitude -170.4: SCANsat's degree [lon 9, lat 100].
            grid.MarkSwath(10.1, -170.4, 1, 600000, 30000);
            var coverage = new short[ScanFold.Width, ScanFold.Height];
            coverage[0, 0] = 2;
            Assert.Equal(1, ScanFold.Fold(grid, coverage, 129));
            Assert.Equal(129, coverage[9, 100]);
            Assert.Equal(2, coverage[0, 0]);
            Assert.Equal(0, coverage[10, 100]);
            // Folding again gains nothing; bits SCANsat set itself stay.
            Assert.Equal(0, ScanFold.Fold(grid, coverage, 129));
            coverage[9, 100] = 6;
            Assert.Equal(1, ScanFold.Fold(grid, coverage, 129));
            Assert.Equal(135, coverage[9, 100]);
        }

        [Fact]
        public void AnEmptyGridFoldsToNothing()
        {
            var coverage = new short[ScanFold.Width, ScanFold.Height];
            Assert.Equal(0, ScanFold.Fold(new CoverageGrid(), coverage, 128));
        }
    }
}
