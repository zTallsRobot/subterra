using System;
using System.Collections.Generic;
using Subterra.Core.Model;
using Subterra.Core.Numerics;

namespace Subterra.Core.Environment
{
    /// <summary>Rock layers by depth and biome: the first layer (in cfg order) covering the depth and the biome wins.</summary>
    public sealed class Strata
    {
        private readonly IReadOnlyList<LayerSpec> layers;
        private readonly Dictionary<string, Entry> columns = new Dictionary<string, Entry>();
        private readonly object gate = new object();
        private readonly IReadOnlyList<InclusionSpec> own;
        private readonly Dictionary<string, IReadOnlyList<InclusionSpec>> external = new Dictionary<string, IReadOnlyList<InclusionSpec>>();
        private volatile Blocks blocks;

        public Strata(IReadOnlyList<LayerSpec> layers, IReadOnlyList<InclusionSpec> inclusions = null, double bodyRadius = 0)
        {
            this.layers = layers ?? new List<LayerSpec>();
            own = inclusions ?? new List<InclusionSpec>();
            BodyRadius = bodyRadius;
            blocks = new Blocks(new List<InclusionSpec>(own), bodyRadius);
        }

        /// <summary>
        /// Blocks of other rock off the body's centre: the ones other mods gave it (AsteroidalDetail's impacts: a crater's
        /// breccia, its impactor, its central uplift) first, then its own (Gilly's iron and olivine).
        /// </summary>
        public IReadOnlyList<InclusionSpec> Inclusions => blocks.All;

        /// <summary>Only the body's own blocks, from its config.</summary>
        public IReadOnlyList<InclusionSpec> OwnInclusions => own;

        public double BodyRadius { get; }

        /// <summary>
        /// Puts the blocks from <paramref name="source"/> (a mod, say) in place of the ones it gave before; null or empty
        /// takes them away. Safe from any thread: readers keep the set they started with.
        /// </summary>
        public void SetExternal(string source, IReadOnlyList<InclusionSpec> inclusions)
        {
            lock (gate)
            {
                if (inclusions == null || inclusions.Count == 0)
                {
                    external.Remove(source ?? "");
                }
                else
                {
                    external[source ?? ""] = new List<InclusionSpec>(inclusions);
                }

                var all = new List<InclusionSpec>();
                foreach (KeyValuePair<string, IReadOnlyList<InclusionSpec>> pair in external)
                {
                    all.AddRange(pair.Value);
                }

                all.AddRange(own);
                blocks = new Blocks(all, BodyRadius);
            }
        }

        /// <summary>The rock of the inclusion holding <paramref name="bodyPos"/> (body frame), or null.</summary>
        public LayerSpec InclusionAt(Vec3d bodyPos)
        {
            Blocks b = blocks;
            if (b.All.Count == 0 || BodyRadius <= 0)
            {
                return null;
            }

            for (int i = 0; i < b.All.Count; i++)
            {
                if ((bodyPos - b.Centres[i]).LengthSquared <= b.Reach2[i] && b.All[i].Contains(bodyPos, BodyRadius))
                {
                    return b.All[i].Layer;
                }
            }

            return null;
        }

        /// <summary>
        /// <see cref="InclusionAt"/> for points within <paramref name="reach"/> of <paramref name="centre"/> (a chunk's): only
        /// the blocks that come that near are tried. Null if none does.
        /// </summary>
        public Func<Vec3d, LayerSpec> InclusionsNear(Vec3d centre, double reach)
        {
            Blocks b = blocks;
            if (b.All.Count == 0 || BodyRadius <= 0)
            {
                return null;
            }

            var near = new List<InclusionSpec>();
            for (int i = 0; i < b.All.Count; i++)
            {
                double most = Math.Sqrt(b.Reach2[i]) + Math.Max(0, reach);
                if ((centre - b.Centres[i]).LengthSquared <= most * most)
                {
                    near.Add(b.All[i]);
                }
            }

            if (near.Count == 0)
            {
                return null;
            }

            double radius = BodyRadius;
            return p =>
            {
                foreach (InclusionSpec inclusion in near)
                {
                    if (inclusion.Contains(p, radius))
                    {
                        return inclusion.Layer;
                    }
                }

                return null;
            };
        }

        /// <summary>The rock at a point: an inclusion's if it holds it, else the layer at its depth.</summary>
        public LayerSpec LayerAt(Vec3d bodyPos, double depth, string biome) => InclusionAt(bodyPos) ?? LayerAt(depth, biome);

        public IReadOnlyList<LayerSpec> Layers => layers;

        public LayerSpec LayerAt(double depth, string biome)
        {
            LayerSpec deepest = null;
            foreach (LayerSpec layer in layers)
            {
                if (!Applies(layer, biome))
                {
                    continue;
                }

                if (layer.Top <= depth && depth < layer.Bottom)
                {
                    return layer;
                }

                if (deepest == null || layer.Bottom > deepest.Bottom)
                {
                    deepest = layer;
                }
            }

            // Past the column's last layer (it ends at the body's mean radius, and a hole begun on high ground goes deeper than
            // that to reach the centre): still that layer. Lucas saw the rock turn plain grey, unlit, at a body's very centre.
            return deepest != null && depth >= deepest.Bottom ? deepest : null;
        }

        /// <summary>The layers seen going down at a point of <paramref name="biome"/>, top first.</summary>
        public IReadOnlyList<LayerSpec> Column(string biome) => Get(biome).Column;

        /// <summary>
        /// The depth intervals of <paramref name="biome"/>'s column, top first, each with the layer that
        /// wins it (consecutive intervals of one layer merged; gaps without a layer left out). The last
        /// bottom may be infinite.
        /// </summary>
        public IReadOnlyList<LayerSpan> Spans(string biome) => Get(biome).Spans;

        private Entry Get(string biome)
        {
            string key = biome ?? "";
            lock (gate)
            {
                if (columns.TryGetValue(key, out Entry cached))
                {
                    return cached;
                }
            }

            // Walk the layer boundaries; the winner of each interval (by its midpoint) owns it.
            var bounds = new SortedSet<double> { 0 };
            foreach (LayerSpec layer in layers)
            {
                bounds.Add(Math.Max(0, layer.Top));
                if (!double.IsInfinity(layer.Bottom))
                {
                    bounds.Add(layer.Bottom);
                }
            }

            var spans = new List<LayerSpan>();
            var column = new List<LayerSpec>();
            var edges = new List<double>(bounds);
            for (int i = 0; i < edges.Count; i++)
            {
                double top = edges[i];
                bool open = i + 1 == edges.Count;
                double mid = open ? top + 1 : (top + edges[i + 1]) * 0.5;
                LayerSpec winner = LayerAt(mid, biome);
                if (winner == null)
                {
                    continue;
                }

                // Below every finite boundary the winner runs to its own (infinite) bottom.
                double bottom = open ? winner.Bottom : edges[i + 1];
                int last = spans.Count - 1;
                if (last >= 0 && spans[last].Layer == winner && spans[last].Bottom == top)
                {
                    spans[last] = new LayerSpan(spans[last].Top, bottom, winner);
                }
                else
                {
                    spans.Add(new LayerSpan(top, bottom, winner));
                }

                if (column.Count == 0 || column[column.Count - 1] != winner)
                {
                    column.Add(winner);
                }
            }

            var entry = new Entry(column, spans);
            lock (gate)
            {
                columns[key] = entry;
            }

            return entry;
        }

        private static bool Applies(LayerSpec layer, string biome)
        {
            if (layer.Where == null || layer.Where.Count == 0)
            {
                return true;
            }

            foreach (string where in layer.Where)
            {
                if (where == "*" || string.Equals(where, biome, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class Entry
        {
            public Entry(IReadOnlyList<LayerSpec> column, IReadOnlyList<LayerSpan> spans)
            {
                Column = column;
                Spans = spans;
            }

            public IReadOnlyList<LayerSpec> Column { get; }

            public IReadOnlyList<LayerSpan> Spans { get; }
        }

        // The blocks in force, with their centres and reach (squared) worked out once: a point is tried against a block
        // only when it is near enough (a crater's few blocks among many).
        private sealed class Blocks
        {
            public Blocks(List<InclusionSpec> all, double bodyRadius)
            {
                All = all;
                Centres = new Vec3d[all.Count];
                Reach2 = new double[all.Count];
                for (int i = 0; i < all.Count; i++)
                {
                    Centres[i] = all[i].Centre(bodyRadius);
                    double most = all[i].Radius * (1 + all[i].Lumpiness);
                    Reach2[i] = most * most;
                }
            }

            public IReadOnlyList<InclusionSpec> All { get; }

            public Vec3d[] Centres { get; }

            public double[] Reach2 { get; }
        }
    }

    /// <summary>A depth interval (m) of a column and the layer that wins it.</summary>
    public readonly struct LayerSpan
    {
        public readonly double Top;
        public readonly double Bottom;
        public readonly LayerSpec Layer;

        public LayerSpan(double top, double bottom, LayerSpec layer)
        {
            Top = top;
            Bottom = bottom;
            Layer = layer;
        }
    }
}
