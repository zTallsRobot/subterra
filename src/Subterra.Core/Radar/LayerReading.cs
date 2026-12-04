using System;
using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Model;

namespace Subterra.Core.Radar
{
    /// <summary>A rock layer the ground radar read under it: from <see cref="Top"/> down to <see cref="Bottom"/> (m; null: deeper than it saw).</summary>
    public readonly struct SeenLayer
    {
        public SeenLayer(double top, double? bottom, LayerSpec layer)
        {
            Top = top;
            Bottom = bottom;
            Layer = layer;
        }

        public double Top { get; }

        public double? Bottom { get; }

        public LayerSpec Layer { get; }
    }

    /// <summary>
    /// What the ground radar (Zahori) tells of the rock under it (Lucas: "se puede ver la edad de las capas en un
    /// instrumento"): the layer it stands on, then one more at every boundary it detected, top to bottom. Each comes with its
    /// age and kind of unit (<see cref="GeologicTime.AgeOf"/>) in the part's window. Pure.
    /// </summary>
    public static class LayerReading
    {
        /// <summary>The layers of a sample: the top span's, then those under the boundaries the sample detected, by depth.</summary>
        public static List<SeenLayer> FromSample(IReadOnlyList<LayerSpan> spans, IEnumerable<(SubsurfaceTarget t, Detection d)> seen)
        {
            var result = new List<SeenLayer>();
            if (spans == null || spans.Count == 0 || spans[0].Layer == null)
            {
                return result;
            }

            var boundaries = new List<SubsurfaceTarget>();
            if (seen != null)
            {
                foreach ((SubsurfaceTarget t, Detection d) in seen)
                {
                    if (t != null && t.Kind == TargetKind.LayerBoundary && t.Host != null && d.Level != DetectionLevel.None)
                    {
                        boundaries.Add(t);
                    }
                }
            }

            boundaries.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            double top = 0;
            LayerSpec layer = spans[0].Layer;
            foreach (SubsurfaceTarget b in boundaries)
            {
                if (b.Depth <= top || ReferenceEquals(b.Host, layer))
                {
                    continue;
                }

                result.Add(new SeenLayer(top, b.Depth, layer));
                top = b.Depth;
                layer = b.Host;
            }

            result.Add(new SeenLayer(top, null, layer));
            return result;
        }
    }
}
