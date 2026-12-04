using System;

namespace Game.Core.Simulation
{
    /// <summary>
    /// Destructible ground stored as one height per narrow column (a heightmap).
    /// </summary>
    /// <remarks>
    /// Why a heightmap: it is small, cheap to collide against and trivially deterministic. It cannot hold
    /// caves or overhangs; when a blast cuts under a column, the earth above simply drops, which suits the
    /// genre. If overhangs are wanted later, this class is the only one that has to change.
    /// </remarks>
    public sealed class TerrainMap
    {
        private readonly Fix64[] _heights;

        public TerrainMap(Fix64[] heights, Fix64 columnWidth, Fix64 maxHeight)
        {
            if (heights == null || heights.Length < 2) throw new ArgumentException("Need at least 2 columns.");
            if (columnWidth <= Fix64.Zero) throw new ArgumentException("columnWidth must be positive.");

            _heights = (Fix64[])heights.Clone();
            ColumnWidth = columnWidth;
            MaxHeight = maxHeight;
            Width = columnWidth * heights.Length;
        }

        public int ColumnCount => _heights.Length;

        public Fix64 ColumnWidth { get; }

        public Fix64 Width { get; }

        /// <summary>Top of the playfield. Mounds can't build above it.</summary>
        public Fix64 MaxHeight { get; }

        /// <summary>Goes up by one on every change, so Presentation knows when to redraw.</summary>
        public int Version { get; private set; }

        public Fix64 GetColumnHeight(int column) => _heights[column];

        public int ColumnAt(Fix64 x)
        {
            int column = (x / ColumnWidth).FloorToInt();
            return Math.Max(0, Math.Min(_heights.Length - 1, column));
        }

        /// <summary>Ground height under x. Positions off the map use the edge column.</summary>
        public Fix64 HeightAt(Fix64 x) => _heights[ColumnAt(x)];

        public bool IsInsideX(Fix64 x) => x >= Fix64.Zero && x < Width;

        /// <summary>Removes a disc of earth. Anything above the disc falls down to fill the gap.</summary>
        public void Carve(FixVector2 centre, Fix64 radius)
        {
            ForEachColumnInDisc(centre, radius, (column, halfChord) =>
            {
                Fix64 bottom = centre.Y - halfChord;
                Fix64 top = centre.Y + halfChord;
                Fix64 height = _heights[column];

                if (height <= bottom) return;

                // Earth inside the disc is gone; earth above the disc keeps its thickness and drops onto the
                // remaining floor.
                Fix64 removed = Fix64.Min(height, top) - bottom;
                _heights[column] = Fix64.Max(Fix64.Zero, height - removed);
            });
            Version++;
        }

        /// <summary>Adds a dome of earth: each column under the disc rises to at least the disc's top edge.</summary>
        public void Raise(FixVector2 centre, Fix64 radius)
        {
            ForEachColumnInDisc(centre, radius, (column, halfChord) =>
            {
                Fix64 top = Fix64.Min(MaxHeight, centre.Y + halfChord);
                if (_heights[column] < top) _heights[column] = top;
            });
            Version++;
        }

        /// <summary>Levels the columns under [centreX - halfWidth, centreX + halfWidth] to the given height.</summary>
        public void Flatten(Fix64 centreX, Fix64 halfWidth, Fix64 height)
        {
            int first = ColumnAt(centreX - halfWidth);
            int last = ColumnAt(centreX + halfWidth);
            for (int column = first; column <= last; column++) _heights[column] = height;
            Version++;
        }

        /// <summary>Approximate surface normal at x, from the slope of the neighbouring columns.</summary>
        public FixVector2 NormalAt(Fix64 x)
        {
            int column = ColumnAt(x);
            int left = Math.Max(0, column - 2);
            int right = Math.Min(_heights.Length - 1, column + 2);
            Fix64 rise = _heights[right] - _heights[left];
            Fix64 run = ColumnWidth * (right - left);
            return new FixVector2(-rise, run).Normalized;
        }

        private void ForEachColumnInDisc(FixVector2 centre, Fix64 radius, Action<int, Fix64> visit)
        {
            int first = ColumnAt(centre.X - radius);
            int last = ColumnAt(centre.X + radius);
            Fix64 radiusSquared = radius * radius;

            for (int column = first; column <= last; column++)
            {
                // Use the column's centre so a disc affects columns symmetrically on both sides.
                Fix64 columnX = ColumnWidth * column + ColumnWidth / 2;
                Fix64 dx = columnX - centre.X;
                Fix64 remainder = radiusSquared - dx * dx;
                if (remainder <= Fix64.Zero) continue;

                visit(column, Fix64.Sqrt(remainder));
            }
        }
    }
}
