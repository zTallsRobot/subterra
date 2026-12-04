using System;
using System.Collections.Generic;
using System.Text;
using KSP.Localization;
using Subterra.Core.Gameplay;
using Subterra.Core.Model;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// Subterra's achievements in the game (Lucas, part 7). Every two seconds in flight the save's counts and the active
    /// craft's state are checked against <see cref="Achievements"/>; one met for the first time is kept in the save (with
    /// the craft and the date) and told on screen. The guide's "Achievements" topic lists them all, done or not.
    /// [Claude, revisar]
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class SubterraAchievements : MonoBehaviour
    {
        private float next, nextLayers;
        private int lastCaves = -1, worlds, named, layers;

        private void Update()
        {
            if (Time.realtimeSinceStartup < next || !FlightGlobals.ready || SubterraScenario.Instance == null)
            {
                return;
            }

            next = Time.realtimeSinceStartup + 2f;
            try
            {
                Check(SubterraScenario.Instance);
            }
            catch (Exception e)
            {
                Log.Warn($"Achievements: {e.Message}");
            }
        }

        private void Check(SubterraScenario scenario)
        {
            var p = new Achievements.Progress { CavesEntered = scenario.DiscoveredOn(null), RadarFinds = scenario.RadarFindsTotal };

            // The counts that need a walk over the discoveries, only when one was added.
            if (p.CavesEntered != lastCaves)
            {
                lastCaves = p.CavesEntered;
                CountDiscoveries(scenario, out worlds, out named);
            }

            p.WorldsWithCaves = worlds;
            p.NamedCavesEntered = named;
            foreach (string centre in scenario.Centres)
            {
                if (centre.StartsWith("AD:", StringComparison.Ordinal))
                {
                    p.AsteroidCentres++;
                }
                else
                {
                    p.WorldCentres++;
                }
            }

            if (Time.realtimeSinceStartup >= nextLayers)
            {
                nextLayers = Time.realtimeSinceStartup + 10f;
                layers = LayersSampled();
            }

            p.LayersSampled = layers;

            Vessel v = FlightGlobals.ActiveVessel;
            if (v != null && v.mainBody != null)
            {
                UndergroundState state = UndergroundTracker.For(v);
                p.Depth = Math.Max(state.Inside ? state.Depth : 0, Underground.BuriedDepth(v));
                p.InOcean = Underground.OceanAt(v.mainBody, v.CoMD) != null;
                p.InLake = state.Inside && state.Zone.Kind == ZoneKind.SubglacialLake;
                p.InCrystalRoom = state.Inside && state.Zone.Kind == ZoneKind.Geode;
                p.InOwnTunnel = state.Inside && state.Zone.Kind == ZoneKind.Excavation;
                p.OnFootInCave = state.Inside && v.isEVA && state.Zone.Kind != ZoneKind.Excavation;
            }

            foreach (string id in Achievements.Met(p))
            {
                if (scenario.Earn(id, v != null ? v.GetDisplayName() : "", Planetarium.GetUniversalTime()))
                {
                    string title = Localizer.Format("#Subterra_Ach_" + id + "_title");
                    Log.Info($"Achievement earned: {id}");
                    string text = Localizer.Format("#Subterra_Ach_Earned", title, Localizer.Format("#Subterra_Ach_" + id + "_desc")).Replace("\\n", "\n");
                    ScreenMessages.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
        }

        private static void CountDiscoveries(SubterraScenario scenario, out int worlds, out int named)
        {
            var bodies = new HashSet<string>();
            named = 0;
            foreach (SubterraScenario.Discovery d in scenario.Discovered)
            {
                if (string.IsNullOrEmpty(d.Body))
                {
                    continue;
                }

                bodies.Add(d.Body);
                CelestialBody body = FlightGlobals.GetBodyByName(d.Body);
                if (body != null && BodyRegistry.Instance != null && BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime) && CareerRewards.IsNamed(runtime, d.Id))
                {
                    named++;
                }
            }

            worlds = bodies.Count;
        }

        // The layers a core sample has brought science from (the core drill's subjects: one per layer of a world).
        private static int LayersSampled()
        {
            if (ResearchAndDevelopment.Instance == null)
            {
                return 0;
            }

            int n = 0;
            string prefix = ModuleSubterraCoreDrill.ExperimentId + "@";
            foreach (ScienceSubject subject in ResearchAndDevelopment.GetSubjects())
            {
                if (subject != null && subject.science > 0.01f && subject.id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>The guide's list: each achievement, done (with the craft and the date) or not yet.</summary>
        public static string ListText()
        {
            SubterraScenario scenario = SubterraScenario.Instance;
            var text = new StringBuilder();
            int done = 0;
            foreach (string id in Achievements.Ids)
            {
                string title = Localizer.Format("#Subterra_Ach_" + id + "_title");
                string desc = Localizer.Format("#Subterra_Ach_" + id + "_desc");
                if (scenario != null && scenario.AchievementOf(id, out string vessel, out double ut))
                {
                    done++;
                    text.Append("<color=#9fdf9f><b>").Append(title).Append("</b></color>: ").Append(desc).Append('\n')
                        .Append("    ").Append(Localizer.Format("#Subterra_Ach_Done", KSPUtil.PrintDate(ut, false), string.IsNullOrEmpty(vessel) ? "-" : vessel)).Append("\n\n");
                }
                else
                {
                    text.Append("<color=#a0a0a0><b>").Append(title).Append("</b>: ").Append(desc).Append("</color>\n\n");
                }
            }

            return Localizer.Format("#Subterra_Ach_Count", done, Achievements.Ids.Length) + "\n\n" + text;
        }
    }
}
