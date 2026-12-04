using System;
using System.Collections.Generic;
using KSP.Localization;
using Subterra.Core.Gameplay;
using Subterra.Core.Radar;
using Subterra.Core.Tubes;
using UnityEngine;

namespace Subterra
{
    /// <summary>
    /// Rewards for finding caves (Lucas asked whether Subterra has a good career: it lacked discovery rewards and radar
    /// science). In career and science games:
    /// - entering a cave network for the first time gives science (and in career funds and reputation), twice as much for a
    ///   named site, scaled by the world's landed science value;
    /// - every network the radar finds (a hint, then a sure find) gives science, less and less on the same world (the n-th
    ///   sure find gives 1 / (1 + n / 5) of the first: <see cref="FindReward"/>), so a world's hundreds of hidden caves add
    ///   up to a few dozen times one find, not hundreds. [Claude, revisar: the amounts]
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class CareerRewards : MonoBehaviour
    {
        /// <summary>A sure radar find's science on a world, before the falloff: twice its landed science value, at least 1.</summary>
        public static double FindScience(CelestialBody body) => Math.Max(1, 2 * body.scienceValues.LandedDataValue);

        /// <summary>Real seconds radar science is gathered before one message tells it.</summary>
        private const float MessageSeconds = 4f;

        private DetectionStore subscribed;
        private double pendingScience;
        private int pendingFinds;
        private float messageDue;

        /// <summary>Whether this game gives science (career, science) and funds and reputation (career).</summary>
        public static bool GivesScience => HighLogic.CurrentGame != null
            && (HighLogic.CurrentGame.Mode == Game.Modes.CAREER || HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX);

        public static bool GivesFunds => HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.CAREER;

        /// <summary>The science a radar find gives, the <paramref name="earlier"/>-th sure find on its world (0: the first).</summary>
        public static double RadarScience(CelestialBody body, DetectionLevel level, int earlier, bool named)
        {
            return FindScience(body) * FindReward.Radar(level, earlier, named);
        }

        /// <summary>The first entry into <paramref name="net"/>: science (and funds and reputation in career). Returns the text of what was given.</summary>
        public static string Entered(CelestialBody body, TubeNetwork net)
        {
            if (!GivesScience || body == null || net == null)
            {
                return "";
            }

            double science = FindReward.Entry(body.scienceValues.LandedDataValue, net.IsNamed);
            string text = Grant(science, science * FindReward.FundsPerScience, FindReward.EntryReputation(net.IsNamed));
            Log.Info($"Discovery reward for {net.Id} on {body.bodyName}: {text}");
            return text;
        }

        /// <summary>Gives the amounts the game takes; the text of what was given ("" if nothing).</summary>
        public static string Grant(double science, double funds, double reputation)
        {
            var parts = new List<string>();
            if (GivesScience && science > 0 && ResearchAndDevelopment.Instance != null)
            {
                ResearchAndDevelopment.Instance.AddScience((float)science, TransactionReasons.Progression);
                parts.Add(Localizer.Format("#Subterra_Reward_Science", science.ToString("0.#")));
            }

            if (GivesFunds)
            {
                if (funds > 0 && Funding.Instance != null)
                {
                    Funding.Instance.AddFunds(funds, TransactionReasons.Progression);
                    parts.Add(Localizer.Format("#Subterra_Reward_Funds", funds.ToString("N0")));
                }

                if (reputation > 0 && Reputation.Instance != null)
                {
                    Reputation.Instance.AddReputation((float)reputation, TransactionReasons.Progression);
                    parts.Add(Localizer.Format("#Subterra_Reward_Reputation", reputation.ToString("0.#")));
                }
            }

            return string.Join(", ", parts.ToArray());
        }

        private void Update()
        {
            RadarScenario radar = RadarScenario.Instance;
            DetectionStore store = radar?.Detections;
            if (!ReferenceEquals(store, subscribed))
            {
                if (subscribed != null)
                {
                    subscribed.LevelRaised -= OnLevelRaised;
                }

                subscribed = store;
                if (store != null)
                {
                    store.LevelRaised += OnLevelRaised;
                }
            }

            if (pendingFinds > 0 && Time.realtimeSinceStartup >= messageDue)
            {
                string text = Localizer.Format("#Subterra_Reward_Radar", pendingFinds, pendingScience.ToString("0.#"));
                Log.Info($"Radar science: {pendingFinds} find(s), {pendingScience:F1} science");
                ScreenMessages.PostScreenMessage(text, 5f, ScreenMessageStyle.UPPER_LEFT);
                pendingFinds = 0;
                pendingScience = 0;
            }
        }

        private void OnDestroy()
        {
            if (subscribed != null)
            {
                subscribed.LevelRaised -= OnLevelRaised;
            }
        }

        internal static bool IsNamed(BodyRuntime runtime, string id)
        {
            foreach (TubeNetwork net in runtime.Catalog.Named)
            {
                if (net.Id == id)
                {
                    return true;
                }
            }

            return false;
        }

        private void OnLevelRaised(NetworkDetection record, DetectionLevel level)
        {
            try
            {
                if (!GivesScience || record == null || SubterraScenario.Instance == null || level == DetectionLevel.None)
                {
                    return;
                }

                CelestialBody body = FlightGlobals.GetBodyByName(record.Body);
                if (body == null)
                {
                    return;
                }

                bool named = BodyRegistry.Instance.TryGet(body, out BodyRuntime runtime) && IsNamed(runtime, record.NetworkId);
                int earlier = SubterraScenario.Instance.RadarFinds(body.bodyName);
                double science = RadarScience(body, level, earlier, named);
                if (level == DetectionLevel.Detected)
                {
                    SubterraScenario.Instance.AddRadarFind(body.bodyName);
                }

                if (science <= 0)
                {
                    return;
                }

                Grant(science, 0, 0);
                pendingScience += science;
                pendingFinds++;
                messageDue = Time.realtimeSinceStartup + MessageSeconds;
            }
            catch (Exception e)
            {
                Log.Error($"Radar science failed: {e}");
            }
        }
    }
}
