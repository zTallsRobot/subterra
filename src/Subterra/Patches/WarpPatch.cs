using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace Subterra
{
    /// <summary>
    /// Patch <c>warp</c>. A craft floating still in Subterra's water (a cave's lake, an ocean under the ice) may time warp as
    /// fast as a craft splashed down in KSP's own sea (Lucas: "no me deja hacer tanto timewarp en los lagos"): the water's
    /// gentle bobbing counted as moving over the terrain or being under acceleration, and the depth as being under the
    /// warp altitude limit. Splashed and nearly still, it goes on rails where it floats. The bobbing no longer sends warp to physics
    /// mode either (TimeWarp.Update), and the water module leaves a craft on rails splashed.
    /// </summary>
    public static class WarpPatch
    {
        public const string Id = "warp";

        /// <summary>Fastest (m/s) a floating craft may drift and still warp on rails.</summary>
        public const double MaxDrift = 1.5;

        private static System.Guid floatingId;

        public static void Register()
        {
            PatchManager.Register(Id, harmony =>
            {
                harmony.Patch(AccessTools.Method(typeof(TimeWarp), "getMaxOnRailsRateIdx")
                        ?? throw new System.MissingMethodException("TimeWarp", "getMaxOnRailsRateIdx"),
                    postfix: new HarmonyMethod(typeof(WarpPatch), nameof(MaxRatePostfix)));
                harmony.Patch(AccessTools.Method(typeof(TimeWarp), "Update")
                        ?? throw new System.MissingMethodException("TimeWarp", "Update"),
                    transpiler: new HarmonyMethod(typeof(WarpPatch), nameof(ModeTranspiler)));
            });
        }

        // TimeWarp.Update puts warp in physics mode (at most 4x) when a splashed craft's surface speed is over 0.32 m/s,
        // before it reads the warp keys: a craft bobbing in a lake (in brine, under an ice ceiling, more so) never got rails
        // warp (Lucas: "tampoco deja hacer timewarp en lagos subglaciales o salmuera"). That check reads the speed through
        // FlightGlobals.ship_srfVelocity; for a floating craft it now reads still.
        private static IEnumerable<CodeInstruction> ModeTranspiler(IEnumerable<CodeInstruction> code)
        {
            MethodInfo kspSpeed = AccessTools.PropertyGetter(typeof(FlightGlobals), nameof(FlightGlobals.ship_srfVelocity));
            MethodInfo ours = AccessTools.Method(typeof(WarpPatch), nameof(ShipSurfaceVelocity));
            var list = new List<CodeInstruction>(code);
            int replaced = 0;
            foreach (CodeInstruction instruction in list)
            {
                if (instruction.Calls(kspSpeed))
                {
                    instruction.operand = ours;
                    replaced++;
                }
            }

            if (replaced == 0)
            {
                throw new System.MissingMethodException("TimeWarp.Update", "FlightGlobals.ship_srfVelocity");
            }

            return list;
        }

        /// <summary>The active craft's surface velocity as TimeWarp's mode switch sees it: none while it floats in Subterra's water.</summary>
        public static Vector3d ShipSurfaceVelocity()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            try
            {
                if (Floating(v))
                {
                    return Vector3d.zero;
                }
            }
            catch (System.Exception e)
            {
                PatchManager.Fault(Id, e);
            }

            return v != null ? v.srf_velocity : Vector3d.zero;
        }

        private static void MaxRatePostfix(int tgtRateIdx, ref int __result, ref ClearToSaveStatus reason)
        {
            try
            {
                if (__result >= tgtRateIdx || !Floating(FlightGlobals.ActiveVessel))
                {
                    return;
                }

                __result = tgtRateIdx;
                reason = ClearToSaveStatus.CLEAR;
            }
            catch (System.Exception e)
            {
                PatchManager.Fault(Id, e);
            }
        }

        /// <summary>True for a craft in Subterra's water, splashed and nearly still, with no engine pushing it.</summary>
        public static bool Floating(Vessel v)
        {
            if (v == null || !v.loaded)
            {
                return false;
            }

            // Already on rails from floating (the water module leaves packed craft alone): still floating, while splashed.
            if (v.packed)
            {
                return v.id == floatingId && v.Splashed;
            }

            if (v.srfSpeed > MaxDrift || v.ctrlState.mainThrottle > 0.01f)
            {
                floatingId = System.Guid.Empty;
                return false;
            }

            SubterraWaterModule water = SubterraWaterModule.Of(v);
            if (water == null || !water.AnyWet)
            {
                floatingId = System.Guid.Empty;
                return false;
            }

            // On rails it must stay where it floats (a splashed craft's orbit is not flown).
            if (!v.Splashed)
            {
                v.Splashed = true;
            }

            floatingId = v.id;
            return true;
        }
    }
}
