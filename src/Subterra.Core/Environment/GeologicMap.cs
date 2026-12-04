using System;
using System.Collections.Generic;
using Subterra.Core.Geo;
using Subterra.Core.Model;
using Subterra.Core.Numerics;

namespace Subterra.Core.Environment
{
    /// <summary>A block of other rock that comes up to the ground (the breccia under a fresh crater): where a geologic map shows it.</summary>
    public sealed class ExposedBlock
    {
        public ExposedBlock(double lat, double lon, double radius, double bodyRadius, LayerSpec layer)
        {
            Lat = lat;
            Lon = lon;
            Radius = radius;
            Layer = layer;
            Direction = BodyFrame.Direction(lat, lon);
            CosReach = bodyRadius > 0 ? Math.Cos(Math.Min(Math.PI, radius / bodyRadius)) : 1;
        }

        public double Lat { get; }

        public double Lon { get; }

        /// <summary>Radius (m) of the patch it makes on the ground.</summary>
        public double Radius { get; }

        public LayerSpec Layer { get; }

        /// <summary>Its centre's direction from the body's centre.</summary>
        public Vec3d Direction { get; }

        /// <summary>The cosine of the angle its patch spans from its centre.</summary>
        public double CosReach { get; }
    }

    /// <summary>Where a rock shows on a geologic map, cell by cell: <see cref="Cells"/> holds 0 (nothing) or 1 + its index in <see cref="Rocks"/>.</summary>
    public sealed class UnitRaster
    {
        public UnitRaster(int width, int height)
        {
            Width = width;
            Height = height;
            Cells = new byte[width * height];
        }

        public int Width { get; }

        public int Height { get; }

        /// <summary>Rows from south to north, columns from longitude -180 eastwards (<see cref="Radar.OverlayPainter"/>'s layout).</summary>
        public byte[] Cells { get; }

        public List<LayerSpec> Rocks { get; } = new List<LayerSpec>();

        /// <summary>Each rock's age and kind of unit, in the order of <see cref="Rocks"/>.</summary>
        public List<LayerAge> Ages { get; } = new List<LayerAge>();

        /// <summary>Cells each rock covers (the legend lists the rocks by area).</summary>
        public List<int> Counts { get; } = new List<int>();
    }

    /// <summary>
    /// The geologic map (Lucas: "un mapa geológico" in SCANsat; "deberías hacerlo"). At each place it shows the rock under the
    /// loose cover (regolith and dust, unit <c>Surface</c>, are set aside where there is rock under them, as on a real
    /// geologic map), or the block that comes up to the ground there (the breccia of a fresh crater, which AsteroidalDetail
    /// gives). Two ways to read it: the rock's age, as SCANsat's <c>SubterraRockAge</c> layer (one colour scale from young
    /// to old), and the kind of unit, as the colours of Subterra's own map layer, with a key. [Claude, revisar]
    /// </summary>
    public static class GeologicMap
    {
        /// <summary>Depth (m) under the ground at which a block counts as showing at the surface.</summary>
        public const double ProbeDepth = 2;

        /// <summary>SCANsat reads a resource's abundance as a percentage: the age layer gives the age in hundreds of millions of years (3.9 Gyr reads 39%).</summary>
        public const double MyrPerPercent = 100;

        /// <summary>The least share the age layer gives a place with rock (SCANsat's low-resolution map leaves a 0 blank): 0.001%.</summary>
        public const double LeastShare = 1e-5;

        /// <summary>What the oldest rock reads (the system's age): the top of the age layer's scale.</summary>
        public static double MaxPercent => GeologicTime.SystemMyr / MyrPerPercent;

        /// <summary>Loose cover: a map shows the rock under it.</summary>
        public static bool IsCover(string unit) => unit == "Surface";

        /// <summary>The rock a map shows for a column of <paramref name="biome"/>: its first layer that is not loose cover, else its top one; null without layers.</summary>
        public static LayerSpec ColumnRock(Strata strata, string body, string biome)
        {
            if (strata == null)
            {
                return null;
            }

            IReadOnlyList<LayerSpan> spans = strata.Spans(biome);
            foreach (LayerSpan span in spans)
            {
                if (span.Layer != null && !IsCover(GeologicTime.AgeOf(span.Layer, body).Unit))
                {
                    return span.Layer;
                }
            }

            return spans.Count > 0 ? spans[0].Layer : null;
        }

        /// <summary>
        /// The blocks of <paramref name="strata"/> that come up to the ground (within <see cref="ProbeDepth"/> of it), with
        /// the patch each makes there. <paramref name="groundRadius"/> gives the ground's distance from the body's centre (m)
        /// at a latitude and longitude. In the strata's order: the first one holding a place wins.
        /// </summary>
        public static List<ExposedBlock> Exposed(Strata strata, Func<double, double, double> groundRadius)
        {
            var list = new List<ExposedBlock>();
            if (strata == null || groundRadius == null || !(strata.BodyRadius > 0))
            {
                return list;
            }

            double radius = strata.BodyRadius;
            foreach (InclusionSpec block in strata.Inclusions)
            {
                if (block?.Layer == null || !(block.Radius > 0))
                {
                    continue;
                }

                double ground = groundRadius(block.Lat, block.Lon);
                if (!(ground > 0))
                {
                    continue;
                }

                // Its centre's height over the level looked at (negative: under it); the patch is the sphere's cut there.
                double offset = (radius - block.Depth) - (ground - ProbeDepth);
                if (Math.Abs(offset) >= block.Radius)
                {
                    continue;
                }

                list.Add(new ExposedBlock(block.Lat, block.Lon, Math.Sqrt(block.Radius * block.Radius - offset * offset), radius, block.Layer));
            }

            return list;
        }

        /// <summary>The block of <paramref name="exposed"/> showing at a place, or null.</summary>
        public static ExposedBlock BlockAt(IReadOnlyList<ExposedBlock> exposed, double lat, double lon)
        {
            if (exposed == null || exposed.Count == 0)
            {
                return null;
            }

            Vec3d here = BodyFrame.Direction(lat, lon);
            foreach (ExposedBlock block in exposed)
            {
                if (Vec3d.Dot(here, block.Direction) >= block.CosReach)
                {
                    return block;
                }
            }

            return null;
        }

        /// <summary>The rock a map shows at a place: a block's that comes up there, else its column's.</summary>
        public static LayerSpec RockAt(Strata strata, IReadOnlyList<ExposedBlock> exposed, string body, string biome, double lat, double lon) =>
            BlockAt(exposed, lat, lon)?.Layer ?? ColumnRock(strata, body, biome);

        /// <summary>The age layer's value (percent) for a rock of <paramref name="age"/>: its mean age in hundreds of millions of years.</summary>
        public static double AgePercent(LayerAge age) => Math.Max(0, 0.5 * (age.OldMyr + age.YoungMyr)) / MyrPerPercent;

        /// <summary>The age layer's abundance (a share, as KSP's resource map gives it): at least <see cref="LeastShare"/>.</summary>
        public static double AgeShare(LayerAge age) => Math.Max(LeastShare, AgePercent(age) / 100);

        /// <summary>
        /// The map of rocks of a body, <paramref name="width"/> x <paramref name="height"/> cells, each cell the rock at its
        /// centre (a block smaller than a cell still marks the cell under its centre). <paramref name="biomeAt"/> gives the
        /// biome at a latitude and longitude (degrees); it is asked once per cell. Pure: workers may call it.
        /// </summary>
        public static UnitRaster Build(int width, int height, Func<double, double, string> biomeAt, Strata strata, string body,
            IReadOnlyList<ExposedBlock> exposed)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height));
            }

            var raster = new UnitRaster(width, height);
            if (strata == null)
            {
                return raster;
            }

            var byBiome = new Dictionary<string, byte>();
            var byRock = new Dictionary<LayerSpec, byte>();
            for (int y = 0; y < height; y++)
            {
                double lat = Radar.OverlayPainter.CenterLatitude(height, y);
                for (int x = 0; x < width; x++)
                {
                    double lon = Radar.OverlayPainter.CenterLongitude(width, x);
                    ExposedBlock block = BlockAt(exposed, lat, lon);
                    byte code;
                    if (block != null)
                    {
                        code = Code(raster, byRock, block.Layer, body);
                    }
                    else
                    {
                        string biome = biomeAt?.Invoke(lat, lon) ?? "";
                        if (!byBiome.TryGetValue(biome, out code))
                        {
                            code = Code(raster, byRock, ColumnRock(strata, body, biome), body);
                            byBiome[biome] = code;
                        }
                    }

                    Mark(raster, y * width + x, code);
                }
            }

            if (exposed != null)
            {
                foreach (ExposedBlock block in exposed)
                {
                    int cell = Radar.OverlayPainter.RowOf(height, block.Lat) * width + Radar.OverlayPainter.ColumnOf(width, block.Lon);
                    byte code = Code(raster, byRock, block.Layer, body);
                    if (raster.Cells[cell] != code)
                    {
                        Unmark(raster, cell);
                        Mark(raster, cell, code);
                    }
                }
            }

            return raster;
        }

        /// <summary>
        /// The map's picture (RGBA32, <see cref="Build"/>'s layout): each cell <paramref name="covered"/> says was surveyed
        /// in its unit's colour (<see cref="UnitColour"/>) at <paramref name="alpha"/>, the rest transparent.
        /// <paramref name="covered"/> null: every cell. <paramref name="shown"/>, if given (one per rock), gets the cells of each
        /// rock that were shown (the key lists only the rocks seen).
        /// </summary>
        public static byte[] Paint(UnitRaster raster, Func<double, double, bool> covered, byte alpha, int[] shown = null)
        {
            if (raster == null)
            {
                throw new ArgumentNullException(nameof(raster));
            }

            int w = raster.Width, h = raster.Height;
            var colours = new (byte r, byte g, byte b)[raster.Rocks.Count];
            for (int i = 0; i < colours.Length; i++)
            {
                colours[i] = UnitColour(raster.Ages[i].Unit);
            }

            var pixels = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                double lat = Radar.OverlayPainter.CenterLatitude(h, y);
                for (int x = 0; x < w; x++)
                {
                    int cell = y * w + x, p = cell * 4;
                    byte code = raster.Cells[cell];
                    (byte r, byte g, byte b) c = code > 0 ? colours[code - 1] : ((byte)128, (byte)128, (byte)128);
                    pixels[p] = c.r;
                    pixels[p + 1] = c.g;
                    pixels[p + 2] = c.b;
                    // Transparent cells keep their unit's colour, so texture filtering does not darken a unit's edge.
                    bool visible = code > 0 && (covered == null || covered(lat, Radar.OverlayPainter.CenterLongitude(w, x)));
                    pixels[p + 3] = visible ? alpha : (byte)0;
                    if (visible && shown != null && code - 1 < shown.Length)
                    {
                        shown[code - 1]++;
                    }
                }
            }

            return pixels;
        }

        /// <summary>
        /// The colour of a kind of unit on the map, loosely after the planetary geologic maps' customs: lavas red, ancient
        /// crust pale, basin breccias grey, ices blue, sediments yellow, fresh impacts orange. [Claude, revisar]
        /// </summary>
        public static (byte r, byte g, byte b) UnitColour(string unit)
        {
            switch (unit)
            {
                case "Primordial": return (150, 120, 200);
                case "Differentiation": return (110, 70, 50);
                case "AncientCrust": return (235, 225, 195);
                case "Bombardment": return (160, 150, 140);
                case "Volcanic": return (205, 60, 40);
                case "Sedimentary": return (230, 190, 90);
                case "Hydrated": return (60, 150, 115);
                case "Ice": return (120, 185, 240);
                case "Volatile": return (235, 245, 255);
                case "Surface": return (175, 150, 115);
                case "Impact": return (255, 140, 0);
                case "Active": return (255, 40, 120);
                default: return (128, 128, 128);
            }
        }

        private static byte Code(UnitRaster raster, Dictionary<LayerSpec, byte> byRock, LayerSpec rock, string body)
        {
            if (rock == null)
            {
                return 0;
            }

            if (byRock.TryGetValue(rock, out byte code))
            {
                return code;
            }

            if (raster.Rocks.Count >= byte.MaxValue)
            {
                // More than 255 rocks: the rest are left off the map (no world has nearly as many).
                return 0;
            }

            raster.Rocks.Add(rock);
            raster.Ages.Add(GeologicTime.AgeOf(rock, body));
            raster.Counts.Add(0);
            code = (byte)raster.Rocks.Count;
            byRock[rock] = code;
            return code;
        }

        private static void Mark(UnitRaster raster, int cell, byte code)
        {
            raster.Cells[cell] = code;
            if (code > 0)
            {
                raster.Counts[code - 1]++;
            }
        }

        private static void Unmark(UnitRaster raster, int cell)
        {
            byte code = raster.Cells[cell];
            if (code > 0)
            {
                raster.Counts[code - 1]--;
            }

            raster.Cells[cell] = 0;
        }
    }
}
