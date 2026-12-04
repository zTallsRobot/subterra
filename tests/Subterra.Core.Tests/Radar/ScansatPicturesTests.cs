using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Radar;
using Xunit;

namespace Subterra.Core.Tests.Radar
{
    // Lucas: "similar a su hermano AD, haz todos los instrumentos de scansat compatibles con el mod". SCANsat's cameras and
    // synthetic-aperture radar photograph the ground: in their pictures, the caves' openings.
    public class ScansatPicturesTests
    {
        private static readonly Instrument Imager = Instrument.Imager();

        private static SubsurfaceTarget Opening(double width, double depth = 0, TargetKind kind = TargetKind.Void, double lat = 10, double lon = 20) => new SubsurfaceTarget
        {
            Id = "N#3",
            NetworkId = "N",
            PrimitiveIndex = 3,
            Kind = kind,
            Lat = lat,
            Lon = lon,
            Width = width,
            Height = 30,
            Length = width,
            Depth = depth,
        };

        private static Detection Picture(SubsurfaceTarget t, double altitude) =>
            DetectionModel.Evaluate(Imager, ScanGeometry.Orbital(altitude), t, new LayerSpan[0]);

        [Fact]
        public void ASharpPictureFindsAnOpeningWhereItIs()
        {
            Detection d = Picture(Opening(12), Instrument.ImagerSharpAltitude);
            Assert.Equal(DetectionLevel.Detected, d.Level);
            Assert.Equal(6, d.Uncertainty, 6);
            Assert.Equal(0, d.DepthMin);
        }

        [Fact]
        public void ACoarsePictureOnlyHintsAtTheWideOpenings()
        {
            Assert.Equal(DetectionLevel.None, Picture(Opening(12), Instrument.ImagerCoarseAltitude).Level);
            Detection wide = Picture(Opening(40), Instrument.ImagerCoarseAltitude);
            Assert.Equal(DetectionLevel.Hint, wide.Level);
            Assert.True(wide.Uncertainty > 1000);
            Assert.Equal(DetectionLevel.Detected, Picture(Opening(120), Instrument.ImagerCoarseAltitude).Level);
        }

        [Fact]
        public void PicturesDoNotSeeUnderTheGround()
        {
            Assert.Equal(DetectionLevel.None, Picture(Opening(30, depth: 5), Instrument.ImagerSharpAltitude).Level);
            Assert.Equal(DetectionLevel.None, Picture(Opening(30, kind: TargetKind.Sealed), Instrument.ImagerSharpAltitude).Level);
            Assert.Equal(DetectionLevel.None, Picture(Opening(30, kind: TargetKind.LayerBoundary), Instrument.ImagerSharpAltitude).Level);
            // Nor does the radar's own model take them for an orbital radar or a ground scan.
            Assert.Equal(DetectionLevel.None, DetectionModel.Evaluate(Imager, ScanGeometry.Ground(default, default), Opening(30), new LayerSpan[0]).Level);
        }

        [Fact]
        public void ScansatsDegreesFillTheirSixteenCells()
        {
            var coverage = new short[ScanFold.Width, ScanFold.Height];
            coverage[9, 100] = ScanFoldTypes.VisualHiRes;
            coverage[10, 100] = ScanFoldTypes.Biome;
            var grid = new CoverageGrid();
            byte code = CoverageGrid.Encode(Instrument.ImagerSharpAltitude);
            Assert.Equal(1, ScanFold.Unfold(coverage, ScanFoldTypes.VisualHiRes, grid, code));
            // Degree [lon 9, lat 100]: longitudes -171..-170, latitudes 10..11.
            Assert.Equal(code, grid.GetCell(CoverageGrid.RowOf(10.1), CoverageGrid.ColumnOf(-170.9)));
            Assert.Equal(code, grid.GetCell(CoverageGrid.RowOf(10.9), CoverageGrid.ColumnOf(-170.1)));
            Assert.Equal(0, grid.GetCell(CoverageGrid.RowOf(10.5), CoverageGrid.ColumnOf(-169.5)));
            int version = grid.Version;
            // Nothing new: nothing raised, the version stays.
            Assert.Equal(0, ScanFold.Unfold(coverage, ScanFoldTypes.VisualHiRes, grid, code));
            Assert.Equal(version, grid.Version);
            // Only what was gained since an earlier copy is looked at.
            var before = (short[,])coverage.Clone();
            coverage[11, 100] = ScanFoldTypes.VisualHiRes;
            Assert.Equal(1, ScanFold.Unfold(coverage, before, ScanFoldTypes.VisualHiRes, grid, code));
        }

        [Fact]
        public void ACoarsePictureNeverLowersASharpOne()
        {
            var grid = new CoverageGrid();
            byte sharp = CoverageGrid.Encode(Instrument.ImagerSharpAltitude), coarse = CoverageGrid.Encode(Instrument.ImagerCoarseAltitude);
            Assert.True(sharp > coarse);
            Assert.True(grid.RaiseBlock(0, 0, 4, 4, sharp));
            Assert.False(grid.RaiseBlock(0, 0, 4, 4, coarse));
            Assert.Equal(sharp, grid.GetCell(3, 3));
        }

        [Fact]
        public void TheSurveyReadsThePicturesGrid()
        {
            var survey = new OrbitalSurvey(Instrument.Eco(), Instrument.Plomada());
            var pictures = new CoverageGrid();
            SubsurfaceTarget t = Opening(12);
            var results = new List<SurveyResult>();
            Assert.False(survey.Evaluate(t, null, null, pictures, null, results));
            pictures.RaiseBlock(CoverageGrid.RowOf(t.Lat), CoverageGrid.ColumnOf(t.Lon), 1, 1, CoverageGrid.Encode(Instrument.ImagerSharpAltitude));
            Assert.True(survey.Evaluate(t, null, null, pictures, null, results));
            SurveyResult r = Assert.Single(results);
            Assert.Equal(InstrumentKind.Imager, r.Kind);
            Assert.Equal(DetectionLevel.Detected, r.Detection.Level);
            // The same picture again: not looked at twice.
            Assert.False(survey.Evaluate(t, null, null, pictures, null, results));
        }

        // SCANsat's scan types, as the bridge names them (the bridge lives in the KSP assembly).
        private static class ScanFoldTypes
        {
            public const short Biome = 8, VisualHiRes = 64;
        }
    }
}
