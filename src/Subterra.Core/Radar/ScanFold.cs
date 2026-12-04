namespace Subterra.Core.Radar
{
    /// <summary>
    /// Folds a <see cref="CoverageGrid"/> (quarter degrees) into SCANsat's 1-degree coverage grid ([longitude, latitude],
    /// 360 x 180, longitude -180 and latitude -90 at index 0, a bit per scan type), for the SCANsat bridge. A degree is
    /// covered once any of its 16 cells was scanned. Bits are only ever added.
    /// </summary>
    public static class ScanFold
    {
        public const int Width = 360, Height = 180;

        private const int PerDegree = 4;

        /// <summary>Sets <paramref name="types"/> on every degree of <paramref name="coverage"/> with a scanned cell; returns the degrees that gained a bit.</summary>
        public static int Fold(CoverageGrid grid, short[,] coverage, short types)
        {
            int gained = 0;
            for (int lat = 0; lat < Height; lat++)
            {
                for (int lon = 0; lon < Width; lon++)
                {
                    if ((coverage[lon, lat] & types) == types || !Scanned(grid, lat, lon))
                    {
                        continue;
                    }

                    coverage[lon, lat] |= types;
                    gained++;
                }
            }

            return gained;
        }

        /// <summary>
        /// The other way (SCANsat's scanners as Subterra instruments): every degree of <paramref name="coverage"/> that has any
        /// of <paramref name="types"/> raises its 16 quarter-degree cells of <paramref name="grid"/> to <paramref name="code"/>.
        /// Returns the degrees that raised something; Version goes up once per such degree.
        /// </summary>
        public static int Unfold(short[,] coverage, short types, CoverageGrid grid, byte code) => Unfold(coverage, null, types, grid, code);

        /// <summary>
        /// The same for the degrees that gained one of <paramref name="types"/> since <paramref name="before"/> (an earlier copy
        /// of the coverage, or null: every degree).
        /// </summary>
        public static int Unfold(short[,] coverage, short[,] before, short types, CoverageGrid grid, byte code)
        {
            int gained = 0;
            for (int lat = 0; lat < Height; lat++)
            {
                for (int lon = 0; lon < Width; lon++)
                {
                    if ((coverage[lon, lat] & types) != 0 && (before == null || (before[lon, lat] & types) == 0) && grid.RaiseBlock(lat * PerDegree, lon * PerDegree, PerDegree, PerDegree, code))
                    {
                        gained++;
                    }
                }
            }

            return gained;
        }

        /// <summary>Whether any quarter-degree cell inside the degree (latitude index, longitude index) was scanned.</summary>
        public static bool Scanned(CoverageGrid grid, int lat, int lon)
        {
            int row0 = lat * PerDegree, col0 = lon * PerDegree;
            for (int r = row0; r < row0 + PerDegree; r++)
            {
                if (grid.SumRow(r, col0, col0 + PerDegree - 1) > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
