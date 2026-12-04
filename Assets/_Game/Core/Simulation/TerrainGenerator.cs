namespace Game.Core.Simulation
{
    /// <summary>Builds a starting TerrainMap from the simulation's seeded RNG, in one of several styles.</summary>
    /// <remarks>
    /// Every style is a sum of simple integer-maths layers (random control points blended with smoothstep,
    /// plus fixed shapes), so each is deterministic on every machine. Heights are clamped so tanks always
    /// have room above them and ground below them.
    /// </remarks>
    public static class TerrainGenerator
    {
        /// <summary>Styles that Random chooses from. Flat is left out: it's for deliberate use, not surprise.</summary>
        private static readonly TerrainStyle[] RandomPool =
        {
            TerrainStyle.Hills, TerrainStyle.Highlands, TerrainStyle.Canyon,
            TerrainStyle.Mesas, TerrainStyle.Dunes, TerrainStyle.Ridge,
        };

        public static TerrainStyle PickRandomStyle(DeterministicRng rng) => RandomPool[rng.NextInt(0, RandomPool.Length)];

        /// <summary>Resolves Random to a concrete style (drawing from <paramref name="rng"/>); others pass through.</summary>
        public static TerrainStyle Resolve(TerrainStyle style, DeterministicRng rng) =>
            style == TerrainStyle.Random ? PickRandomStyle(rng) : style;

        public static TerrainMap Generate(
            DeterministicRng rng, int columns, Fix64 columnWidth, Fix64 maxHeight, TerrainStyle style)
        {
            style = Resolve(style, rng);
            var heights = new Fix64[columns];
            Fix64 Fraction(int numerator, int denominator) => maxHeight * Fix64.FromRatio(numerator, denominator);

            switch (style)
            {
                case TerrainStyle.Flat:
                    for (int i = 0; i < columns; i++) heights[i] = Fraction(3, 10);
                    break;

                case TerrainStyle.Highlands:
                {
                    Fix64[] peaks = RandomPoints(rng, columns, 128, Fraction(8, 25));
                    Fix64[] bumps = RandomPoints(rng, columns, 24, Fraction(1, 30));
                    for (int i = 0; i < columns; i++)
                        heights[i] = Fraction(7, 20) + Sample(peaks, i, 128) + Sample(bumps, i, 24);
                    break;
                }

                case TerrainStyle.Canyon:
                {
                    Fix64[] bumps = RandomPoints(rng, columns, 32, Fraction(1, 25));
                    for (int i = 0; i < columns; i++)
                    {
                        // 0 at the centre, 1 at the edges, eased so the canyon walls are steep in the middle.
                        Fix64 fromCentre = Fix64.Abs(Fix64.FromRatio(2 * i - columns, columns));
                        heights[i] = Fraction(3, 20) + Fraction(9, 20) * Smooth(fromCentre) + Sample(bumps, i, 32);
                    }

                    break;
                }

                case TerrainStyle.Mesas:
                {
                    Fix64[] shape = RandomPoints(rng, columns, 80, Fraction(1, 5));
                    Fix64 step = Fraction(2, 25);
                    for (int i = 0; i < columns; i++)
                    {
                        // Round each height down to a whole terrace, which turns slopes into cliffs.
                        Fix64 raw = Fraction(7, 20) + Sample(shape, i, 80);
                        heights[i] = step * (raw / step).FloorToInt();
                    }

                    break;
                }

                case TerrainStyle.Dunes:
                {
                    Fix64[] dunes = RandomPoints(rng, columns, 40, Fraction(2, 25));
                    Fix64[] ripples = RandomPoints(rng, columns, 12, Fraction(1, 100));
                    for (int i = 0; i < columns; i++)
                        heights[i] = Fraction(1, 5) + Sample(dunes, i, 40) + Sample(ripples, i, 12);
                    break;
                }

                case TerrainStyle.Ridge:
                {
                    Fix64[] bumps = RandomPoints(rng, columns, 48, Fraction(1, 20));
                    for (int i = 0; i < columns; i++)
                    {
                        // A smooth bell in the middle third, rising to just over half the sky.
                        Fix64 fromCentre = Fix64.Abs(Fix64.FromRatio(2 * i - columns, columns));
                        Fix64 bell = Smooth(Fix64.Max(Fix64.Zero, Fix64.One - fromCentre * 3));
                        heights[i] = Fraction(1, 4) + Fraction(2, 5) * bell + Sample(bumps, i, 48);
                    }

                    break;
                }

                default: // Hills
                {
                    Fix64[] hills = RandomPoints(rng, columns, 96, Fraction(1, 5));
                    Fix64[] bumps = RandomPoints(rng, columns, 24, Fraction(1, 40));
                    for (int i = 0; i < columns; i++)
                        heights[i] = Fraction(3, 10) + Sample(hills, i, 96) + Sample(bumps, i, 24);
                    break;
                }
            }

            for (int i = 0; i < columns; i++) heights[i] = Fix64.Clamp(heights[i], maxHeight / 10, Fraction(4, 5));
            return new TerrainMap(heights, columnWidth, maxHeight);
        }

        private static Fix64 Smooth(Fix64 t) => t * t * (3 - 2 * t);

        private static Fix64[] RandomPoints(DeterministicRng rng, int columns, int spacing, Fix64 amplitude)
        {
            var points = new Fix64[columns / spacing + 2];
            for (int i = 0; i < points.Length; i++) points[i] = rng.NextFix64(-amplitude, amplitude);
            return points;
        }

        private static Fix64 Sample(Fix64[] points, int column, int spacing)
        {
            int index = column / spacing;
            Fix64 t = Fix64.FromRatio(column % spacing, spacing);
            return points[index] + (points[index + 1] - points[index]) * Smooth(t);
        }
    }
}
