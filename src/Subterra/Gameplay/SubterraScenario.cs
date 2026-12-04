using System.Collections.Generic;
using System.Globalization;

namespace Subterra
{
    /// <summary>
    /// Saved with the game: discovered networks (with the waypoints made for their skylights, so they
    /// can be recreated before their cell is generated again), visited zones and the tunnels dug by the player.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION)]
    public sealed class SubterraScenario : ScenarioModule
    {
        private readonly Dictionary<string, Discovery> discovered = new Dictionary<string, Discovery>();
        private readonly HashSet<string> visited = new HashSet<string>();

        public static SubterraScenario Instance { get; private set; }

        public IEnumerable<Discovery> Discovered => discovered.Values;

        public bool IsDiscovered(string id) => discovered.ContainsKey(id);

        public bool Discover(Discovery d)
        {
            if (discovered.ContainsKey(d.Id))
            {
                return false;
            }

            discovered[d.Id] = d;
            return true;
        }

        /// <summary>Marks a zone of a network visited; true the first time.</summary>
        public bool Visit(string id, string zone) => visited.Add(id + "|" + zone);

        // Bodies whose centre was reached by digging (see CentreReward): body name -> who and when.
        private readonly Dictionary<string, (string vessel, double ut)> centres = new Dictionary<string, (string vessel, double ut)>();

        public bool CentreReached(string body) => centres.ContainsKey(body);

        /// <summary>Records that a vessel reached the body's centre; true the first time for that body.</summary>
        public bool ReachCentre(string body, string vessel, double ut)
        {
            if (centres.ContainsKey(body))
            {
                return false;
            }

            centres[body] = (vessel, ut);
            return true;
        }

        /// <summary>The bodies (and "AD:" asteroids) whose centre was reached.</summary>
        public IEnumerable<string> Centres => centres.Keys;

        // Achievements earned (SubterraAchievements): id -> who and when.
        private readonly Dictionary<string, (string vessel, double ut)> achievements = new Dictionary<string, (string vessel, double ut)>();

        public bool HasAchievement(string id) => achievements.ContainsKey(id);

        public bool AchievementOf(string id, out string vessel, out double ut)
        {
            bool has = achievements.TryGetValue(id, out (string vessel, double ut) a);
            vessel = a.vessel;
            ut = a.ut;
            return has;
        }

        /// <summary>Records an achievement; true the first time.</summary>
        public bool Earn(string id, string vessel, double ut)
        {
            if (achievements.ContainsKey(id))
            {
                return false;
            }

            achievements[id] = (vessel, ut);
            return true;
        }

        // Sure radar finds per body (CareerRewards: each one gives less science than the one before).
        private readonly Dictionary<string, int> radarFinds = new Dictionary<string, int>();

        public int RadarFinds(string body) => body != null && radarFinds.TryGetValue(body, out int n) ? n : 0;

        public int RadarFindsTotal
        {
            get
            {
                int n = 0;
                foreach (int c in radarFinds.Values)
                {
                    n += c;
                }

                return n;
            }
        }

        public void AddRadarFind(string body)
        {
            if (body != null)
            {
                radarFinds[body] = RadarFinds(body) + 1;
            }
        }

        /// <summary>Cave networks entered on <paramref name="body"/> (or everywhere when null).</summary>
        public int DiscoveredOn(string body)
        {
            int n = 0;
            foreach (Discovery d in discovered.Values)
            {
                if (body == null || d.Body == body)
                {
                    n++;
                }
            }

            return n;
        }

        public override void OnAwake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public override void OnSave(ConfigNode node)
        {
            foreach (Discovery d in discovered.Values)
            {
                ConfigNode n = node.AddNode("DISCOVERED");
                n.AddValue("id", d.Id);
                n.AddValue("body", d.Body);
                n.AddValue("name", d.Name);
                foreach (WaypointInfo w in d.Waypoints)
                {
                    ConfigNode wn = n.AddNode("WAYPOINT");
                    wn.AddValue("name", w.Name);
                    wn.AddValue("lat", w.Lat.ToString("R", CultureInfo.InvariantCulture));
                    wn.AddValue("lon", w.Lon.ToString("R", CultureInfo.InvariantCulture));
                }
            }

            foreach (string v in visited)
            {
                string[] parts = v.Split('|');
                ConfigNode n = node.AddNode("VISITED");
                n.AddValue("id", parts[0]);
                n.AddValue("zone", parts.Length > 1 ? parts[1] : "");
            }

            foreach (KeyValuePair<string, (string vessel, double ut)> c in centres)
            {
                ConfigNode n = node.AddNode("CENTRE_REACHED");
                n.AddValue("body", c.Key);
                n.AddValue("vessel", c.Value.vessel ?? "");
                n.AddValue("ut", c.Value.ut.ToString("R", CultureInfo.InvariantCulture));
            }

            foreach (KeyValuePair<string, int> r in radarFinds)
            {
                ConfigNode n = node.AddNode("RADAR_FINDS");
                n.AddValue("body", r.Key);
                n.AddValue("count", r.Value.ToString(CultureInfo.InvariantCulture));
            }

            foreach (KeyValuePair<string, (string vessel, double ut)> a in achievements)
            {
                ConfigNode n = node.AddNode("ACHIEVEMENT");
                n.AddValue("id", a.Key);
                n.AddValue("vessel", a.Value.vessel ?? "");
                n.AddValue("ut", a.Value.ut.ToString("R", CultureInfo.InvariantCulture));
            }

            ExcavationService.Save(node);
        }

        public override void OnLoad(ConfigNode node)
        {
            discovered.Clear();
            visited.Clear();
            foreach (ConfigNode n in node.GetNodes("DISCOVERED"))
            {
                var d = new Discovery { Id = n.GetValue("id"), Body = n.GetValue("body"), Name = n.GetValue("name") };
                if (string.IsNullOrEmpty(d.Id))
                {
                    continue;
                }

                foreach (ConfigNode wn in n.GetNodes("WAYPOINT"))
                {
                    if (double.TryParse(wn.GetValue("lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lat)
                        && double.TryParse(wn.GetValue("lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
                    {
                        d.Waypoints.Add(new WaypointInfo { Name = wn.GetValue("name"), Lat = lat, Lon = lon });
                    }
                }

                discovered[d.Id] = d;
            }

            foreach (ConfigNode n in node.GetNodes("VISITED"))
            {
                visited.Add(n.GetValue("id") + "|" + n.GetValue("zone"));
            }

            centres.Clear();
            foreach (ConfigNode n in node.GetNodes("CENTRE_REACHED"))
            {
                string body = n.GetValue("body");
                if (!string.IsNullOrEmpty(body))
                {
                    double.TryParse(n.GetValue("ut"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ut);
                    centres[body] = (n.GetValue("vessel"), ut);
                }
            }

            radarFinds.Clear();
            foreach (ConfigNode n in node.GetNodes("RADAR_FINDS"))
            {
                string body = n.GetValue("body");
                if (!string.IsNullOrEmpty(body) && int.TryParse(n.GetValue("count"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                {
                    radarFinds[body] = count;
                }
            }

            achievements.Clear();
            foreach (ConfigNode n in node.GetNodes("ACHIEVEMENT"))
            {
                string id = n.GetValue("id");
                if (!string.IsNullOrEmpty(id))
                {
                    double.TryParse(n.GetValue("ut"), NumberStyles.Float, CultureInfo.InvariantCulture, out double ut);
                    achievements[id] = (n.GetValue("vessel"), ut);
                }
            }

            ExcavationService.Load(node);
        }

        public sealed class Discovery
        {
            public string Id;
            public string Body;
            public string Name;
            public List<WaypointInfo> Waypoints = new List<WaypointInfo>();
        }

        public struct WaypointInfo
        {
            public string Name;
            public double Lat;
            public double Lon;
        }
    }
}
