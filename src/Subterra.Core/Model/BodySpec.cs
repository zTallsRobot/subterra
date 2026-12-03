using System.Collections.Generic;

namespace Subterra.Core.Model
{
    /// <summary>Everything Subterra adds to one celestial body (one or more <c>SUBTERRA_BODY</c> nodes).</summary>
    public sealed class BodySpec
    {
        public string Body { get; set; }

        public bool Enabled { get; set; } = true;

        /// <summary>Prefix of procedural network ids (<c>MN-0427</c>).</summary>
        public string IdPrefix { get; set; }

        public double CaveScienceMultiplier { get; set; } = 1.5;

        public double SiteScienceMultiplier { get; set; } = 2.0;

        public GeothermSpec Geotherm { get; set; } = new GeothermSpec();

        /// <summary>
        /// Deepest a site's node or a field's roof may lie (m). 5 km on most bodies; more where its lore wants deeper caves
        /// (Lucas: Slate's, dead and cold, the deepest of all, into its mantle).
        /// </summary>
        public double MaxCaveDepth { get; set; } = Config.BodySpecParser.DefaultMaxCaveDepth;

        /// <summary>The rock's strength against closing voids, times the game's setting (cold, dead rock holds them deeper).</summary>
        public double VoidStrengthScale { get; set; } = 1;

        public List<LayerSpec> Strata { get; set; } = new List<LayerSpec>();

        public List<SiteSpec> Sites { get; set; } = new List<SiteSpec>();

        public List<FieldSpec> Fields { get; set; } = new List<FieldSpec>();

        public List<ScatterSpec> Scatters { get; set; } = new List<ScatterSpec>();

        public List<EnrichmentSpec> Enrichment { get; set; } = new List<EnrichmentSpec>();

        public List<ReliefSpec> Reliefs { get; set; } = new List<ReliefSpec>();

        /// <summary>Blocks of other rock inside the body, off its centre (INCLUSION).</summary>
        public List<InclusionSpec> Inclusions { get; set; } = new List<InclusionSpec>();

        /// <summary>The ocean under the ice, or null (sub-project 4).</summary>
        public OceanSpec Ocean { get; set; }
    }
}
