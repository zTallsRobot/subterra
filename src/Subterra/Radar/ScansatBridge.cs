using System;
using System.Collections.Generic;
using System.Reflection;
using Subterra.Core.Radar;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// Subterra and SCANsat, both ways.
    ///
    /// Subterra's radar as a SCANsat instrument (Lucas: "y porque mejor no integras el radar con lo de scansat"). With
    /// SCANsat installed, the ground the orbital radar sounder (Eco) and the gravimeter (Plomada) scanned counts as
    /// SCANsat coverage: the sounder's surface echo is low-resolution altimetry, and what both read under the ground is
    /// low-resolution resource coverage. SCANsat's big and zoom maps, its 3D planet overlay and Subterra's two layers
    /// (SubterraCavity, the radar's detections, <see cref="CavityAbundance"/>; SubterraRockAge, the geologic map,
    /// <see cref="RockAgeAbundance"/>) then fill in wherever they flew, without SCANsat's own scanners.
    /// <c>scansatCoverage = false</c> in Settings.cfg turns this off. [Claude, revisar: the resource coverage also shows
    /// SCANsat's other resources there, as its own low-resolution scanner would.]
    ///
    /// SCANsat's scanners as Subterra instruments (Lucas: "similar a su hermano AD, haz todos los instrumentos de scansat
    /// compatibles con el mod"), each by what it really sees:
    /// - its cameras and synthetic-aperture radar photograph the ground: what they covered is folded into Subterra's
    ///   <see cref="InstrumentKind.Imager"/> grid, which the lazy detector reads like the radar's. A sharp picture
    ///   (high-resolution visual, or SAR) finds every cave opening (skylight) there, with its waypoint; a coarse one
    ///   (low-resolution visual) only the widest, as hints (<see cref="DetectionModel"/>, EvaluateImager);
    /// - its multispectral and resource scanners read the rock: their ground is surveyed ground on Subterra's geologic
    ///   map (<see cref="MapOverlay"/>), and they draw the SubterraRockAge layer on SCANsat's own maps;
    /// - its resource scanners read out both Subterra layers in their part menus (Compatibility/SCANsat.cfg);
    /// - its anomaly scanners find the named cave sites, which are SCANsat anomalies (<see cref="SubterraAnomaly"/>).
    /// SCANsat's low-resolution radar altimeter is left out: it measures heights kilometres wide, and Subterra's own
    /// sounder already counts as one. <c>scansatPictures = false</c> turns this way off. [Claude, revisar]
    ///
    /// No reference to SCANsat: reflection, found once. Every few seconds, both ways, only what changed. Coverage only ever
    /// goes up in either direction, so nothing is taken away from either mod.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public sealed class ScansatBridge : MonoBehaviour
    {
        /// <summary>SCANsat's scan types (SCANsat.SCAN_Data.SCANtype).</summary>
        public const short AltimetryLoRes = 1, AltimetryHiRes = 2, VisualLoRes = 4, Biome = 8, Anomaly = 16, AnomalyDetail = 32,
            VisualHiRes = 64, ResourceLoRes = 128, ResourceHiRes = 256;

        /// <summary>SCANsat's sharp pictures: high-resolution visual, synthetic-aperture radar.</summary>
        public const short SharpPictures = VisualHiRes | AltimetryHiRes;

        /// <summary>SCANsat's coarse pictures: low-resolution visual.</summary>
        public const short CoarsePictures = VisualLoRes;

        /// <summary>SCANsat's scans that read the rock (the geologic map): multispectral and resources.</summary>
        public const short RockReading = Biome | ResourceLoRes | ResourceHiRes;

        /// <summary>Seconds (real time) between two syncs.</summary>
        private const float Interval = 3f;

        private static bool resolved, available;
        private static MethodInfo getData, updateCoverage, addToBodyData;
        private static PropertyInfo coverageProperty, controllerProperty;
        private static ConstructorInfo newData;

        // SCANsat's coverage as last read, per body (this scene): what the pictures were folded from, and what the geologic
        // map reads. Replaced, never changed, so a reader may keep the array it got.
        private static readonly Dictionary<string, short[,]> Snapshots = new Dictionary<string, short[,]>();
        private static int snapshotsVersion;

        private readonly Dictionary<string, int> synced = new Dictionary<string, int>();
        private RadarScenario pulledFor;
        private float next;

        /// <summary>Goes up whenever a body's copy of SCANsat's coverage changes (the geologic map repaints).</summary>
        public static int SnapshotsVersion => snapshotsVersion;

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

        /// <summary>
        /// SCANsat's coverage of <paramref name="body"/> as last read ([longitude, latitude], 360 x 180 degrees, a bit per
        /// scan type; do not change it), or null without SCANsat, without data for the body, or with <c>scansatPictures</c> off.
        /// </summary>
        public static short[,] Coverage(string body)
        {
            lock (Snapshots)
            {
                return body != null && Snapshots.TryGetValue(body, out short[,] c) ? c : null;
            }
        }

        /// <summary>Whether SCANsat's coverage <paramref name="coverage"/> has any of <paramref name="types"/> at a point.</summary>
        public static bool Has(short[,] coverage, short types, double lat, double lon)
        {
            if (coverage == null)
            {
                return false;
            }

            int x = (int)Math.Floor(((lon + 180) % 360 + 360) % 360);
            int y = (int)Math.Floor(lat + 90);
            x = Math.Min(ScanFold.Width - 1, Math.Max(0, x));
            y = Math.Min(ScanFold.Height - 1, Math.Max(0, y));
            return (coverage[x, y] & types) != 0;
        }

        private void OnDestroy()
        {
            lock (Snapshots)
            {
                Snapshots.Clear();
                snapshotsVersion++;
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
            Settings settings = Settings.Current;
            if (radar == null || !settings.ScansatCoverage && !settings.ScansatPictures || FlightGlobals.Bodies == null || !Resolve())
            {
                return;
            }

            try
            {
                if (settings.ScansatCoverage)
                {
                    Sync(radar);
                }

                if (settings.ScansatPictures)
                {
                    Pull(radar);
                }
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

        // SCANsat's coverage into Subterra: the pictures' grid of every body Subterra runs on, and the copies the geologic map reads.
        private void Pull(RadarScenario radar)
        {
            if (!ReferenceEquals(radar, pulledFor))
            {
                // Another scenario (a scene change or a reload): its pictures' grids are new, so fold everything again.
                pulledFor = radar;
                lock (Snapshots)
                {
                    Snapshots.Clear();
                    snapshotsVersion++;
                }
            }

            foreach (CelestialBody body in FlightGlobals.Bodies)
            {
                if (!BodyRegistry.Instance.TryGet(body, out BodyRuntime _))
                {
                    continue;
                }

                object data = getData.Invoke(null, new object[] { body });
                if (data == null)
                {
                    continue;
                }

                var coverage = (short[,])coverageProperty.GetValue(data, null);
                short[,] before = Coverage(body.bodyName);
                if (coverage == null || before != null && Same(coverage, before))
                {
                    continue;
                }

                CoverageGrid pictures = radar.Coverage(body.bodyName, InstrumentKind.Imager);
                int sharp = ScanFold.Unfold(coverage, before, SharpPictures, pictures, CoverageGrid.Encode(Instrument.ImagerSharpAltitude));
                int coarse = ScanFold.Unfold(coverage, before, CoarsePictures, pictures, CoverageGrid.Encode(Instrument.ImagerCoarseAltitude));
                lock (Snapshots)
                {
                    Snapshots[body.bodyName] = (short[,])coverage.Clone();
                    snapshotsVersion++;
                }

                if (sharp + coarse > 0)
                {
                    Log.Info($"SCANsat bridge: {body.bodyName}: SCANsat's pictures of {sharp} degree cell(s) sharp, {coarse} coarse, for Subterra");
                }
            }
        }

        private static bool Same(short[,] a, short[,] b)
        {
            if (a.GetLength(0) != b.GetLength(0) || a.GetLength(1) != b.GetLength(1))
            {
                return false;
            }

            for (int x = 0; x < a.GetLength(0); x++)
            {
                for (int y = 0; y < a.GetLength(1); y++)
                {
                    if (a[x, y] != b[x, y])
                    {
                        return false;
                    }
                }
            }

            return true;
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
                Log.Info("SCANsat found: Subterra's radar counts as SCANsat coverage, and SCANsat's pictures and rock scans count for Subterra");
            }
            else
            {
                Log.Warn("SCANsat found but not the members the bridge needs (another version?): Subterra and SCANsat stay apart");
            }

            return available;
        }
    }
}
