using System;
using System.Collections.Generic;
using System.Globalization;
using Subterra.Core.Meshing;
using Subterra.Core.Model;

namespace Subterra.Core.Environment
{
    /// <summary>A crater another mod made (AsteroidalDetail's impacts), as Subterra needs it to put rock under it.</summary>
    public sealed class ImpactSpec
    {
        /// <summary>Its name, unique within the mod that sent it.</summary>
        public string Id;

        public double Lat;

        public double Lon;

        /// <summary>The crater's radius (m), rim to centre.</summary>
        public double Radius;

        /// <summary>Depth (m) of its floor under the body's datum (negative: above it).</summary>
        public double FloorDepth;

        /// <summary>A complex crater (flat floor, central peak), not a simple bowl.</summary>
        public bool Complex;

        /// <summary>What struck: <c>Iron</c>, <c>StonyIron</c>, <c>Stony</c>, <c>Carbonaceous</c> or <c>Icy</c> (null: stony).</summary>
        public string Impactor;

        /// <summary>The surface biome at its centre (which column of layers it was cut into), or null.</summary>
        public string Biome;

        /// <summary>The impactor's resources, share of its mass in % (AsteroidalDetail's draw for it), or null.</summary>
        public Dictionary<string, double> Composition;

        /// <summary>
        /// How long ago it struck (Myr). AsteroidalDetail's craters are made during the game, so 0 by default: the breccia
        /// they leave is the youngest rock of its world (Lucas: the rock under an AD crater should carry that crater's age).
        /// </summary>
        public double AgeMyr;
    }

    /// <summary>
    /// The rock an impact leaves under its crater, as blocks (<see cref="InclusionSpec"/>) for <see cref="Strata.SetExternal"/>
    /// (Lucas: connect AsteroidalDetail and Subterra). Under the floor a lens of breccia (the crater's own rock, crushed,
    /// with some of the impactor mixed in; on a complex crater melt breccia); under a complex crater's centre the uplift,
    /// rock from deeper raised by the rebound; and, where it could survive the impact (iron the best, carbonaceous stone
    /// the worst, small craters only), what is left of the impactor, holding its resources. [Claude, revisar]
    /// </summary>
    public static class ImpactUnderground
    {
        /// <summary>Craters smaller than this (radius, m) leave nothing Subterra draws.</summary>
        public const double MinRadius = 5;

        /// <summary>A well's yield (units/s) per 1% of the impactor's mass in a resource.</summary>
        public const double YieldPerShare = 0.0015;

        /// <summary>Share of the impactor's yields mixed into the breccia (AsteroidalDetail's floors hold 40% of it).</summary>
        public const double BrecciaShare = 0.4;

        private static readonly Dictionary<string, LayerSpec> Templates = new Dictionary<string, LayerSpec>(StringComparer.Ordinal)
        {
            ["ImpactBreccia"] = Rock("ImpactBreccia", 0.45, 2.6, new[] { 0.42f, 0.40f, 0.38f }, "Breccia"),
            ["ImpactMeltBreccia"] = Rock("ImpactMeltBreccia", 0.55, 2.9, new[] { 0.34f, 0.32f, 0.31f }, "Breccia"),
            ["IcyImpactBreccia"] = Rock("IcyImpactBreccia", 0.3, 1.2, new[] { 0.62f, 0.64f, 0.66f }, "Ice"),
            ["IronImpactor"] = Rock("IronImpactor", 0.9, 7.8, new[] { 0.55f, 0.53f, 0.50f }, "Metal", ("Ore", 0.06), ("MetallicOre", 0.1)),
            ["StonyIronImpactor"] = Rock("StonyIronImpactor", 0.8, 4.8, new[] { 0.50f, 0.48f, 0.40f }, "Olivine", ("Ore", 0.05), ("MetallicOre", 0.05)),
            ["StonyImpactor"] = Rock("StonyImpactor", 0.7, 3.4, new[] { 0.40f, 0.38f, 0.35f }, "Breccia", ("Ore", 0.05)),
            ["CarbonaceousImpactor"] = Rock("CarbonaceousImpactor", 0.4, 2.2, new[] { 0.17f, 0.16f, 0.15f }, "Basalt", ("Ore", 0.03), ("Water", 0.02)),
        };

        /// <summary>The layers an impact can leave, by name (their display names, lore and dug-hole biomes).</summary>
        public static IEnumerable<string> LayerNames => Templates.Keys;

        /// <summary>The template of an impact layer (no host's colour or yields), or null.</summary>
        public static LayerSpec Template(string name) => name != null && Templates.TryGetValue(name, out LayerSpec t) ? t : null;

        /// <summary>The blocks under <paramref name="impacts"/> on a body of <paramref name="strata"/>; impactors first, then uplifts, then breccias.</summary>
        public static List<InclusionSpec> Make(IReadOnlyList<ImpactSpec> impacts, Strata strata)
        {
            var impactors = new List<InclusionSpec>();
            var uplifts = new List<InclusionSpec>();
            var lenses = new List<InclusionSpec>();
            if (impacts == null || strata == null)
            {
                return impactors;
            }

            foreach (ImpactSpec impact in impacts)
            {
                if (impact == null || !(impact.Radius >= MinRadius) || double.IsNaN(impact.FloorDepth) || double.IsNaN(impact.Lat) || double.IsNaN(impact.Lon))
                {
                    continue;
                }

                double r = impact.Radius, floor = impact.FloorDepth;
                LayerSpec host = strata.LayerAt(Math.Max(0, floor + 0.2 * r), impact.Biome);
                if (host == null)
                {
                    continue;
                }

                string id = impact.Id ?? FormattableString.Invariant($"{impact.Lat:F4},{impact.Lon:F4}");
                InclusionSpec piece = Impactor(impact, id, host);
                if (piece != null)
                {
                    impactors.Add(piece);
                }

                if (impact.Complex)
                {
                    // Rebound: the rock under the centre comes up from about a twelfth of the crater's diameter deeper.
                    double centre = floor + 0.25 * r;
                    LayerSpec here = strata.LayerAt(Math.Max(0, centre), impact.Biome);
                    LayerSpec deeper = strata.LayerAt(Math.Max(0, centre + 0.17 * r), impact.Biome);
                    if (deeper != null && deeper != here)
                    {
                        uplifts.Add(Block(id + "/uplift", impact, centre, 0.2 * r, 0.3, deeper, own: false));
                    }
                }

                lenses.Add(Block(id + "/breccia", impact, floor + (impact.Complex ? 0.12 : 0.15) * r, (impact.Complex ? 0.42 : 0.35) * r, 0.25,
                    Breccia(impact, host), own: true));
            }

            impactors.AddRange(uplifts);
            impactors.AddRange(lenses);
            return impactors;
        }

        /// <summary>What survives of the impactor, or null: iron under craters to 2 km across... carbonaceous stone only under small ones.</summary>
        private static InclusionSpec Impactor(ImpactSpec impact, string id, LayerSpec host)
        {
            string kind = impact.Impactor ?? "Stony";
            double most;
            switch (kind)
            {
                case "Iron": most = 1000; break;
                case "StonyIron": most = 500; break;
                case "Stony": most = 150; break;
                case "Carbonaceous": most = 75; break;
                default: return null;
            }

            if (impact.Radius > most)
            {
                return null;
            }

            LayerSpec template = Templates[kind + "Impactor"];
            LayerSpec rock = Copy(template);
            rock.Gradient = host.Gradient;
            if (impact.Composition != null && impact.Composition.Count > 0)
            {
                rock.Yields = new Dictionary<string, double>();
                foreach (KeyValuePair<string, double> share in impact.Composition)
                {
                    double y = share.Value * YieldPerShare;
                    if (y >= 0.001)
                    {
                        rock.Yields[share.Key] = y;
                    }
                }
            }

            double radius = Math.Max(1.5, Math.Min(150, 0.05 * impact.Radius));
            double depth = impact.FloorDepth + (impact.Complex ? 0.1 : 0.25) * impact.Radius;
            return Block(id + "/impactor", impact, depth, radius, 0.45, rock, own: true);
        }

        // The crater's own rock crushed (on icy ground, ice full of grit), darker, a little softer and lighter, with its yields
        // and some of the impactor's.
        private static LayerSpec Breccia(ImpactSpec impact, LayerSpec host)
        {
            bool icy = host.Density < 1.6 || RockTextures.KindFor(host.Name, host.Texture) == RockKind.Ice;
            string name = icy ? "IcyImpactBreccia" : impact.Complex ? "ImpactMeltBreccia" : "ImpactBreccia";
            LayerSpec rock = Copy(Templates[name]);
            // Crushed (and on a complex crater melted) by this impact: formed when it struck.
            double age = Math.Max(0, impact.AgeMyr);
            rock.AgeOldMyr = age;
            rock.AgeYoungMyr = age;
            float dark = impact.Complex && !icy ? 0.65f : 0.8f;
            float[] t = host.Tint ?? new[] { 0.5f, 0.5f, 0.5f };
            rock.Tint = new[] { t[0] * dark, t[1] * dark, t[2] * dark };
            rock.Hardness = host.Hardness * (impact.Complex ? 0.9 : 0.75);
            rock.Density = host.Density * 0.92;
            rock.Gradient = host.Gradient;
            rock.Yields = new Dictionary<string, double>(host.Yields ?? new Dictionary<string, double>());
            if (impact.Composition != null)
            {
                foreach (KeyValuePair<string, double> share in impact.Composition)
                {
                    double y = share.Value * YieldPerShare * BrecciaShare;
                    if (y >= 0.001)
                    {
                        rock.Yields.TryGetValue(share.Key, out double had);
                        rock.Yields[share.Key] = had + y;
                    }
                }
            }

            return rock;
        }

        private static InclusionSpec Block(string name, ImpactSpec impact, double depth, double radius, double lumpiness, LayerSpec rock, bool own)
        {
            if (own)
            {
                rock.Top = Math.Max(0, depth - radius);
                rock.Bottom = depth + radius;
            }

            return new InclusionSpec
            {
                Name = name,
                Lat = impact.Lat,
                Lon = impact.Lon,
                Depth = depth,
                Radius = radius,
                Lumpiness = lumpiness,
                Layer = rock,
            };
        }

        /// <summary>Reads <c>Ore:12.5;MetallicOre:60</c> (shares in %); bad entries are skipped.</summary>
        public static Dictionary<string, double> ParseComposition(string text)
        {
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }

            foreach (string entry in text.Split(';'))
            {
                int colon = entry.IndexOf(':');
                if (colon <= 0 || !double.TryParse(entry.Substring(colon + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double share) || !(share > 0))
                {
                    continue;
                }

                result[entry.Substring(0, colon).Trim()] = share;
            }

            return result;
        }

        private static LayerSpec Rock(string name, double hardness, double density, float[] tint, string texture, params (string res, double y)[] yields)
        {
            var layer = new LayerSpec
            {
                Name = name,
                DisplayName = "#Subterra_Layer_" + name,
                Hardness = hardness,
                Density = density,
                Gradient = 20,
                Tint = tint,
                Texture = texture,
            };
            foreach ((string res, double y) in yields)
            {
                layer.Yields[res] = y;
            }

            return layer;
        }

        private static LayerSpec Copy(LayerSpec t) => new LayerSpec
        {
            Name = t.Name,
            DisplayName = t.DisplayName,
            Hardness = t.Hardness,
            Density = t.Density,
            Gradient = t.Gradient,
            Tint = (float[])t.Tint.Clone(),
            Texture = t.Texture,
            Yields = new Dictionary<string, double>(t.Yields),
        };
    }
}
