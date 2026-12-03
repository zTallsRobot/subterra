using KSP.Localization;

namespace Subterra
{
    /// <summary>
    /// Subterra's page in a game's difficulty settings (per save, changed from the pause menu too). Waypoints are off unless
    /// the player turns them on here (Lucas: waypoints should not exist unless the player wants them); a new game takes
    /// its default from <c>waypoints</c> in Settings.cfg.
    /// </summary>
    public sealed class SubterraGameParams : GameParameters.CustomParameterNode
    {
        public override string Title => Localizer.Format("#Subterra_Params_Title");

        public override string Section => "Subterra";

        public override string DisplaySection => "Subterra";

        public override int SectionOrder => 1;

        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;

        public override bool HasPresets => false;

        [GameParameters.CustomParameterUI("#Subterra_Params_Waypoints", toolTip = "#Subterra_Params_Waypoints_Tip")]
        public bool waypoints = Settings.Current.Waypoints;

        /// <summary>Whether this game wants Subterra's waypoints (skylights of found caves, the radar's finds).</summary>
        public static bool Waypoints
        {
            get
            {
                SubterraGameParams p = HighLogic.CurrentGame?.Parameters?.CustomParams<SubterraGameParams>();
                return p != null ? p.waypoints : Settings.Current.Waypoints;
            }
        }
    }
}
