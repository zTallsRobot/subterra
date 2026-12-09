using System;
using System.Collections.Generic;
using System.Linq;
using KSP.Localization;
using Subterra.Core.Excavation;
using Subterra.Core.Model;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// The core drill on an AsteroidalDetail asteroid (Lucas: drill to the core of the asteroids). Resting on one (close to
    /// its surface and still), the drill bores straight down towards its centre through the layers AD works out for it
    /// (<see cref="AsteroidInterior"/>), slower in harder rock, and takes a core sample of each. In the biggest (classes I,
    /// J, K) it can break into a cave: the first time, a message and a reward. Once the asteroid's inside has been sounded
    /// (AD's seismic reading), the drill shows how far the nearest cave is. Reaching the centre is rewarded once per
    /// asteroid. The hole lives in the asteroid's own frame ("AD:" + its key, the angles of the spot), so it turns with it.
    /// Charges and blasts are not for asteroids yet. [Claude, revisar]
    /// </summary>
    public sealed partial class ModuleSubterraCoreDrill
    {
        private const string AsteroidPrefix = "AD:";

        /// <summary>How close (m) to an asteroid's surface the bit must be, and how still (m/s) the craft.</summary>
        private const double AsteroidReach = 3, AsteroidStill = 0.5;

        /// <summary>The name of the asteroid this hole is in (shown in messages).</summary>
        [KSPField(isPersistant = true)] public string holeName = "";

        [KSPField(guiActive = false, guiName = "#Subterra_Drill_NearestCave")]
        public string uiCave = "";

        private float nextCaveHint;

        /// <summary>Whether this drill's hole is in an asteroid.</summary>
        internal bool OnAsteroid => holeBody != null && holeBody.StartsWith(AsteroidPrefix, StringComparison.Ordinal);

        private string AsteroidKey => OnAsteroid ? holeBody.Substring(AsteroidPrefix.Length) : null;

        /// <summary>Bores into the asteroid the bit touches; false (nothing done) when it touches none.</summary>
        private bool DrillAsteroid(double dt)
        {
            if (!AsteroidInterior.Available)
            {
                return false;
            }

            Vector3d world = BitPosition;
            if (!AsteroidInterior.Touching(world, AsteroidReach, out string key, out string name, out double[] point, out double height))
            {
                Fields[nameof(uiCave)].guiActive = false;
                return false;
            }

            if (AsteroidInterior.LayersOf(key).Count == 0)
            {
                return false;
            }

            double length = Math.Sqrt(point[0] * point[0] + point[1] * point[1] + point[2] * point[2]);
            double lat = Math.Asin(Math.Max(-1, Math.Min(1, point[2] / Math.Max(1e-9, length)))) * (180 / Math.PI);
            double lon = Math.Atan2(point[1], point[0]) * (180 / Math.PI);
            // The ground under the bit is this far from the centre: the hole can go that deep.
            double surface = Math.Max(0.5, length - Math.Max(0, height));
            string hole = AsteroidPrefix + key;
            if (!(depth >= 0 && holeBody == hole && AngleDegrees(lat, lon, holeLat, holeLon) * (Math.PI / 180) * surface <= HoleTolerance))
            {
                holeBody = hole;
                holeName = name ?? key;
                holeLat = lat;
                holeLon = lon;
                holeOffset = 0;
                holeTop = 0;
                reachedCaves = "";
                gasChecked = "";
                gasResource = "";
                gasLeft = 0;
                depth = 0;
            }

            assisting = false;
            // The hole's own layers (AD 0.1.66): a contact binary's lobes, and veins it crosses.
            List<LayerSpec> layers = AsteroidInterior.HoleOf(key, $"{holeBody}@{holeLat:F5},{holeLon:F5}", point);
            Func<double, LayerSpec> layerAt = d => AsteroidInterior.LayerAt(layers, d);
            double limit = maxDepth > 0 ? Math.Min(maxDepth, surface) : surface;
            ShowNearestCave(key, point);
            if (!drilling || retracted || !AsteroidInterior.Resting(world, vessel.obt_velocity, AsteroidReach, AsteroidStill))
            {
                Show(Borehole.Advance(depth, 0, baseRate, 0, limit, null, null, null, layerAt), drilling ? "#Subterra_Drill_NotResting" : "#Subterra_Drill_Idle");
                return true;
            }

            double need = powerUse * dt;
            double got = need > 0 ? part.RequestResource("ElectricCharge", need) : 0;
            if (got < need * 0.99)
            {
                Show(Borehole.Advance(depth, 0, baseRate, 0, limit, null, null, null, layerAt), "#Subterra_Drill_NoPower");
                return true;
            }

            double before = depth;
            Borehole.Progress p = Borehole.Advance(depth, dt * Settings.Current.DigSpeed, baseRate, 0, limit, null, null, null, layerAt);
            depth = p.Depth;
            CheckAsteroidCave(key, point, before, depth);
            CutVeins(layers, before, depth);
            if (depth >= surface - 0.5)
            {
                AsteroidCentre(key);
            }

            if (p.Blocked)
            {
                drilling = false;
                UpdateEvents();
                string why = depth >= surface - 0.5 ? "#Subterra_Drill_AsteroidCentreShort" : depth >= limit - 0.01 ? "#Subterra_Drill_MaxDepth" : "#Subterra_Drill_TooHard";
                ScreenMessages.PostScreenMessage(Localizer.Format(why), 8f);
                Show(p, why);
                return true;
            }

            working = true;
            Show(p, "#Subterra_Drill_Drilling");
            return true;
        }

        // The cave the hole runs into, the first time the bit passes its wall.
        private void CheckAsteroidCave(string key, double[] point, double from, double to)
        {
            string id = AsteroidInterior.CaveOnHole(key, point, out double entersAt, out string title, out double caveRadius);
            if (id == null || entersAt <= from || entersAt > to || reachedCaves.Contains("|" + id + "|"))
            {
                return;
            }

            reachedCaves += "|" + id + "|";
            string text = Localizer.Format("#Subterra_Drill_AsteroidCave", holeName, title, (2 * caveRadius).ToString("F0"), entersAt.ToString("F0"));
            if (AsteroidInterior.CaveReached(key, id))
            {
                double value = Math.Max(1, vessel.mainBody.scienceValues.InSpaceLowDataValue);
                string reward = CareerRewards.Grant(8 * value, 25000 * value, 6);
                if (reward.Length > 0)
                {
                    text += "\n" + Localizer.Format("#Subterra_Reward_Found", reward);
                }
            }

            Log.Info($"Core drill broke into cave {id} of asteroid {key} at {entersAt:F0} m");
            ScreenMessages.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>The radius (m) of the core the drill cuts: what it brings up from a vein. [Claude, revisar]</summary>
        private const double CoreRadius = 0.1;

        private static readonly HashSet<string> MissingResources = new HashSet<string>();

        // Veins the bit cut through between two depths: a message when it enters one, and the vein's resource from the
        // rock it cut (core volume x the vein's density x its share of that resource) into the craft's tanks.
        private void CutVeins(List<LayerSpec> layers, double from, double to)
        {
            if (!(to > from))
            {
                return;
            }

            foreach (LayerSpec layer in layers)
            {
                if (layer.Yields.Count == 0 || layer.Bottom <= from || layer.Top >= to)
                {
                    continue;
                }

                if (layer.Top > from - 1e-6 && layer.Top <= to && layer.Top > 0.01)
                {
                    string first = layer.Yields.Keys.First();
                    PartResourceDefinition known = PartResourceLibrary.Instance.GetDefinition(first);
                    ScreenMessages.PostScreenMessage(Localizer.Format("#Subterra_Drill_AsteroidVein", holeName, layer.DisplayName, known != null ? known.displayName : first, layer.Top.ToString("F1")), 6f, ScreenMessageStyle.UPPER_CENTER);
                    Log.Info($"Core drill entered {layer.Name} in asteroid {holeName} at {layer.Top:F1} m");
                }

                double cut = Math.Min(to, layer.Bottom) - Math.Max(from, layer.Top);
                double kg = cut * Math.PI * CoreRadius * CoreRadius * layer.Density * 1000;
                foreach (KeyValuePair<string, double> y in layer.Yields)
                {
                    PartResourceDefinition def = PartResourceLibrary.Instance.GetDefinition(y.Key);
                    if (def == null || def.density <= 0)
                    {
                        if (MissingResources.Add(y.Key))
                        {
                            Log.Info($"Core drill: vein resource {y.Key} is not installed; nothing collected");
                        }

                        continue;
                    }

                    part.RequestResource(def.id, -kg * y.Value / (def.density * 1000.0));
                }
            }
        }

        // The centre of an asteroid, reached by digging: once per asteroid.
        private void AsteroidCentre(string key)
        {
            if (SubterraScenario.Instance == null || !SubterraScenario.Instance.ReachCentre(AsteroidPrefix + key, vessel.GetDisplayName(), Planetarium.GetUniversalTime()))
            {
                return;
            }

            double value = Math.Max(1, vessel.mainBody.scienceValues.InSpaceLowDataValue);
            string text = Localizer.Format("#Subterra_Drill_AsteroidCentre", holeName);
            string reward = CareerRewards.Grant(15 * value, 40000 * value, 10);
            if (reward.Length > 0)
            {
                text += "\n" + Localizer.Format("#Subterra_Reward_Found", reward);
            }

            Log.Info($"Core drill reached the centre of asteroid {key}");
            ScreenMessages.PostScreenMessage(text, 10f, ScreenMessageStyle.UPPER_CENTER);
        }

        // Once a second: how far the nearest cave is, if the asteroid's inside has been sounded.
        private void ShowNearestCave(string key, double[] point)
        {
            Fields[nameof(uiCave)].guiActive = BoreholeOn;
            if (Time.realtimeSinceStartup < nextCaveHint)
            {
                return;
            }

            nextCaveHint = Time.realtimeSinceStartup + 1f;
            if (!AsteroidInterior.CavesKnown(key))
            {
                uiCave = Localizer.Format("#Subterra_Drill_CaveUnknown");
                return;
            }

            string id = AsteroidInterior.NearestCave(key, point, out double distance, out double caveDepth);
            uiCave = id == null
                ? Localizer.Format("#Subterra_Drill_CaveNone")
                : Localizer.Format("#Subterra_Drill_CaveHint", distance.ToString("N0"), caveDepth.ToString("N0"));
        }

        /// <summary>A core sample of the asteroid layer at the bottom of the hole.</summary>
        private void TakeAsteroidSample()
        {
            string key = AsteroidKey;
            ScienceExperiment experiment = ResearchAndDevelopment.GetExperiment(ExperimentId);
            if (key == null || Layer == null || depth < 0 || experiment == null)
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#Subterra_Drill_NoLayer"), 4f);
                return;
            }

            AsteroidInterior.Kind(key, out string type);
            CelestialBody body = vessel.mainBody;
            string biome = "Asteroid" + type + Layer.Name;
            string shown = Localizer.Format("#Subterra_Drill_AsteroidSubject", type, Layer.DisplayName);
            ScienceSubject subject = ResearchAndDevelopment.GetExperimentSubject(experiment, ExperimentSituations.SrfLanded, body, biome, shown);
            double radius = Math.Max(1, AsteroidInterior.Radius(key));
            // Deeper layers are worth more, up to three times at the centre. [Claude, revisar]
            subject.subjectValue = Math.Max(1f, body.scienceValues.InSpaceLowDataValue) * 2f * (float)(1 + 2 * Math.Min(1, depth / radius));
            data.Add(new ScienceData(experiment.baseValue * experiment.dataScale, transmitValue, 0f, subject.id, subject.title, false, part.flightID));
            ReviewData();
        }

        private static double AngleDegrees(double lat0, double lon0, double lat1, double lon1)
        {
            double a = lat0 * Math.PI / 180, b = lat1 * Math.PI / 180, d = (lon1 - lon0) * Math.PI / 180;
            double c = Math.Sin(a) * Math.Sin(b) + Math.Cos(a) * Math.Cos(b) * Math.Cos(d);
            return Math.Acos(Math.Max(-1, Math.Min(1, c))) * 180 / Math.PI;
        }
    }
}
