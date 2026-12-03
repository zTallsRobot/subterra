using System;
using System.Collections.Generic;
using Subterra.Core.Environment;
using Subterra.Core.Geo;
using Subterra.Core.Model;

namespace Subterra
{
    /// <summary>
    /// The hook other mods use to put rock under their craters (AsteroidalDetail's impacts: Lucas, connect both mods). Plain
    /// arrays only, so a mod can call it by reflection without referencing Subterra. Each call replaces what the same source
    /// gave the body before. Under each crater Subterra puts a lens of breccia, a complex crater's uplift and what survived
    /// of the impactor (<see cref="ImpactUnderground"/>): the caves, drills, core samples, science and well pumps see them.
    /// </summary>
    public static class SubterraImpactApi
    {
        /// <summary>Raised when the arguments of <see cref="SetImpacts"/> change meaning.</summary>
        public const int Version = 1;

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Dictionary<string, Call>> Pending = new Dictionary<string, Dictionary<string, Call>>();

        /// <summary>
        /// Sets <paramref name="source"/>'s craters on <paramref name="body"/> (main thread). Per crater: centre (deg), radius
        /// (m), depth (m) of the bowl under the ground round it, simple or complex, what struck (<c>Iron</c>, <c>StonyIron</c>,
        /// <c>Stony</c>, <c>Carbonaceous</c>, <c>Icy</c>) and its resources (<c>Ore:12.5;MetallicOre:60</c>, % of its mass;
        /// may be null). Returns the blocks made, 0 if the body waits for Subterra to load it, -1 if Subterra does not run on it.
        /// </summary>
        public static int SetImpacts(CelestialBody body, string source, string[] ids, double[] lat, double[] lon, double[] radius, double[] depth,
            bool[] complex, string[] impactor, string[] composition)
        {
            if (body == null || lat == null || lon == null || radius == null || depth == null)
            {
                return -1;
            }

            var call = new Call { Ids = ids, Lat = lat, Lon = lon, Radius = radius, Depth = depth, Complex = complex, Impactor = impactor, Composition = composition };
            lock (Gate)
            {
                if (!BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime))
                {
                    if (SubterraLoader.Loaded)
                    {
                        return -1;
                    }

                    // Before the loader has run: the craters wait for the body's runtime.
                    if (!Pending.TryGetValue(body.bodyName, out Dictionary<string, Call> bySource))
                    {
                        bySource = new Dictionary<string, Call>();
                        Pending[body.bodyName] = bySource;
                    }

                    bySource[source ?? ""] = call;
                    return 0;
                }

                return Apply(runtime, source ?? "", call);
            }
        }

        /// <summary>Called by the loader when a body's runtime is created: puts in the craters that were waiting.</summary>
        internal static void Attach(BodyRuntime runtime)
        {
            lock (Gate)
            {
                if (Pending.TryGetValue(runtime.Body.bodyName, out Dictionary<string, Call> bySource))
                {
                    foreach (KeyValuePair<string, Call> pair in bySource)
                    {
                        Apply(runtime, pair.Key, pair.Value);
                    }

                    Pending.Remove(runtime.Body.bodyName);
                }
            }
        }

        private static int Apply(BodyRuntime runtime, string source, Call call)
        {
            CelestialBody body = runtime.Body;
            var impacts = new List<ImpactSpec>();
            int n = Math.Min(Math.Min(call.Lat.Length, call.Lon.Length), Math.Min(call.Radius.Length, call.Depth.Length));
            for (int i = 0; i < n; i++)
            {
                try
                {
                    impacts.Add(new ImpactSpec
                    {
                        Id = source + "/" + (call.Ids != null && i < call.Ids.Length && call.Ids[i] != null ? call.Ids[i] : i.ToString()),
                        Lat = call.Lat[i],
                        Lon = call.Lon[i],
                        Radius = call.Radius[i],
                        FloorDepth = body.Radius - Floor(body, call.Lat[i], call.Lon[i], call.Radius[i], call.Depth[i]),
                        Complex = call.Complex != null && i < call.Complex.Length && call.Complex[i],
                        Impactor = call.Impactor != null && i < call.Impactor.Length ? call.Impactor[i] : null,
                        Biome = KspSampler.Biome(body, call.Lat[i], call.Lon[i]),
                        Composition = call.Composition != null && i < call.Composition.Length ? ImpactUnderground.ParseComposition(call.Composition[i]) : null,
                    });
                }
                catch (Exception e)
                {
                    Log.Warn($"Impact {i} from {source} on {body.bodyName} skipped: {e.Message}");
                }
            }

            List<InclusionSpec> blocks = ImpactUnderground.Make(impacts, runtime.Strata);
            runtime.Strata.SetExternal(source, blocks);
            Log.Info($"{source}: {impacts.Count} crater(s) on {body.bodyName}, {blocks.Count} block(s) of rock under them");
            return blocks.Count;
        }

        // The floor's radius from the body's centre: the ground round the crater (a ring outside its rim, where the crater
        // has not moved it, whether or not its terrain is cut yet) less the bowl's depth.
        private static double Floor(CelestialBody body, double lat, double lon, double radius, double depth)
        {
            double reach = 1.6 * radius / body.Radius * 180 / Math.PI;
            double cos = Math.Max(0.05, Math.Cos(lat * Math.PI / 180));
            double sum = 0;
            sum += KspSampler.SurfaceRadius(body, Math.Min(89.9, lat + reach), lon);
            sum += KspSampler.SurfaceRadius(body, Math.Max(-89.9, lat - reach), lon);
            sum += KspSampler.SurfaceRadius(body, lat, lon + reach / cos);
            sum += KspSampler.SurfaceRadius(body, lat, lon - reach / cos);
            return sum / 4 - Math.Max(0, depth);
        }

        private sealed class Call
        {
            public string[] Ids;
            public double[] Lat;
            public double[] Lon;
            public double[] Radius;
            public double[] Depth;
            public bool[] Complex;
            public string[] Impactor;
            public string[] Composition;
        }
    }
}
