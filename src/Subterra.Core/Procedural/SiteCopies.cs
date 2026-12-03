using System;
using System.Collections.Generic;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Numerics;

namespace Subterra.Core.Procedural
{
    /// <summary>
    /// Sealed copies of a named site spread over its body (Lucas: no feature unique to a planet; the named one is the only
    /// one open from the surface, the others are found by the radar and reached by drilling). Each copy is the whole site
    /// moved to another place, its skylights, vents, ramps and portals closed, named after it with a number. Places are
    /// drawn from the site's own seed (the same in every game), in its band of latitude (or an allowed biome), away from
    /// every other site.
    /// </summary>
    public static class SiteCopies
    {
        /// <summary>Metres kept between a copy's nodes and any other site's (plus both widths).</summary>
        public const double KeepOut = 5000;

        /// <summary>Tries per copy before the rest are given up.</summary>
        private const int Tries = 80;

        /// <param name="allowed">Whether a copy's first node may go at (lat, lon) (its biome, say); null: anywhere in the band.</param>
        public static List<SiteSpec> Make(SiteSpec template, IReadOnlyList<SiteSpec> others, double bodyRadius, Func<double, double, bool> allowed = null)
        {
            var result = new List<SiteSpec>();
            if (template == null || template.Copies <= 0 || template.Nodes.Count == 0 || bodyRadius <= 0)
            {
                return result;
            }

            // Sites placed by altitude (tied to one place's ground or to a block inside the body) are not copied.
            if (template.Nodes.Exists(n => !double.IsNaN(n.Altitude)))
            {
                return result;
            }

            NodeSpec first = template.Nodes[0];
            double latMin = template.CopyLatMin, latMax = template.CopyLatMax;
            if (double.IsNaN(latMin) || double.IsNaN(latMax))
            {
                // Its own band of latitude, in its hemisphere (polar lakes stay polar).
                latMin = first.Lat >= 0 ? Math.Max(0, first.Lat - 15) : Math.Max(-89, first.Lat - 15);
                latMax = first.Lat >= 0 ? Math.Min(89, first.Lat + 15) : Math.Min(0, first.Lat + 15);
            }

            var rng = new Rng(Hash.Of((template.Name ?? "site") + "/copies"));
            var taken = new List<SiteSpec>(others);
            for (int tries = 0; result.Count < template.Copies && tries < template.Copies * Tries; tries++)
            {
                // Uniform over the band's area (sin of the latitude uniform), any longitude.
                double s0 = Math.Sin(latMin * Math.PI / 180), s1 = Math.Sin(latMax * Math.PI / 180);
                double lat = Math.Asin(s0 + (s1 - s0) * rng.NextDouble()) * 180 / Math.PI;
                double lon = rng.Range(-180, 180);
                if (allowed != null && !allowed(lat, lon))
                {
                    continue;
                }

                SiteSpec copy = Moved(template, result.Count + 2, lat - first.Lat, lon - first.Lon);
                if (Touches(copy, taken, bodyRadius))
                {
                    continue;
                }

                result.Add(copy);
                taken.Add(copy);
            }

            return result;
        }

        /// <summary>The name a copy's lore and texts come from: its template's ("Site_3" → "Site").</summary>
        public static string TemplateName(string name)
        {
            int cut = name?.LastIndexOf('_') ?? -1;
            if (cut <= 0 || cut == name.Length - 1)
            {
                return name;
            }

            for (int i = cut + 1; i < name.Length; i++)
            {
                if (!char.IsDigit(name[i]))
                {
                    return name;
                }
            }

            return name.Substring(0, cut);
        }

        private static SiteSpec Moved(SiteSpec template, int number, double dLat, double dLon)
        {
            var copy = new SiteSpec
            {
                Name = template.Name + "_" + number,
                DisplayName = template.DisplayName,
                IsNamed = true,
                Network = template.Network,
                UnderRelief = false,
            };

            foreach (NodeSpec node in template.Nodes)
            {
                NodeSpec n = node.Clone();
                n.Lat = Math.Max(-89.5, Math.Min(89.5, n.Lat + dLat));
                n.Lon = n.Lon + dLon;
                // Sealed: nothing opens it to the surface.
                n.SkylightRadius = 0;
                n.Ramp = false;
                n.Cenote = false;
                if (n.Feature == NodeFeature.Skylight || n.Feature == NodeFeature.Portal)
                {
                    n.Feature = NodeFeature.None;
                }

                copy.Nodes.Add(n);
            }

            foreach (EdgeSpec edge in template.Edges)
            {
                copy.Edges.Add(edge.Clone());
            }

            return copy;
        }

        private static bool Touches(SiteSpec copy, IReadOnlyList<SiteSpec> taken, double bodyRadius)
        {
            foreach (NodeSpec a in copy.Nodes)
            {
                Vec3d da = BodyFrame.Direction(a.Lat, a.Lon);
                foreach (SiteSpec other in taken)
                {
                    foreach (NodeSpec b in other.Nodes)
                    {
                        double keep = (KeepOut + 0.5 * (a.Width + b.Width)) / bodyRadius;
                        if (Vec3d.Dot(da, BodyFrame.Direction(b.Lat, b.Lon)) > Math.Cos(keep))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
