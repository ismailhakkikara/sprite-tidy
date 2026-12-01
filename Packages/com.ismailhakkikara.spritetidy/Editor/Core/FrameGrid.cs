using System;
using System.Collections.Generic;
using System.Linq;

namespace IsmailHakkiKara.SpriteTidy.Core
{
    /// <summary>The grid of equal cells the frames of a sprite sheet sit in.</summary>
    static class FrameGrid
    {
        // Pixels at least this opaque count when looking for the gaps between frames.
        const int SolidAlpha = 128;

        // Cells are at least this many pixels wide and tall, and there are at most this many along a side.
        const int MinCell = 16;
        const int MaxCells = 64;

        // Frames are not always exactly where an even grid puts them: the gap between two frames may be this share of
        // a cell away from the even line.
        const double GapReach = 0.1;

        /// <summary>
        /// Works out the columns and rows of a sprite sheet from the gaps between its frames: the most columns (and
        /// rows) of equal cells that have an empty line near every border between cells, and the middle of at least one
        /// object in every column (and row). 1 × 1 when the objects are not in such a grid.
        /// </summary>
        public static (int columns, int rows) Guess(RgbaImage image, IReadOnlyList<ImagePart> objects)
        {
            if (objects.Count < 2) return (1, 1);

            int w = image.Width, h = image.Height;
            var solidInColumn = new int[w];
            var solidInRow = new int[h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (image.Pixels[y * w + x].A < SolidAlpha) continue;
                solidInColumn[x]++;
                solidInRow[y]++;
            }

            var middles = objects.Select(o => Middle(o.SourceRect)).ToList();
            return (Most(solidInColumn, middles.Select(m => m.x).ToList()), Most(solidInRow, middles.Select(m => m.y).ToList()));
        }

        /// <summary>
        /// The cell the middle of this rectangle is in, numbered in reading order: from the top row down, and from left
        /// to right within a row.
        /// </summary>
        public static int CellOf(PixelRect rect, int width, int height, int columns, int rows)
        {
            var (x, y) = Middle(rect);

            // Rows count from the top of the image; image y counts from the bottom.
            int row = rows - 1 - CellOf(y, height, rows);
            return row * columns + CellOf(x, width, columns);
        }

        /// <summary>Along one side: the most cells that fit the frames, or 1 when none do.</summary>
        static int Most(int[] solid, List<double> middles)
        {
            int most = Math.Min(MaxCells, Math.Min(middles.Count, solid.Length / MinCell));
            for (int count = most; count >= 2; count--)
                if (Fits(solid, middles, count)) return count;
            return 1;
        }

        /// <summary>
        /// Whether this many equal cells fit the frames along one side: near every border between two cells there is
        /// a line with nothing solid on it, and every cell has the middle of an object in it.
        /// </summary>
        static bool Fits(int[] solid, List<double> middles, int count)
        {
            int length = solid.Length;
            double cell = (double)length / count;
            int reach = (int)(cell * GapReach);
            for (int border = 1; border < count; border++)
            {
                int even = (int)Math.Round(border * cell);
                bool gap = false;
                for (int i = Math.Max(0, even - reach); i <= Math.Min(length - 1, even + reach) && !gap; i++) gap = solid[i] == 0;
                if (!gap) return false;
            }

            var used = new bool[count];
            foreach (double middle in middles) used[CellOf(middle, length, count)] = true;
            return used.All(u => u);
        }

        static (double x, double y) Middle(PixelRect rect) => (rect.X + rect.Width / 2.0, rect.Y + rect.Height / 2.0);

        static int CellOf(double position, int length, int count) => Math.Max(0, Math.Min(count - 1, (int)(position * count / length)));
    }
}
