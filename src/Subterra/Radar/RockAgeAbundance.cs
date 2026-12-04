using System;
using System.Collections.Generic;
using System.Threading;
using Subterra.Core.Environment;
using Subterra.Core.Model;

namespace Subterra
{
    /// <summary>
    /// The abundance of the <c>SubterraRockAge</c> resource: the geologic map as SCANsat draws it (Lucas: "un mapa
    /// geológico" in SCANsat). At a point it is the age of the rock there (<see cref="GeologicMap.RockAt"/>: the rock under
    /// the regolith, or a fresh crater's breccia; its age where it is, since regional rock formed at different times in
    /// different places, <see cref="GeologicTime.AgeOf(LayerSpec, string, string)"/>), in hundreds of millions of years read as a percentage: 39% is 3.9 Gyr.
    /// <see cref="ResourcePatch"/> returns it from <c>ResourceMap.GetAbundance</c>; SCANsat shows it wherever its resource
    /// scanners (or Subterra's radar, through <see cref="ScansatBridge"/>) have covered the ground.
    ///
    /// Cheap per point (SCANsat asks thousands): a biome lookup, then the rock and its age from a cache per body and biome.
    /// The blocks that come up to the ground (a few craters' breccias) are worked out with the terrain on the main thread,
    /// once per set of blocks; a call from another thread uses the last set.
    /// </summary>
    public static class RockAgeAbundance
    {
        public const string ResourceName = "SubterraRockAge";

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, State> States = new Dictionary<string, State>();
        private static int mainThread = -1;

        private sealed class State
        {
            public Strata Strata;
            public IReadOnlyList<InclusionSpec> Blocks;
            public List<ExposedBlock> Exposed = new List<ExposedBlock>();
            public readonly Dictionary<string, LayerSpec> RockByBiome = new Dictionary<string, LayerSpec>();
            public readonly Dictionary<LayerSpec, float> BlockShare = new Dictionary<LayerSpec, float>();
            public readonly Dictionary<string, float> BiomeShare = new Dictionary<string, float>();
        }

        /// <summary>Remembers the main thread (the loader calls it): the terrain is read only there.</summary>
        public static void MarkMainThread() => mainThread = Thread.CurrentThread.ManagedThreadId;

        /// <summary>The share at a point of <paramref name="body"/> (degrees); 0 for a body Subterra does not run on.</summary>
        public static float At(CelestialBody body, double lat, double lon)
        {
            LayerSpec rock = RockAt(body, lat, lon, out State state, out string biome);
            if (rock == null)
            {
                return 0f;
            }

            lock (Gate)
            {
                // A block (a crater's breccia) has one age; a column's rock has its place's.
                if (biome == null)
                {
                    if (!state.BlockShare.TryGetValue(rock, out float share))
                    {
                        share = (float)GeologicMap.AgeShare(GeologicTime.AgeOf(rock, body.bodyName));
                        state.BlockShare[rock] = share;
                    }

                    return share;
                }

                if (!state.BiomeShare.TryGetValue(biome, out float here))
                {
                    here = (float)GeologicMap.AgeShare(GeologicTime.AgeOf(rock, body.bodyName, biome));
                    state.BiomeShare[biome] = here;
                }

                return here;
            }
        }

        /// <summary>The rock the geologic map shows at a point, or null.</summary>
        public static LayerSpec RockAt(CelestialBody body, double lat, double lon) => RockAt(body, lat, lon, out _, out _);

        /// <summary>The blocks that come up to the ground on <paramref name="body"/> now (main thread), or none.</summary>
        public static List<ExposedBlock> Exposed(CelestialBody body)
        {
            if (body == null || !BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime))
            {
                return new List<ExposedBlock>();
            }

            return StateOf(runtime).Exposed;
        }

        /// <summary>Forgets every cache (a new game).</summary>
        public static void Reset()
        {
            lock (Gate)
            {
                States.Clear();
            }
        }

        // The rock, and the biome whose column gave it (null for a block).
        private static LayerSpec RockAt(CelestialBody body, double lat, double lon, out State state, out string biome)
        {
            state = null;
            biome = null;
            if (body == null || double.IsNaN(lat) || double.IsNaN(lon) || double.IsInfinity(lon)
                || !BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime))
            {
                return null;
            }

            state = StateOf(runtime);
            ExposedBlock block = GeologicMap.BlockAt(state.Exposed, lat, lon);
            if (block != null)
            {
                return block.Layer;
            }

            biome = KspSampler.Biome(body, lat, lon) ?? "";
            lock (Gate)
            {
                if (!state.RockByBiome.TryGetValue(biome, out LayerSpec rock))
                {
                    rock = GeologicMap.ColumnRock(runtime.Strata, body.bodyName, biome);
                    state.RockByBiome[biome] = rock;
                }

                if (rock == null)
                {
                    biome = null;
                }

                return rock;
            }
        }

        private static State StateOf(BodyRuntime runtime)
        {
            CelestialBody body = runtime.Body;
            State state;
            lock (Gate)
            {
                if (!States.TryGetValue(body.bodyName, out state) || state.Strata != runtime.Strata)
                {
                    state = new State { Strata = runtime.Strata };
                    States[body.bodyName] = state;
                }
            }

            // A new set of blocks (AsteroidalDetail sent its craters again): which come up to the ground, read from the terrain.
            IReadOnlyList<InclusionSpec> blocks = runtime.Strata.Inclusions;
            if (!ReferenceEquals(state.Blocks, blocks) && Thread.CurrentThread.ManagedThreadId == mainThread && body.pqsController != null)
            {
                List<ExposedBlock> exposed = GeologicMap.Exposed(runtime.Strata, (la, lo) => KspSampler.SurfaceRadius(body, la, lo));
                lock (Gate)
                {
                    state.Exposed = exposed;
                    state.Blocks = blocks;
                }

                if (exposed.Count > 0)
                {
                    Log.Info($"Geologic map: {body.bodyName} has {exposed.Count} block(s) of rock showing at the ground");
                }
            }

            return state;
        }
    }
}
