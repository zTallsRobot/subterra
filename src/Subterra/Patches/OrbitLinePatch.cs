using System.Collections.Generic;
using HarmonyLib;

namespace Subterra
{
    /// <summary>
    /// Patch <c>orbit-lines</c>. The "orbit" of a craft under the ground (in a cave, a shaft, an ocean under the ice, buried)
    /// is not drawn, in the flight map and in the tracking station (Lucas: the rainbow rings under the layer map's cut, "la
    /// cosa sigue"). A craft there that is neither landed nor splashed is in KSP's eyes on a trajectory through the body's
    /// inside: a tiny ellipse near the centre, redrawn every frame in its colours. The planet's own mesh used to hide it;
    /// the layer map's cut showed it. KSP draws each orbit line every frame (OrbitRendererBase.DrawFrame), and the old fix
    /// turned the draw mode off once a second in flight only, which the map and the tracking station undid. Now the line
    /// is turned off as it is drawn.
    /// </summary>
    public static class OrbitLinePatch
    {
        public const string Id = "orbit-lines";

        /// <summary>Seconds a craft's below-ground answer is kept before asking again.</summary>
        private const float Recheck = 1f;

        private static readonly Dictionary<System.Guid, (bool under, float until)> Cache = new Dictionary<System.Guid, (bool, float)>();

        public static void Register()
        {
            PatchManager.Register(Id, harmony =>
            {
                harmony.Patch(AccessTools.Method(typeof(OrbitRenderer), "DrawOrbit")
                        ?? throw new System.MissingMethodException("OrbitRenderer", "DrawOrbit"),
                    prefix: new HarmonyMethod(typeof(OrbitLinePatch), nameof(DrawOrbitPrefix)));
            });
        }

        private static void DrawOrbitPrefix(OrbitRenderer __instance, ref OrbitRendererBase.DrawMode mode)
        {
            try
            {
                if (mode != OrbitRendererBase.DrawMode.OFF && __instance.vessel != null && Hidden(__instance.vessel))
                {
                    mode = OrbitRendererBase.DrawMode.OFF;
                }
            }
            catch (System.Exception e)
            {
                PatchManager.Fault(Id, e);
            }
        }

        /// <summary>Whether <paramref name="v"/>'s orbit line is not drawn: it is under the ground of a body Subterra runs on.</summary>
        public static bool Hidden(Vessel v)
        {
            float now = UnityEngine.Time.unscaledTime;
            if (Cache.TryGetValue(v.id, out var known) && now < known.until)
            {
                return known.under;
            }

            bool under = BelowGround(v);
            if (Cache.Count > 512)
            {
                Cache.Clear();
            }

            Cache[v.id] = (under, now + Recheck);
            return under;
        }

        // Loaded: in a cave, an ocean or buried. Not loaded: its altitude under the terrain where it is. Packed landed and
        // splashed craft have no orbit drawn anyway (their orbit driver idles); a craft well above the highest ground is not under it.
        private static bool BelowGround(Vessel v)
        {
            CelestialBody body = v.mainBody;
            if (body == null || (v.packed && v.LandedOrSplashed) || !BodyRegistry.Instance.TryGet(body, out _))
            {
                return false;
            }

            if (v.altitude > 0 && v.orbit != null && v.orbit.PeA > 0)
            {
                return false;
            }

            if (v.loaded)
            {
                return UndergroundMap.IsUnderground(v);
            }

            return body.pqsController != null
                && KspSampler.SurfaceRadius(body, v.latitude, v.longitude) - (body.Radius + v.altitude) > 3;
        }
    }
}
