using System;
using System.Collections.Generic;
using System.Reflection;
using Subterra.Core.Radar;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// Subterra's radar as a SCANsat instrument (Lucas: "y porque mejor no integras el radar con lo de scansat"). With
    /// SCANsat installed, the ground the orbital radar sounder (Eco) and the gravimeter (Plomada) scanned counts as
    /// SCANsat coverage: the sounder's surface echo is low-resolution altimetry, and what both read under the ground is
    /// low-resolution resource coverage. SCANsat's big and zoom maps, its 3D planet overlay and the SubterraCavity
    /// layer (the radar's detections, <see cref="CavityAbundance"/>) then fill in wherever they flew, without SCANsat's
    /// own scanners; Subterra's own map overlay stays as it was. <c>scansatCoverage = false</c> in Settings.cfg turns
    /// this off. [Claude, revisar: the resource coverage also shows SCANsat's other resources there, as its own
    /// low-resolution scanner would.]
    ///
    /// No reference to SCANsat: reflection, found once. Every few seconds the grids whose version changed are folded
    /// into SCANsat's 1-degree grid (a degree is covered once any of its 16 quarter-degree cells is), and SCANsat
    /// recounts its percentages. Coverage only ever goes up, so nothing is ever taken away from SCANsat.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public sealed class ScansatBridge : MonoBehaviour
    {
        /// <summary>SCANsat's scan types (SCANsat.SCAN_Data.SCANtype).</summary>
        public const short AltimetryLoRes = 1, ResourceLoRes = 128;

        /// <summary>Seconds (real time) between two syncs.</summary>
        private const float Interval = 3f;

        private static bool resolved, available;
        private static MethodInfo getData, updateCoverage, addToBodyData;
        private static PropertyInfo coverageProperty, controllerProperty;
        private static ConstructorInfo newData;

        private readonly Dictionary<string, int> synced = new Dictionary<string, int>();
        private float next;

        /// <summary>The SCANsat types an instrument's coverage counts as (0: none).</summary>
        public static short TypesFor(InstrumentKind kind)
        {
            switch (kind)
            {
                case InstrumentKind.OrbitalRadar: return AltimetryLoRes | ResourceLoRes;
                case InstrumentKind.Gravimeter: return ResourceLoRes;
                default: return 0;
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < next)
            {
                return;
            }

            next = Time.unscaledTime + Interval;
            RadarScenario radar = RadarScenario.Instance;
            if (radar == null || !Settings.Current.ScansatCoverage || FlightGlobals.Bodies == null || !Resolve())
            {
                return;
            }

            try
            {
                Sync(radar);
            }
            catch (Exception e)
            {
                available = false;
                Log.Error($"SCANsat bridge off after an error: {e}");
            }
        }

        private void Sync(RadarScenario radar)
        {
            object controller = controllerProperty.GetValue(null, null);
            if (controller == null)
            {
                return;
            }

            foreach (CelestialBody body in FlightGlobals.Bodies)
            {
                foreach (InstrumentKind kind in new[] { InstrumentKind.OrbitalRadar, InstrumentKind.Gravimeter })
                {
                    if (!radar.TryCoverage(body.bodyName, kind, out CoverageGrid grid))
                    {
                        continue;
                    }

                    string key = body.bodyName + "/" + kind;
                    if (synced.TryGetValue(key, out int version) && version == grid.Version)
                    {
                        continue;
                    }

                    object data = getData.Invoke(null, new object[] { body });
                    if (data == null)
                    {
                        // SCANsat makes a body's data when it first scans it: made here the same way.
                        data = newData.Invoke(new object[] { body });
                        addToBodyData.Invoke(controller, new[] { body, data });
                    }

                    int gained = ScanFold.Fold(grid, (short[,])coverageProperty.GetValue(data, null), TypesFor(kind));
                    synced[key] = grid.Version;
                    if (gained > 0)
                    {
                        updateCoverage.Invoke(data, null);
                        Log.Info($"SCANsat bridge: {body.bodyName}, {kind}: {gained} degree cell(s) of SCANsat coverage");
                    }
                }
            }
        }

        // SCANsat's types and members, once; false (and nothing done ever again) if it is not installed or has changed.
        private static bool Resolve()
        {
            if (resolved)
            {
                return available;
            }

            resolved = true;
            Assembly scansat = null;
            foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
            {
                if (loaded.name == "SCANsat")
                {
                    scansat = loaded.assembly;
                }
            }

            if (scansat == null)
            {
                return false;
            }

            const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic;
            Type util = scansat.GetType("SCANsat.SCANUtil");
            Type data = scansat.GetType("SCANsat.SCAN_Data.SCANdata");
            Type controller = scansat.GetType("SCANsat.SCANcontroller");
            getData = util?.GetMethod("getData", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(CelestialBody) }, null);
            coverageProperty = data?.GetProperty("Coverage", BindingFlags.Public | BindingFlags.Instance);
            updateCoverage = data?.GetMethod("updateCoverage", Any | BindingFlags.Instance, null, Type.EmptyTypes, null);
            newData = data?.GetConstructor(Any | BindingFlags.Instance, null, new[] { typeof(CelestialBody) }, null);
            controllerProperty = controller?.GetProperty("controller", BindingFlags.Public | BindingFlags.Static);
            addToBodyData = controller?.GetMethod("addToBodyData", BindingFlags.Public | BindingFlags.Instance);
            available = getData != null && coverageProperty != null && coverageProperty.PropertyType == typeof(short[,])
                && updateCoverage != null && newData != null && controllerProperty != null && addToBodyData != null;
            if (available)
            {
                Log.Info("SCANsat found: the radar's coverage counts as SCANsat coverage");
            }
            else
            {
                Log.Warn("SCANsat found but not the members the bridge needs (another version?): the radar's coverage stays Subterra's own");
            }

            return available;
        }
    }
}
