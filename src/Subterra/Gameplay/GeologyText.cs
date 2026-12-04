using System.Globalization;
using KSP.Localization;
using Subterra.Core.Environment;

namespace Subterra
{
    /// <summary>Geologic ages as text: "4.4 Gyr", "250 Myr", a layer's span, its time-scale spans, its unit's name.</summary>
    public static class GeologyText
    {
        /// <summary>Rock younger than this (Myr, a thousand years) formed "just now": a crater made during the game.</summary>
        public const double FreshMyr = 0.001;

        /// <summary>An age, <paramref name="myr"/> million years ago: Gyr from a thousand, Myr down to one, "under 1 Myr" below, "just now" for rock made during the game.</summary>
        public static string Age(double myr)
        {
            if (myr < FreshMyr)
            {
                return Localizer.Format("#Subterra_Geo_Fresh");
            }

            if (myr >= 1000)
            {
                return Localizer.Format("#Subterra_Geo_Gyr", (myr / 1000).ToString("0.0##", CultureInfo.InvariantCulture));
            }

            if (myr >= 1)
            {
                return Localizer.Format("#Subterra_Geo_Myr", myr.ToString(myr >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture));
            }

            return Localizer.Format("#Subterra_Geo_Kyr");
        }

        /// <summary>When a layer formed: "4.4 Gyr to 3.8 Gyr ago", or "from 3.5 Gyr ago to now" for one still forming.</summary>
        public static string Span(LayerAge age) => age.OldMyr < FreshMyr ? Localizer.Format("#Subterra_Geo_SpanFresh")
            : age.YoungMyr <= 0
            ? Localizer.Format("#Subterra_Geo_SpanNow", Age(age.OldMyr))
            : Localizer.Format("#Subterra_Geo_Span", Age(age.OldMyr), Age(age.YoungMyr));

        /// <summary>The same, short, for the layer map's key: "4.4–3.8 Gyr", "250 Myr–now".</summary>
        public static string Short(LayerAge age)
        {
            if (age.OldMyr < FreshMyr)
            {
                return Localizer.Format("#Subterra_Geo_Fresh");
            }

            if (age.YoungMyr < 1)
            {
                return Age(age.OldMyr) + "–" + Localizer.Format("#Subterra_Geo_Now");
            }

            if (age.OldMyr >= 1000 && age.YoungMyr >= 1000)
            {
                return (age.OldMyr / 1000).ToString("0.0##", CultureInfo.InvariantCulture) + "–" + Age(age.YoungMyr);
            }

            return Age(age.OldMyr) + "–" + Age(age.YoungMyr);
        }

        /// <summary>A span of a time scale by its key (Kerbocene, Imbrikan...).</summary>
        public static string Interval(string key) => Localizer.Format("#Subterra_Geo_" + key);

        /// <summary>The spans of <paramref name="body"/>'s scale a layer formed in: "Pre-Munectarian – Imbrikan", or one.</summary>
        public static string Intervals(string body, LayerAge age)
        {
            string old = GeologicTime.Interval(body, age.OldMyr - 1e-6), young = GeologicTime.Interval(body, age.YoungMyr);
            return old == young ? Interval(old) : Interval(old) + " – " + Interval(young);
        }

        /// <summary>A geologic unit's kind by its key (Volcanic, Ice...).</summary>
        public static string Unit(string unit) => Localizer.Format("#Subterra_Geo_Unit_" + unit);
    }
}
