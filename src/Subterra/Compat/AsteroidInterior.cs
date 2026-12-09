using System;
using System.Collections.Generic;
using System.Reflection;
using Subterra.Core.Model;

namespace Subterra
{
    /// <summary>
    /// The inside of AsteroidalDetail's asteroids, read through its <c>AsteroidalDetail.InteriorApi</c> by reflection (no
    /// reference to AD: Subterra runs without it). Lucas: drill to the core of the asteroids, with layers by size and type
    /// and caves in the biggest. AD works out the layers and caves; Subterra's core drill bores through them. Points are
    /// in the asteroid's own frame, metres from its centre.
    /// </summary>
    internal static class AsteroidInterior
    {
        private static bool searched;
        private static MethodInfo touching, resting, layers, caveOnHole, nearestCave, cavesKnown, caveReached, radius, kind, hole;
        private static readonly Dictionary<string, List<LayerSpec>> Holes = new Dictionary<string, List<LayerSpec>>();
        private static readonly Dictionary<string, List<LayerSpec>> Layers = new Dictionary<string, List<LayerSpec>>();

        /// <summary>Whether AD (with its interior API, version 1 or later) is installed.</summary>
        public static bool Available
        {
            get
            {
                if (!searched)
                {
                    searched = true;
                    Find();
                }

                return touching != null;
            }
        }

        private static void Find()
        {
            try
            {
                foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
                {
                    Type api = loaded.assembly.GetType("AsteroidalDetail.InteriorApi", false);
                    if (api == null)
                    {
                        continue;
                    }

                    FieldInfo version = api.GetField("Version", BindingFlags.Public | BindingFlags.Static);
                    if (version == null || System.Convert.ToInt32(version.GetValue(null)) < 1)
                    {
                        Log.Warn("AsteroidalDetail is too old for drilling into asteroids (no InteriorApi version 1)");
                        return;
                    }

                    touching = api.GetMethod("Touching");
                    resting = api.GetMethod("Resting");
                    layers = api.GetMethod("Layers");
                    caveOnHole = api.GetMethod("CaveOnHole");
                    nearestCave = api.GetMethod("NearestCave");
                    cavesKnown = api.GetMethod("CavesKnown");
                    caveReached = api.GetMethod("CaveReached");
                    radius = api.GetMethod("Radius");
                    kind = api.GetMethod("Kind");
                    // Version 2 (AD 0.1.66): the hole's own layers - a contact binary's lobes, veins.
                    hole = api.GetMethod("Hole");
                    Log.Info("AsteroidalDetail found: the core drill can bore into its asteroids");
                    return;
                }
            }
            catch (Exception e)
            {
                touching = null;
                Log.Warn($"AsteroidalDetail's interior could not be read: {e.Message}");
            }
        }

        /// <summary>The asteroid a world point touches (within <paramref name="reach"/> m of its surface).</summary>
        public static bool Touching(Vector3d world, double reach, out string key, out string name, out double[] point, out double height)
        {
            key = name = null;
            point = null;
            height = double.MaxValue;
            if (!Available)
            {
                return false;
            }

            object[] args = { world, reach, null, null, null, null };
            if (!(bool)touching.Invoke(null, args))
            {
                return false;
            }

            key = (string)args[2];
            name = (string)args[3];
            point = (double[])args[4];
            height = (double)args[5];
            return key != null && point != null && point.Length >= 3;
        }

        /// <summary>Whether a craft at that point rests on an asteroid (close and still).</summary>
        public static bool Resting(Vector3d world, Vector3d velocity, double reach, double maxSpeed) =>
            Available && resting != null && (bool)resting.Invoke(null, new object[] { world, velocity, reach, maxSpeed });

        public static double Radius(string key) => Available && radius != null ? (double)radius.Invoke(null, new object[] { key }) : 0;

        /// <summary>The asteroid's spectral type (S, C, M...) and kind of inside ("Rubble", "Differentiated"...).</summary>
        public static string Kind(string key, out string spectralType)
        {
            spectralType = "";
            if (!Available || kind == null)
            {
                return "";
            }

            object[] args = { key, null };
            string result = (string)kind.Invoke(null, args);
            spectralType = (string)args[1] ?? "";
            return result ?? "";
        }

        /// <summary>The asteroid's layers from the surface down, as Subterra layers (cached per asteroid).</summary>
        public static List<LayerSpec> LayersOf(string key)
        {
            if (Layers.TryGetValue(key, out List<LayerSpec> list))
            {
                return list;
            }

            list = new List<LayerSpec>();
            if (Available && layers != null)
            {
                object[] args = { key, null, null, null, null, null, null };
                if ((bool)layers.Invoke(null, args))
                {
                    var names = (string[])args[1];
                    var titles = (string[])args[2];
                    var tops = (double[])args[3];
                    var bottoms = (double[])args[4];
                    var hardness = (double[])args[5];
                    var density = (double[])args[6];
                    for (int i = 0; i < names.Length; i++)
                    {
                        list.Add(new LayerSpec
                        {
                            Name = names[i],
                            DisplayName = titles[i],
                            Top = tops[i],
                            Bottom = bottoms[i],
                            Hardness = hardness[i],
                            Density = density[i],
                        });
                    }
                }
            }

            // Not cached while the asteroid is not loaded yet (no layers): asked again next time.
            if (list.Count > 0)
            {
                Layers[key] = list;
            }

            return list;
        }

        /// <summary>
        /// What a hole from <paramref name="point"/> to the centre goes through (AD 0.1.66 and later): a contact binary's lobe
        /// layers and veins, each vein with its resource in <see cref="LayerSpec.Yields"/> (share of its rock). Falls back to
        /// <see cref="LayersOf"/> with an older AD. Cached per hole (<paramref name="holeId"/>).
        /// </summary>
        public static List<LayerSpec> HoleOf(string key, string holeId, double[] point)
        {
            if (hole == null || !Available)
            {
                return LayersOf(key);
            }

            if (Holes.TryGetValue(holeId, out List<LayerSpec> list))
            {
                return list;
            }

            list = new List<LayerSpec>();
            object[] args = { key, point, null, null, null, null, null, null, null, null };
            if ((bool)hole.Invoke(null, args))
            {
                var names = (string[])args[2];
                var titles = (string[])args[3];
                var tops = (double[])args[4];
                var bottoms = (double[])args[5];
                var hardness = (double[])args[6];
                var density = (double[])args[7];
                var resources = (string[])args[8];
                var richness = (double[])args[9];
                for (int i = 0; i < names.Length; i++)
                {
                    var layer = new LayerSpec
                    {
                        Name = names[i],
                        DisplayName = titles[i],
                        Top = tops[i],
                        Bottom = bottoms[i],
                        Hardness = hardness[i],
                        Density = density[i],
                    };
                    if (!string.IsNullOrEmpty(resources[i]) && richness[i] > 0)
                    {
                        layer.Yields[resources[i]] = richness[i];
                    }

                    list.Add(layer);
                }
            }

            if (list.Count == 0)
            {
                return LayersOf(key);
            }

            Holes[holeId] = list;
            return list;
        }

        /// <summary>The layer at a depth (m) down a hole.</summary>
        public static LayerSpec LayerAt(List<LayerSpec> list, double depth)
        {
            foreach (LayerSpec layer in list)
            {
                if (depth < layer.Bottom)
                {
                    return layer;
                }
            }

            return list.Count > 0 ? list[list.Count - 1] : null;
        }

        /// <summary>The first cave a hole from <paramref name="point"/> straight down meets: its id (null if none).</summary>
        public static string CaveOnHole(string key, double[] point, out double entersAt, out string title, out double caveRadius)
        {
            entersAt = caveRadius = 0;
            title = null;
            if (!Available || caveOnHole == null)
            {
                return null;
            }

            object[] args = { key, point, null, null, null };
            string id = (string)caveOnHole.Invoke(null, args);
            if (id != null)
            {
                entersAt = (double)args[2];
                title = (string)args[3];
                caveRadius = (double)args[4];
            }

            return id;
        }

        /// <summary>The nearest cave (once the inside was sounded): the distance to its wall and how deep it lies.</summary>
        public static string NearestCave(string key, double[] point, out double distance, out double depth)
        {
            distance = depth = 0;
            if (!Available || nearestCave == null)
            {
                return null;
            }

            object[] args = { key, point, null, null, null };
            string id = (string)nearestCave.Invoke(null, args);
            if (id != null)
            {
                distance = (double)args[2];
                depth = (double)args[3];
            }

            return id;
        }

        public static bool CavesKnown(string key) => Available && cavesKnown != null && (bool)cavesKnown.Invoke(null, new object[] { key });

        /// <summary>Records a cave reached by a drill on the asteroid; true the first time.</summary>
        public static bool CaveReached(string key, string caveId) =>
            Available && caveReached != null && (bool)caveReached.Invoke(null, new object[] { key, caveId });
    }
}
