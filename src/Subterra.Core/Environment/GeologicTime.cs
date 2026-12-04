using System;
using System.Collections.Generic;
using Subterra.Core.Model;

namespace Subterra.Core.Environment
{
    /// <summary>A span of a world's geologic time scale: its name (localization key suffix) and its bounds, millions of years ago.</summary>
    public sealed class GeologicSpan
    {
        public string Key;

        /// <summary>Its start (the older bound), Myr ago.</summary>
        public double FromMyr;

        /// <summary>Its end (the younger bound), Myr ago.</summary>
        public double ToMyr;
    }

    /// <summary>When a layer formed (Myr ago, oldest and youngest) and the kind of geologic unit it is.</summary>
    public readonly struct LayerAge
    {
        public LayerAge(double oldMyr, double youngMyr, string unit)
        {
            OldMyr = oldMyr;
            YoungMyr = youngMyr;
            Unit = unit;
        }

        public double OldMyr { get; }

        public double YoungMyr { get; }

        /// <summary>The unit's kind (localization key suffix): Primordial, Differentiation, AncientCrust, Bombardment, Volcanic,
        /// Sedimentary, Hydrated, Ice, Volatile, Surface, Impact, Active.</summary>
        public string Unit { get; }
    }

    /// <summary>
    /// Geologic units and time scales (Lucas: "añade el tema de unidades geologicas y escalas geologicas, similar a los
    /// meteoritos de AD"). The worlds' scales are AsteroidalDetail's (its KerbinGeology: the same names and bounds, so a
    /// meteorite's age and a core's read alike): Kerbin's is Earth's with Kerbal names, the Mun's, Duna's, Eve's and
    /// Moho's are the Moon's, Mars's, Venus's and Mercury's, Laythe, Tekto and Slate have their own, and every other solid
    /// world takes the general one of an airless world (Tylo's). Every layer has a formation age: the cfg's
    /// <c>ageOld</c>/<c>ageYoung</c>, or one told from its name and its world (a core formed as its world differentiated,
    /// a mare basalt in the late heavy bombardment's wake, a regolith over the ages since, ice on a moon's surface
    /// renewed lately...). [Claude, revisar]
    /// </summary>
    public static class GeologicTime
    {
        /// <summary>The system's age (Myr): the oldest grains, the first solids.</summary>
        public const double SystemMyr = 4567;

        private static readonly double[] KerbinEnds =
        {
            0.0117, 2.58, 5.333, 23.03, 33.9, 56.0, 66.0, 145.0, 201.4, 251.902,
            298.9, 358.9, 419.2, 443.8, 485.4, 538.8, 635.0, 720.0, 1000.0, 1200.0,
            1400.0, 1600.0, 1800.0, 2050.0, 2300.0, 2500.0, 2800.0, 3200.0, 3600.0, 4031.0,
            4600.0,
        };

        private static readonly string[] KerbinKeys =
        {
            "Kerbocene", "Pleistokerbene", "Pliokerbene", "Miokerbene", "Oligokerbene", "Eokerbene", "Paleokerbene", "Kretaceous", "Jebrassic", "Triassik",
            "Kermian", "Karboniferous", "Devonkian", "Silurkian", "Ordovikian", "Kambrian", "Ediakaran", "Kryogenian", "Tonkian", "Stenkian",
            "Ektasian", "Kalymmian", "Statherkian", "Orosirkian", "Rhyakian", "Siderkian", "Neoarkean", "Mesoarkean", "Paleoarkean", "Eoarkean",
            "Kadean",
        };

        private static readonly Dictionary<string, (double[] Ends, string[] Keys)> Scales = new Dictionary<string, (double[], string[])>(StringComparer.Ordinal)
        {
            ["Kerbin"] = (KerbinEnds, KerbinKeys),
            ["Mun"] = (new[] { 1100.0, 3200.0, 3850.0, 3920.0, 4600.0 }, new[] { "Kerpernican", "Kerbosthenian", "Imbrikan", "Munectarian", "PreMunectarian" }),
            ["Duna"] = (new[] { 3000.0, 3700.0, 4100.0, 4600.0 }, new[] { "Ikazonian", "Hesperikan", "Dunachian", "PreDunachian" }),
            ["Eve"] = (new[] { 300.0, 600.0, 800.0, 4600.0 }, new[] { "Evatlian", "Guinevian", "Evortunian", "PreEvortunian" }),
            ["Moho"] = (new[] { 1000.0, 3500.0, 3770.0, 3900.0, 4600.0 }, new[] { "Kuiperkian", "Mansurkian", "Kalorian", "Tolstokian", "PreTolstokian" }),
            ["Laythe"] = (new[] { 250.0, 900.0, 2800.0, 4000.0, 4600.0 }, new[] { "Kalderan", "Tidalian", "Archipelagian", "Abyssian", "PreLaythean" }),
            ["Tekto"] = (new[] { 700.0, 2200.0, 4100.0, 4600.0 }, new[] { "Limnian", "Smogian", "Kryovolkanian", "PreTektian" }),
            ["Slate"] = (new[] { 1000.0, 3200.0, 3500.0, 3900.0, 4600.0 }, new[] { "Glintian", "Barrenian", "Stripian", "Pluvian", "PreSlatean" }),
            ["*"] = (new[] { 800.0, 3000.0, 3800.0, 4150.0, 4600.0 }, new[] { "Brightrayan", "Kratonian", "Planitian", "Basinian", "PreTylonian" }),
        };

        /// <summary>Every span name any world's scale uses (their display names: <c>#Subterra_Geo_&lt;key&gt;</c>).</summary>
        public static IEnumerable<string> AllKeys
        {
            get
            {
                foreach (var scale in Scales.Values)
                {
                    foreach (string key in scale.Keys)
                    {
                        yield return key;
                    }
                }
            }
        }

        /// <summary>The kinds of unit <see cref="AgeOf"/> gives (<c>#Subterra_Geo_Unit_&lt;kind&gt;</c>).</summary>
        public static readonly string[] Units =
        {
            "Primordial", "Differentiation", "AncientCrust", "Bombardment", "Volcanic", "Sedimentary", "Hydrated", "Ice", "Volatile", "Surface", "Impact", "Active",
        };

        /// <summary>The scale <paramref name="body"/> uses, oldest span first.</summary>
        public static List<GeologicSpan> Scale(string body)
        {
            (double[] ends, string[] keys) = ScaleOf(body);
            var spans = new List<GeologicSpan>(ends.Length);
            double young = 0;
            for (int i = 0; i < ends.Length; i++)
            {
                spans.Add(new GeologicSpan { Key = keys[i], FromMyr = ends[i], ToMyr = young });
                young = ends[i];
            }

            spans.Reverse();
            return spans;
        }

        /// <summary>The span of <paramref name="body"/>'s scale that holds <paramref name="myr"/> Myr ago (the oldest beyond its start).</summary>
        public static string Interval(string body, double myr)
        {
            (double[] ends, string[] keys) = ScaleOf(body);
            for (int i = 0; i < ends.Length; i++)
            {
                if (Math.Max(0, myr) < ends[i])
                {
                    return keys[i];
                }
            }

            return keys[keys.Length - 1];
        }

        private static (double[] Ends, string[] Keys) ScaleOf(string body) =>
            body != null && Scales.TryGetValue(body, out var scale) ? scale : Scales["*"];

        /// <summary>When <paramref name="layer"/> formed on <paramref name="body"/>, and what kind of unit it is.</summary>
        public static LayerAge AgeOf(LayerSpec layer, string body)
        {
            LayerAge told = Tell((layer?.Name ?? "").ToLowerInvariant(), body ?? "");
            if (layer?.AgeOldMyr != null)
            {
                return new LayerAge(layer.AgeOldMyr.Value, layer.AgeYoungMyr ?? 0, told.Unit);
            }

            return told;
        }

        /// <summary>Share of a regional layer's span one place takes (its own lava flows, its own basin's fill).</summary>
        public const double PlaceShare = 0.35;

        /// <summary>
        /// When <paramref name="layer"/> formed at a place of <paramref name="body"/> (its surface biome,
        /// <paramref name="biome"/>). Lucas asked whether the outer layers have different ages by place: regional rock did
        /// not form everywhere at once (each mare flooded at its own time, each basin filled at its own pace), so a volcanic,
        /// sedimentary, hydrated, ice or basin-breccia layer, or the ancient crust, takes at each biome a part
        /// (<see cref="PlaceShare"/>) of its whole span, placed by the place's name; one still forming (its span reaching
        /// now) began at a place-dependent time and is still forming there. Global units (primordial, core and mantle,
        /// regolith, impacts, active ones), layers whose cfg gives the ages, and no biome keep the whole span. [Claude, revisar]
        /// </summary>
        public static LayerAge AgeOf(LayerSpec layer, string body, string biome)
        {
            LayerAge whole = AgeOf(layer, body);
            if (string.IsNullOrEmpty(biome) || layer == null || layer.AgeOldMyr != null || !Regional(whole.Unit))
            {
                return whole;
            }

            double span = whole.OldMyr - whole.YoungMyr;
            if (!(span > 0))
            {
                return whole;
            }

            double u = (Numerics.Hash.Of((body ?? "") + "/" + biome + "/" + layer.Name) % 100000) / 100000.0;
            if (whole.YoungMyr <= 0)
            {
                return new LayerAge(span * (1 - PlaceShare * 1.6 * u), 0, whole.Unit);
            }

            double young = whole.YoungMyr + u * span * (1 - PlaceShare);
            return new LayerAge(young + span * PlaceShare, young, whole.Unit);
        }

        /// <summary>Units whose age varies from place to place (<see cref="AgeOf(LayerSpec, string, string)"/>).</summary>
        public static bool Regional(string unit) =>
            unit == "Volcanic" || unit == "Sedimentary" || unit == "Hydrated" || unit == "Ice" || unit == "Bombardment" || unit == "AncientCrust";

        private static bool Has(string name, params string[] words)
        {
            foreach (string w in words)
            {
                if (name.Contains(w))
                {
                    return true;
                }
            }

            return false;
        }

        // First match wins: the specific words before the general ones ("impactor" before "impact", "megaregolith" before
        // "regolith", "icycrust" before "crust", "marebasalt" before "basalt").
        private static LayerAge Tell(string n, string body)
        {
            bool kerbin = body == "Kerbin", laythe = body == "Laythe", duna = body == "Duna", eve = body == "Eve", tekto = body == "Tekto";
            if (Has(n, "impactor"))
            {
                // The impactor's own stone: as old as the system; it only arrived later.
                return new LayerAge(SystemMyr, 4500, "Primordial");
            }

            if (Has(n, "impact"))
            {
                return new LayerAge(3900, 0, "Impact");
            }

            if (Has(n, "chondrite", "amorphous", "pebble", "cometcrust", "volatilerich", "organic", "carbonmonoxide", "fluffy"))
            {
                return new LayerAge(SystemMyr, 4500, "Primordial");
            }

            if (Has(n, "sintered"))
            {
                return new LayerAge(4550, 4400, "Primordial");
            }

            if (Has(n, "partialmelt", "magmachamber", "explodium"))
            {
                return new LayerAge(1, 0, "Active");
            }

            if (Has(n, "freshblue", "powderfrost", "nitrogenice", "methaneice", "oxygenice", "ringdust", "darkdust"))
            {
                return new LayerAge(10, 0, "Volatile");
            }

            if (Has(n, "tholinstain"))
            {
                return new LayerAge(100, 0, "Surface");
            }

            if (Has(n, "tholin"))
            {
                return new LayerAge(1000, 0, "Surface");
            }

            if (Has(n, "megaregolith"))
            {
                return new LayerAge(4400, 3800, "Bombardment");
            }

            if (Has(n, "regolith"))
            {
                return new LayerAge(3500, 0, "Surface");
            }

            if (Has(n, "breccia"))
            {
                return new LayerAge(4400, 3800, "Bombardment");
            }

            if (Has(n, "serpentinite"))
            {
                return new LayerAge(4400, 3000, "Hydrated");
            }

            if (Has(n, "seafloor", "pillow", "ooze"))
            {
                return kerbin ? new LayerAge(200, 0, "Volcanic") : laythe ? new LayerAge(500, 0, "Volcanic") : new LayerAge(3500, 1000, "Volcanic");
            }

            if (Has(n, "metal", "iron", "nickel", "mesosiderite", "pallasite", "core"))
            {
                return new LayerAge(4560, 4400, "Differentiation");
            }

            if (Has(n, "mantle", "asthenosphere", "transitionzone", "lithospher", "olivine", "peridot"))
            {
                return new LayerAge(4500, 4300, "Differentiation");
            }

            if (Has(n, "marebasalt"))
            {
                return new LayerAge(3900, 3100, "Volcanic");
            }

            if (Has(n, "island"))
            {
                return new LayerAge(100, 0, "Volcanic");
            }

            if (Has(n, "basalt", "volcanic", "lava", "magma", "eucrite"))
            {
                return kerbin ? new LayerAge(300, 0, "Volcanic") : eve ? new LayerAge(800, 0, "Volcanic") : laythe ? new LayerAge(250, 0, "Volcanic")
                    : duna ? new LayerAge(3700, 1000, "Volcanic") : body == "Mun" ? new LayerAge(3900, 3100, "Volcanic") : new LayerAge(3800, 1000, "Volcanic");
            }

            if (Has(n, "anorthosite"))
            {
                return new LayerAge(4460, 4300, "AncientCrust");
            }

            if (Has(n, "limestone", "sandstone", "sediment", "soil", "clay", "mud", "evaporite", "brine", "layered"))
            {
                return kerbin ? new LayerAge(540, 0, "Sedimentary") : duna ? new LayerAge(4100, 3000, "Sedimentary") : laythe ? new LayerAge(900, 0, "Sedimentary")
                    : tekto ? new LayerAge(2200, 0, "Sedimentary") : new LayerAge(3500, 0, "Sedimentary");
            }

            if (Has(n, "clathrate"))
            {
                return new LayerAge(3000, 0, "Ice");
            }

            if (Has(n, "diamond"))
            {
                return new LayerAge(4500, 0, "Active");
            }

            if (Has(n, "refrozen"))
            {
                return new LayerAge(4000, 3000, "Ice");
            }

            if (Has(n, "convective"))
            {
                return new LayerAge(500, 0, "Ice");
            }

            if (Has(n, "crystalline", "diapiric"))
            {
                return new LayerAge(100, 0, "Ice");
            }

            if (Has(n, "ammonia"))
            {
                return new LayerAge(1000, 0, "Volcanic");
            }

            if (Has(n, "highpressure", "icymantle"))
            {
                return new LayerAge(4500, 4000, "Differentiation");
            }

            if (Has(n, "iceshell"))
            {
                return new LayerAge(2000, 0, "Ice");
            }

            if (Has(n, "waterice", "polarice", "mintice", "glacier", "marbled"))
            {
                return new LayerAge(1000, 0, "Ice");
            }

            if (Has(n, "rubble"))
            {
                return new LayerAge(3000, 500, "Bombardment");
            }

            if (Has(n, "ice", "icy"))
            {
                return new LayerAge(4400, 3500, "Ice");
            }

            if (Has(n, "gabbro", "lowercrust", "diogenite"))
            {
                return kerbin ? new LayerAge(3000, 500, "AncientCrust") : new LayerAge(4400, 4000, "AncientCrust");
            }

            if (Has(n, "granite", "gneiss", "crust"))
            {
                return kerbin ? new LayerAge(3500, 500, "AncientCrust") : new LayerAge(4400, 4000, "AncientCrust");
            }

            return new LayerAge(4000, 1000, "AncientCrust");
        }
    }
}
