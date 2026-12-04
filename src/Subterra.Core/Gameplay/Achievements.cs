using System.Collections.Generic;

namespace Subterra.Core.Gameplay
{
    /// <summary>
    /// Subterra's achievements (Lucas, part 7: achievements; the notes: "Journey to the centre of Kerbin"). Each is a goal
    /// a player reaches once per game: counts kept in the save (caves entered, worlds, named caves, radar finds, layers
    /// sampled, centres reached) or a moment in flight (how deep the craft is, an ocean, a lake, a crystal room, a kerbal on
    /// foot in a cave, a tunnel of one's own). Trophies only: the rewards are the contracts' and the finds'. The game side
    /// fills a <see cref="Progress"/> and keeps the ones earned, with when and by whom. [Claude, revisar]
    /// </summary>
    public static class Achievements
    {
        /// <summary>What the game knows when it checks (counts from the save, the active craft's state now).</summary>
        public struct Progress
        {
            public int CavesEntered;
            public int WorldsWithCaves;
            public int NamedCavesEntered;

            /// <summary>Metres under the ground the active craft is now.</summary>
            public double Depth;

            public int WorldCentres;
            public int AsteroidCentres;
            public int RadarFinds;

            /// <summary>Different layers with a core sample's science (asteroid layers count too).</summary>
            public int LayersSampled;

            public bool InOcean;
            public bool InLake;
            public bool InCrystalRoom;
            public bool OnFootInCave;
            public bool InOwnTunnel;
        }

        /// <summary>The achievements in the order the guide lists them (each one's localization: #Subterra_Ach_&lt;id&gt;_title / _desc).</summary>
        public static readonly string[] Ids =
        {
            "FirstCave", "Caves10", "Caves50", "Worlds3", "Worlds8", "Named5", "Deep100", "Deep1000", "OnFoot",
            "Ocean", "Lake", "CrystalRoom", "Tunnel", "Radar10", "Layers10", "Centre", "AsteroidCentre",
        };

        /// <summary>The achievements this progress meets (earned or not before).</summary>
        public static List<string> Met(Progress p)
        {
            var met = new List<string>();
            void If(bool condition, string id)
            {
                if (condition)
                {
                    met.Add(id);
                }
            }

            If(p.CavesEntered >= 1, "FirstCave");
            If(p.CavesEntered >= 10, "Caves10");
            If(p.CavesEntered >= 50, "Caves50");
            If(p.WorldsWithCaves >= 3, "Worlds3");
            If(p.WorldsWithCaves >= 8, "Worlds8");
            If(p.NamedCavesEntered >= 5, "Named5");
            If(p.Depth >= 100, "Deep100");
            If(p.Depth >= 1000, "Deep1000");
            If(p.OnFootInCave, "OnFoot");
            If(p.InOcean, "Ocean");
            If(p.InLake, "Lake");
            If(p.InCrystalRoom, "CrystalRoom");
            If(p.InOwnTunnel, "Tunnel");
            If(p.RadarFinds >= 10, "Radar10");
            If(p.LayersSampled >= 10, "Layers10");
            If(p.WorldCentres >= 1, "Centre");
            If(p.AsteroidCentres >= 1, "AsteroidCentre");
            return met;
        }
    }
}
