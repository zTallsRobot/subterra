using System;
using System.Collections.Generic;
using System.Globalization;
using Contracts;
using KSP.Localization;
using KSPAchievements;
using Subterra.Core.Model;
using Subterra.Core.Radar;
using Subterra.Core.Tubes;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// One goal of a Subterra contract, checked every 2 s while the contract is active (the same pattern as
    /// AsteroidalDetail's contracts). Goals that count something (radar finds, a sample's science) remember the count the
    /// first time they are checked after the contract is accepted, so only what happens afterwards counts.
    /// </summary>
    public class SubterraGoal : ContractParameter
    {
        public string goal = "";
        public string body = "";
        public string target = "";
        public string label = "";
        public double amount = 1;

        /// <summary>The count when the contract was accepted; NaN until the first check.</summary>
        public double baseline = double.NaN;

        private float nextCheck;

        public SubterraGoal()
        {
        }

        public SubterraGoal(string goal, string body, string target, string label, double amount)
        {
            this.goal = goal;
            this.body = body;
            this.target = target;
            this.label = label;
            this.amount = amount;
        }

        protected override string GetTitle() => label;

        protected override string GetHashString() => goal + "|" + body + "|" + target + "|" + amount.ToString(CultureInfo.InvariantCulture);

        protected override void OnSave(ConfigNode node)
        {
            node.AddValue("goal", goal);
            node.AddValue("body", body);
            node.AddValue("target", target);
            node.AddValue("label", label);
            node.AddValue("amount", amount.ToString("R", CultureInfo.InvariantCulture));
            if (!double.IsNaN(baseline))
            {
                node.AddValue("baseline", baseline.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        protected override void OnLoad(ConfigNode node)
        {
            goal = node.GetValue("goal") ?? "";
            body = node.GetValue("body") ?? "";
            target = node.GetValue("target") ?? "";
            label = node.GetValue("label") ?? "";
            if (!double.TryParse(node.GetValue("amount"), NumberStyles.Float, CultureInfo.InvariantCulture, out amount))
            {
                amount = 1;
            }

            if (!double.TryParse(node.GetValue("baseline"), NumberStyles.Float, CultureInfo.InvariantCulture, out baseline))
            {
                baseline = double.NaN;
            }
        }

        protected override void OnUpdate()
        {
            if (Root == null || Root.ContractState != Contract.State.Active || Time.time < nextCheck)
            {
                return;
            }

            nextCheck = Time.time + 2f;
            try
            {
                if (Check())
                {
                    SetComplete();
                }
            }
            catch (Exception e)
            {
                Log.Error($"Contract goal {goal} failed: {e}");
            }
        }

        private bool Check()
        {
            switch (goal)
            {
                case "enter":
                    return SubterraScenario.Instance != null && SubterraScenario.Instance.IsDiscovered(target);
                case "depth":
                {
                    Vessel v = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
                    if (v == null || v.mainBody == null || v.mainBody.bodyName != body)
                    {
                        return false;
                    }

                    UndergroundState state = UndergroundTracker.For(v);
                    return state.Inside && state.Depth >= amount;
                }

                case "find":
                    return Counted(SubterraContract.SureFinds(body));
                case "core":
                {
                    ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(target);
                    return Counted(subject != null ? subject.science : 0, 0.01);
                }

                default:
                    return false;
            }
        }

        // A count that must grow by the goal's amount (or by more than a sliver) after the contract was accepted.
        private bool Counted(double now, double sliver = -1)
        {
            if (now < 0)
            {
                return false;
            }

            if (double.IsNaN(baseline))
            {
                baseline = now;
                return false;
            }

            return sliver >= 0 ? now > baseline + sliver : now >= baseline + amount;
        }
    }

    /// <summary>
    /// Shared plumbing of Subterra's contracts (Lucas: a career for Subterra): a world the player has reached, rewards by
    /// prestige and by how far the world is (the stock contracts' destination weight), at most one of each type offered or
    /// active at a time.
    /// </summary>
    public abstract class SubterraContract : Contract
    {
        public string body = "";
        public string target = "";
        public string targetName = "";

        /// <summary>Extra words for the description (where to look).</summary>
        public string hint = "";

        protected static readonly System.Random Random = new System.Random();

        protected float Scale
        {
            get
            {
                switch (Prestige)
                {
                    case ContractPrestige.Significant: return 1.6f;
                    case ContractPrestige.Exceptional: return 2.5f;
                    default: return 1f;
                }
            }
        }

        /// <summary>Picks by prestige: trivial, significant, exceptional.</summary>
        protected T ByPrestige<T>(T trivial, T significant, T exceptional) =>
            Prestige == ContractPrestige.Exceptional ? exceptional : Prestige == ContractPrestige.Significant ? significant : trivial;

        protected bool Crowded<T>() where T : SubterraContract
        {
            if (ContractSystem.Instance == null)
            {
                return true;
            }

            return ContractSystem.Instance.GetCurrentContracts((T c) => c.ContractState == State.Offered || c.ContractState == State.Active).Length != 0;
        }

        protected void Rewards(CelestialBody where, float advance, float completion, float science, float reputation, float deadlineYears)
        {
            float scale = Scale * Weight(where);
            SetExpiry();
            SetDeadlineYears(deadlineYears, where);
            SetFunds(advance * scale, completion * scale, advance * scale * 0.5f, where);
            SetScience(science * Scale * Mathf.Max(1f, where.scienceValues.LandedDataValue), where);
            SetReputation(reputation * scale, reputation * scale * 0.5f, where);
        }

        // How far and hard the world is, as the stock contracts weigh it (Kerbin 1, the Mun about 2).
        private static float Weight(CelestialBody where)
        {
            float w = GameVariables.Instance != null ? GameVariables.Instance.GetContractDestinationWeight(where) : 1f;
            return Mathf.Clamp(w, 1f, 10f);
        }

        /// <summary>The worlds Subterra runs on that the player has landed on (or, with <paramref name="orbitEnough"/>, orbited).</summary>
        protected static List<CelestialBody> Reached(bool orbitEnough)
        {
            var list = new List<CelestialBody>();
            foreach (BodyRuntime runtime in BodyRegistry.Instance.Bodies.Values)
            {
                CelestialBody b = runtime.Body;
                if (b == null)
                {
                    continue;
                }

                CelestialBodySubtree tree = ProgressTracking.Instance != null ? ProgressTracking.Instance.GetBodyTree(b) : null;
                bool landed = b.isHomeWorld || (tree != null && tree.landing != null && tree.landing.IsComplete);
                bool orbited = tree != null && tree.orbit != null && tree.orbit.IsComplete;
                if (landed || (orbitEnough && orbited))
                {
                    list.Add(b);
                }
            }

            return list;
        }

        protected static T Pick<T>(List<T> list) => list.Count == 0 ? default : list[Random.Next(list.Count)];

        /// <summary>Whether any of these parts has been researched.</summary>
        protected static bool Researched(params string[] parts)
        {
            if (ResearchAndDevelopment.Instance == null)
            {
                return false;
            }

            foreach (string name in parts)
            {
                AvailablePart ap = PartLoader.getPartInfoByName(name);
                if (ap != null && ResearchAndDevelopment.PartTechAvailable(ap))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Cave networks the radar has surely found on a world (all the game's radar records).</summary>
        public static int SureFinds(string bodyName)
        {
            DetectionStore store = RadarScenario.Instance?.Detections;
            if (store == null)
            {
                return -1;
            }

            int n = 0;
            foreach (NetworkDetection d in store.All)
            {
                if (d.Body == bodyName && d.Level == DetectionLevel.Detected)
                {
                    n++;
                }
            }

            return n;
        }

        public override bool MeetRequirements() => SubterraScenario.Instance != null && BodyRegistry.Instance.Bodies.Count > 0;

        protected override string GetHashString() => GetType().Name + "|" + body + "|" + target;

        protected override void OnSave(ConfigNode node)
        {
            node.AddValue("body", body);
            node.AddValue("target", target);
            node.AddValue("targetName", targetName);
            node.AddValue("hint", hint);
        }

        protected override void OnLoad(ConfigNode node)
        {
            body = node.GetValue("body") ?? "";
            target = node.GetValue("target") ?? "";
            targetName = node.GetValue("targetName") ?? "";
            hint = node.GetValue("hint") ?? "";
        }

        public override bool CanBeCancelled() => true;

        public override bool CanBeDeclined() => true;

        /// <summary>A text with the target (1), the world (2) and the hint (3).</summary>
        protected string L(string key) => Localizer.Format(key, targetName, BodyName(body), hint);

        protected static string BodyName(string name)
        {
            CelestialBody b = FlightGlobals.GetBodyByName(name);
            return b != null ? b.displayName.LocalizeRemoveGender() : name;
        }
    }

    /// <summary>Go into a named cave (a site with its own name and story) nobody has entered yet.</summary>
    public class SubterraExploreContract : SubterraContract
    {
        protected override bool Generate()
        {
            if (Crowded<SubterraExploreContract>() || SubterraScenario.Instance == null)
            {
                return false;
            }

            // Trivial: a world already landed on; harder ones also worlds only orbited so far.
            var sites = new List<(CelestialBody body, TubeNetwork net)>();
            foreach (CelestialBody b in Reached(Prestige != ContractPrestige.Trivial))
            {
                if (!BodyRegistry.Instance.TryGet(b, out BodyRuntime runtime))
                {
                    continue;
                }

                foreach (TubeNetwork net in runtime.Catalog.Named)
                {
                    // Only places with a way in from the ground (not the chamber at the centre, not buried bubbles).
                    if (net.Skylights.Count > 0 && !SubterraScenario.Instance.IsDiscovered(net.Id))
                    {
                        sites.Add((b, net));
                    }
                }
            }

            if (sites.Count == 0)
            {
                return false;
            }

            (CelestialBody where, TubeNetwork site) = Pick(sites);
            body = where.bodyName;
            target = site.Id;
            targetName = string.IsNullOrEmpty(site.DisplayName) ? site.Id : Localizer.Format(site.DisplayName);
            Skylight door = site.Skylights[0];
            hint = Localizer.Format("#Subterra_Con_Explore_Where", door.Lat.ToString("0.0", CultureInfo.InvariantCulture) + "°",
                door.Lon.ToString("0.0", CultureInfo.InvariantCulture) + "°");
            AddParameter(new SubterraGoal("enter", body, target, L("#Subterra_Con_Explore_goal"), 1), null);
            Rewards(where, 8000f, 40000f, 12f, 8f, 4f);
            return true;
        }

        protected override string GetTitle() => L("#Subterra_Con_Explore_title");

        protected override string GetDescription() => L("#Subterra_Con_Explore_desc");

        protected override string GetSynopsys() => L("#Subterra_Con_Explore_syn");

        protected override string MessageCompleted() => L("#Subterra_Con_Explore_done");
    }

    /// <summary>Find some caves with a radar on a world (sure finds made after accepting).</summary>
    public class SubterraFindContract : SubterraContract
    {
        protected override bool Generate()
        {
            if (Crowded<SubterraFindContract>() || !Researched("SubterraEco", "SubterraPlomada", "SubterraZahori"))
            {
                return false;
            }

            CelestialBody where = Pick(Reached(true));
            if (where == null)
            {
                return false;
            }

            body = where.bodyName;
            int count = ByPrestige(2, 4, 8);
            target = count.ToString(CultureInfo.InvariantCulture);
            targetName = target;
            AddParameter(new SubterraGoal("find", body, "", L("#Subterra_Con_Find_goal"), count), null);
            Rewards(where, 5000f, 25000f, 8f, 5f, 2f);
            return true;
        }

        protected override string GetTitle() => L("#Subterra_Con_Find_title");

        protected override string GetDescription() => L("#Subterra_Con_Find_desc");

        protected override string GetSynopsys() => L("#Subterra_Con_Find_syn");

        protected override string MessageCompleted() => L("#Subterra_Con_Find_done");
    }

    /// <summary>Bring back (or send home) a core sample of one layer of rock of a world.</summary>
    public class SubterraCoreContract : SubterraContract
    {
        protected override bool Generate()
        {
            if (Crowded<SubterraCoreContract>() || !Researched("SubterraCoreDrill"))
            {
                return false;
            }

            ScienceExperiment experiment = ResearchAndDevelopment.GetExperiment(ModuleSubterraCoreDrill.ExperimentId);
            if (experiment == null)
            {
                return false;
            }

            // Deeper layers for harder contracts; a layer whose sample has not given most of its science yet.
            double reach = ByPrestige(30.0, 300.0, 1500.0);
            var choices = new List<(CelestialBody body, LayerSpec layer)>();
            foreach (CelestialBody b in Reached(false))
            {
                if (!BodyRegistry.Instance.TryGet(b, out BodyRuntime runtime))
                {
                    continue;
                }

                foreach (LayerSpec layer in runtime.Strata.Layers)
                {
                    if (layer.Top >= reach || (Prestige != ContractPrestige.Trivial && layer.Top < reach * 0.1))
                    {
                        continue;
                    }

                    ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(SubjectId(b, layer));
                    if (subject == null || subject.science < subject.scienceCap * 0.5f)
                    {
                        choices.Add((b, layer));
                    }
                }
            }

            if (choices.Count == 0)
            {
                return false;
            }

            (CelestialBody where, LayerSpec rock) = Pick(choices);
            body = where.bodyName;
            target = SubjectId(where, rock);
            targetName = string.IsNullOrEmpty(rock.DisplayName) ? rock.Name : Localizer.Format(rock.DisplayName);
            hint = Where(where, rock);
            AddParameter(new SubterraGoal("core", body, target, L("#Subterra_Con_Core_goal"), 1), null);
            Rewards(where, 6000f, 30000f, 10f, 5f, 3f);
            return true;
        }

        // "It starts about 12 m under the ground, under the Midlands and the Lowlands."
        private static string Where(CelestialBody b, LayerSpec layer)
        {
            string places;
            if (layer.Where.Count == 0)
            {
                places = Localizer.Format("#Subterra_Con_Core_Anywhere");
            }
            else
            {
                var names = new List<string>();
                foreach (string biome in layer.Where)
                {
                    names.Add(ScienceUtil.GetBiomedisplayName(b, biome));
                }

                places = Localizer.Format("#Subterra_Con_Core_Under", string.Join(", ", names.ToArray()));
            }

            return Localizer.Format("#Subterra_Con_Core_Where", Math.Max(1, Math.Round(layer.Top)).ToString("N0"), places);
        }

        /// <summary>The science subject of a core sample of <paramref name="layer"/> (as the drill makes it).</summary>
        public static string SubjectId(CelestialBody b, LayerSpec layer) =>
            ModuleSubterraCoreDrill.ExperimentId + "@" + b.name + ExperimentSituations.SrfLanded + layer.Name;

        protected override string GetTitle() => L("#Subterra_Con_Core_title");

        protected override string GetDescription() => L("#Subterra_Con_Core_desc");

        protected override string GetSynopsys() => L("#Subterra_Con_Core_syn");

        protected override string MessageCompleted() => L("#Subterra_Con_Core_done");
    }

    /// <summary>Take a craft (or a kerbal) down to some depth under the ground, in a cave or a dug tunnel.</summary>
    public class SubterraDepthContract : SubterraContract
    {
        protected override bool Generate()
        {
            if (Crowded<SubterraDepthContract>())
            {
                return false;
            }

            CelestialBody where = Pick(Reached(false));
            if (where == null)
            {
                return false;
            }

            body = where.bodyName;
            int metres = ByPrestige(30, 100, 300);
            target = metres.ToString(CultureInfo.InvariantCulture);
            targetName = target;
            AddParameter(new SubterraGoal("depth", body, "", L("#Subterra_Con_Depth_goal"), metres), null);
            Rewards(where, 6000f, 32000f, 8f, 6f, 3f);
            return true;
        }

        protected override string GetTitle() => L("#Subterra_Con_Depth_title");

        protected override string GetDescription() => L("#Subterra_Con_Depth_desc");

        protected override string GetSynopsys() => L("#Subterra_Con_Depth_syn");

        protected override string MessageCompleted() => L("#Subterra_Con_Depth_done");
    }
}
