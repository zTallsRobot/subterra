using System;
using System.Collections.Generic;
using Subterra.Core.Model;
using Subterra.Core.Numerics;
using Subterra.Core.Tubes;

namespace Subterra.Core.Procedural
{
    /// <summary>
    /// The networks of one body: named sites plus procedural cells generated on demand. Readers on any
    /// thread see immutable snapshots; writes (AddNamed, AddCell) must come from one thread (KSP's main thread).
    /// </summary>
    public sealed class NetworkCatalog
    {
        private readonly BodySpec spec;
        private int version;
        private volatile Snapshot current = new Snapshot(new List<TubeNetwork>(), new Dictionary<CellId, IReadOnlyList<TubeNetwork>>(), new List<TubeNetwork>());

        public NetworkCatalog(BodySpec spec, double bodyRadius)
        {
            this.spec = spec;
            Grid = new CellGrid(bodyRadius);
        }

        public CellGrid Grid { get; }

        public BodySpec Spec => spec;

        public IReadOnlyList<TubeNetwork> Named => current.Named;

        /// <summary>Every network known so far (named first, then generated cells, then tunnels dug alone).</summary>
        public IEnumerable<TubeNetwork> All => current.All;

        public int ReadyCellCount => current.Cells.Count;

        /// <summary>
        /// Rises every time the set of networks changes (a site, a cell, a dug tunnel added, replaced or removed), so a
        /// reader that caches something derived from the networks can tell with one int compare. Any thread.
        /// </summary>
        public int Version => System.Threading.Volatile.Read(ref version);

        public void AddNamed(TubeNetwork network)
        {
            Snapshot old = current;
            var named = new List<TubeNetwork>(old.Named) { network };
            Publish(new Snapshot(named, old.Cells, old.Dug));
        }

        // Every change of the snapshot goes through here, so Version never misses one.
        private void Publish(Snapshot next)
        {
            current = next;
            System.Threading.Interlocked.Increment(ref version);
        }

        public bool IsCellReady(CellId c) => current.Cells.ContainsKey(c);

        /// <summary>The procedural networks of a generated cell (false if it is not generated yet). Any thread.</summary>
        public bool TryGetCell(CellId c, out IReadOnlyList<TubeNetwork> networks) => current.Cells.TryGetValue(c, out networks);

        public void AddCell(CellId c, List<TubeNetwork> networks)
        {
            Snapshot old = current;
            var cells = new Dictionary<CellId, IReadOnlyList<TubeNetwork>>(old.Cells) { [c] = networks.ToArray() };
            Publish(new Snapshot(old.Named, cells, old.Dug));
        }

        /// <summary>Adds a tunnel dug by the player that stands alone, or replaces it if one with its id is there.</summary>
        public void PutDug(TubeNetwork network)
        {
            Snapshot old = current;
            var dug = new List<TubeNetwork>(old.Dug);
            int index = dug.FindIndex(n => n.Id == network.Id);
            if (index >= 0)
            {
                dug[index] = network;
            }
            else
            {
                dug.Add(network);
            }

            Publish(new Snapshot(old.Named, old.Cells, dug));
        }

        /// <summary>Removes a standalone dug tunnel (it joined another network); false if it was not there.</summary>
        public bool RemoveDug(string id)
        {
            Snapshot old = current;
            var dug = new List<TubeNetwork>(old.Dug);
            if (dug.RemoveAll(n => n.Id == id) == 0)
            {
                return false;
            }

            Publish(new Snapshot(old.Named, old.Cells, dug));
            return true;
        }

        /// <summary>
        /// Swaps the network with <paramref name="network"/>'s id (named, in a cell or dug) for it: a network a tunnel
        /// was joined into. False if no network has that id.
        /// </summary>
        public bool Replace(TubeNetwork network)
        {
            Snapshot old = current;
            int named = old.Named.FindIndex(n => n.Id == network.Id);
            if (named >= 0)
            {
                var list = new List<TubeNetwork>(old.Named) { [named] = network };
                Publish(new Snapshot(list, old.Cells, old.Dug));
                return true;
            }

            foreach (KeyValuePair<CellId, IReadOnlyList<TubeNetwork>> cell in old.Cells)
            {
                for (int i = 0; i < cell.Value.Count; i++)
                {
                    if (cell.Value[i].Id == network.Id)
                    {
                        var nets = new TubeNetwork[cell.Value.Count];
                        for (int j = 0; j < nets.Length; j++)
                        {
                            nets[j] = j == i ? network : cell.Value[j];
                        }

                        var cells = new Dictionary<CellId, IReadOnlyList<TubeNetwork>>(old.Cells) { [cell.Key] = nets };
                        Publish(new Snapshot(old.Named, cells, old.Dug));
                        return true;
                    }
                }
            }

            if (old.Dug.Exists(n => n.Id == network.Id))
            {
                PutDug(network);
                return true;
            }

            return false;
        }

        /// <summary>Cells near the point whose procedural networks have not been generated (none without TUBE_FIELD).</summary>
        public IEnumerable<CellId> MissingCellsNear(Vec3d bodyPos, double radius)
        {
            if (spec.Fields.Count == 0)
            {
                yield break;
            }

            Snapshot snapshot = current;
            foreach (CellId c in Grid.Near(bodyPos.Normalized, radius))
            {
                if (!snapshot.Cells.ContainsKey(c))
                {
                    yield return c;
                }
            }
        }

        /// <summary>Networks whose bounds come within <paramref name="radius"/> of the point.</summary>
        public IEnumerable<TubeNetwork> NetworksNear(Vec3d bodyPos, double radius)
        {
            Snapshot snapshot = current;
            if (snapshot.AllWithin(bodyPos, radius))
            {
                yield break;
            }

            foreach (TubeNetwork net in snapshot.All)
            {
                if (net.Bounds.DistanceTo(net.ToLocal(bodyPos)) <= radius)
                {
                    yield return net;
                }
            }
        }

        /// <summary>The network whose void contains the point, or null.</summary>
        public TubeNetwork FindContaining(Vec3d bodyPos)
        {
            Snapshot snapshot = current;
            if (snapshot.AllWithin(bodyPos, 0))
            {
                return null;
            }

            foreach (TubeNetwork net in snapshot.All)
            {
                Vec3 local = net.ToLocal(bodyPos);
                if (net.Bounds.Contains(local) && net.IsInside(local))
                {
                    return net;
                }
            }

            return null;
        }

        /// <summary>A network whose void is within <paramref name="margin"/> m of the point (or contains it), or null.</summary>
        public TubeNetwork FindNear(Vec3d bodyPos, float margin)
        {
            Snapshot snapshot = current;
            // The box grown by the margin on every side reaches √3 of it at its corners.
            if (snapshot.AllWithin(bodyPos, margin * 1.7320508))
            {
                return null;
            }

            foreach (TubeNetwork net in snapshot.All)
            {
                Vec3 local = net.ToLocal(bodyPos);
                if (WithinBounds(net.Bounds, local, margin) && net.Sdf.Distance(local) < margin)
                {
                    return net;
                }
            }

            return null;
        }

        // Inside the box grown by the margin on every side (a point just outside a void is outside its box too).
        private static bool WithinBounds(Aabb b, Vec3 p, float margin) =>
            p.X >= b.Min.X - margin && p.Y >= b.Min.Y - margin && p.Z >= b.Min.Z - margin
            && p.X <= b.Max.X + margin && p.Y <= b.Max.Y + margin && p.Z <= b.Max.Z + margin;

        public TubeNetwork Find(string id)
        {
            foreach (TubeNetwork net in current.All)
            {
                if (net.Id == id)
                {
                    return net;
                }
            }

            return null;
        }

        private sealed class Snapshot
        {
            public Snapshot(List<TubeNetwork> named, Dictionary<CellId, IReadOnlyList<TubeNetwork>> cells, List<TubeNetwork> dug)
            {
                Named = named;
                Cells = cells;
                Dug = dug;
                var all = new List<TubeNetwork>(named);
                foreach (IReadOnlyList<TubeNetwork> cell in cells.Values)
                {
                    all.AddRange(cell);
                }

                all.AddRange(dug);
                All = all.ToArray();
                foreach (TubeNetwork net in All)
                {
                    reach = Math.Max(reach, net.Anchor.Length + FarthestCorner(net.Bounds));
                }
            }

            /// <summary>
            /// Every network, in one array: the queries below walk it several times a frame (camera, every vessel), without the
            /// enumerators (1 KB of garbage per query) that walking the cells one by one made.
            /// </summary>
            public TubeNetwork[] All { get; }

            // Distance from the body's centre to the farthest point of any network's box (0 with no networks).
            private readonly double reach;

            /// <summary>
            /// True if every network's box ends more than <paramref name="margin"/> m closer to the body's centre than the point
            /// (a craft in orbit): no need to ask them one by one. The slack covers the rounding of local coordinates (floats).
            /// </summary>
            public bool AllWithin(Vec3d bodyPos, double margin)
            {
                double r = bodyPos.Length;
                return r > reach + margin + 1 + r * 1e-6;
            }

            private static double FarthestCorner(Aabb b)
            {
                double x = Math.Max(Math.Abs((double)b.Min.X), Math.Abs((double)b.Max.X));
                double y = Math.Max(Math.Abs((double)b.Min.Y), Math.Abs((double)b.Max.Y));
                double z = Math.Max(Math.Abs((double)b.Min.Z), Math.Abs((double)b.Max.Z));
                return Math.Sqrt(x * x + y * y + z * z);
            }

            public List<TubeNetwork> Named { get; }

            public Dictionary<CellId, IReadOnlyList<TubeNetwork>> Cells { get; }

            /// <summary>Tunnels dug by the player that do not reach any network yet.</summary>
            public List<TubeNetwork> Dug { get; }
        }
    }
}
