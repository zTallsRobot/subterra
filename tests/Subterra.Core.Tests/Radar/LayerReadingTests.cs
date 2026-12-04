using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Model;
using Subterra.Core.Numerics;
using Subterra.Core.Radar;
using Xunit;

namespace Subterra.Core.Tests.Radar
{
    // Lucas: "se puede ver la edad de las capas en un instrumento". The ground radar lists the layers it read, with their ages.
    public class LayerReadingTests
    {
        private static readonly LayerSpec Regolith = new LayerSpec { Name = "Regolith", Top = 0, Bottom = 4, Density = 1.6 };
        private static readonly LayerSpec Mare = new LayerSpec { Name = "MareBasalt", Top = 4, Bottom = 60, Density = 3.1 };
        private static readonly LayerSpec Breccia = new LayerSpec { Name = "Megaregolith", Top = 60, Bottom = 1e9, Density = 2.6 };

        private static List<LayerSpan> Spans() => new List<LayerSpan>
        {
            new LayerSpan(0, 4, Regolith), new LayerSpan(4, 60, Mare), new LayerSpan(60, double.PositiveInfinity, Breccia),
        };

        private static (SubsurfaceTarget, Detection) Boundary(double depth, LayerSpec below, DetectionLevel level) =>
            (new SubsurfaceTarget { Id = "layer:" + depth, Kind = TargetKind.LayerBoundary, Depth = depth, Host = below, Position = Vec3d.Zero },
             new Detection(level, 1, depth, depth));

        [Fact]
        public void TheLayersReadGoDownToTheDeepestBoundarySeen()
        {
            var seen = new List<(SubsurfaceTarget, Detection)> { Boundary(60, Breccia, DetectionLevel.Detected), Boundary(4, Mare, DetectionLevel.Hint) };
            List<SeenLayer> layers = LayerReading.FromSample(Spans(), seen);
            Assert.Equal(3, layers.Count);
            Assert.Same(Regolith, layers[0].Layer);
            Assert.Equal(4, layers[0].Bottom);
            Assert.Same(Mare, layers[1].Layer);
            Assert.Equal(60, layers[1].Bottom);
            Assert.Same(Breccia, layers[2].Layer);
            Assert.Null(layers[2].Bottom);
            // And each one's age is the geologic one: the mare basalt formed 3.9 to 3.1 Gyr ago on the Mun.
            Assert.Equal("Volcanic", GeologicTime.AgeOf(layers[1].Layer, "Mun").Unit);
        }

        [Fact]
        public void WithoutBoundariesOnlyTheGroundUnderfootIsKnown()
        {
            List<SeenLayer> layers = LayerReading.FromSample(Spans(), new List<(SubsurfaceTarget, Detection)> { Boundary(4, Mare, DetectionLevel.None) });
            SeenLayer only = Assert.Single(layers);
            Assert.Same(Regolith, only.Layer);
            Assert.Null(only.Bottom);
            Assert.Empty(LayerReading.FromSample(new List<LayerSpan>(), null));
        }
    }
}
