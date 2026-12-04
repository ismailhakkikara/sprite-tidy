using System;
using System.Collections.Generic;
using System.Linq;

namespace IsmailHakkiKara.SpriteTidy.Core
{
    /// <summary>
    /// Scales a set of objects with one shared scale, so no object grows or shrinks against the others, or with Fill
    /// each one on its own so it fills its cell, and places each one in a cell. Objects are either pinned one by one at
    /// the pivot, or, for the frames of an animation, lined up on their base first and then placed as one block, so no
    /// frame moves against the others.
    /// </summary>
    sealed class SpriteLayout
    {
        // The base of an object is this share of its height (or width) at the pivot side. For the frames of a sheet
        // it is this share of the shortest frame, so the base is equally thick in every frame. It must be thick enough
        // to reach past feet and corners to the body: a slanted chest's lowest rows show only one of its feet.
        const double BaseShare = 0.15;

        // Pixels at least this opaque count when finding the base.
        const int SolidAlpha = 128;

        // Sideways, the frames of a sheet are lined up on their bulk, the body, rather than the middle of their base: a
        // sword, a slash or a shadow that reaches the base moves its middle, and the body would jump. Each frame is moved
        // to where its solid columns best match those of the other frames, at most this share of the widest frame away
        // from its base middle, in this many rounds.
        const double BulkReach = 0.25;
        const int BulkRounds = 4;

        // With Fill, an object whose shape is close to that of its cell is stretched by up to this share to fill the
        // cell. One whose shape is further off keeps it: that is another kind of thing, not a variant drawn a bit off.
        const double MaxStretch = 0.10;

        readonly List<ImagePart> parts;
        readonly int cellWidth;
        readonly int cellHeight;

        // Empty pixels kept free inside each cell edge.
        readonly int margin;

        // Where the pivot is: column -1 left, 0 center, 1 right; row -1 bottom, 0 center, 1 top.
        readonly int column;
        readonly int row;

        readonly List<RgbaImage> scaled = new List<RgbaImage>();

        // The pinned point of each scaled object, in its own pixels.
        readonly List<(double x, double y)> pins = new List<(double x, double y)>();

        // Where the pinned points go inside a cell, and the sprite pivot inside a cell, in pixels.
        readonly (double x, double y) cellPin;
        readonly (double x, double y) spritePivot;

        // How much of a cell, margins left out, the objects need along each axis at scale 1.
        readonly (double x, double y) reach;

        /// <param name="lineUp">
        /// For the frames of an animation: the part of every frame that is kept in the same place. The frames are
        /// lined up on it, and the whole animation is placed in the cell as the pivot says. Null to place every
        /// object at the pivot on its own.
        /// </param>
        /// <param name="fill">
        /// Without <paramref name="lineUp"/>: scale each object on its own so it fills its cell, instead of all of them
        /// with one scale.
        /// </param>
        public SpriteLayout(List<ImagePart> parts, int cellWidth, int cellHeight, int margin, Pivot pivot, LineUp? lineUp, bool fill = false)
        {
            this.parts = parts;
            this.cellWidth = cellWidth;
            this.cellHeight = cellHeight;
            this.margin = margin;
            column = (int)pivot % 3 - 1;
            row = 1 - (int)pivot / 3;

            List<(double x, double y)> sourcePins;
            List<(double x, double y)> scales;
            if (lineUp.HasValue)
            {
                sourcePins = LineUpPoints(lineUp.Value);

                // Seen from the line-up point, the frames together reach this far in each direction.
                // Scale and place that block as a whole.
                double left = sourcePins.Max(p => p.x);
                double right = parts.Select((p, i) => p.Image.Width - sourcePins[i].x).Max();
                double below = sourcePins.Max(p => p.y);
                double above = parts.Select((p, i) => p.Image.Height - sourcePins[i].y).Max();
                reach = (left + right, below + above);
                double scale = ScaleToFill();
                scales = parts.Select(_ => (scale, scale)).ToList();

                double blockWidth = reach.x * scale, blockHeight = reach.y * scale;
                double blockX = column < 0 ? margin : column > 0 ? cellWidth - margin - blockWidth : (cellWidth - blockWidth) / 2;
                double blockY = row < 0 ? margin : row > 0 ? cellHeight - margin - blockHeight : (cellHeight - blockHeight) / 2;
                cellPin = (blockX + left * scale, blockY + below * scale);
                spritePivot = (blockX + (column + 1) / 2.0 * blockWidth, blockY + (row + 1) / 2.0 * blockHeight);
            }
            else
            {
                sourcePins = parts.Select(p => PinPoint(p.Image)).ToList();
                var reaches = parts.Select((p, i) => (x: Reach(column, sourcePins[i].x, p.Image.Width - sourcePins[i].x),
                                                      y: Reach(row, sourcePins[i].y, p.Image.Height - sourcePins[i].y))).ToList();
                reach = (reaches.Max(r => r.x), reaches.Max(r => r.y));
                double scale = ScaleToFill();
                scales = fill ? reaches.Select(FillScale).ToList() : parts.Select(_ => (scale, scale)).ToList();
                cellPin = PivotInCell();
                spritePivot = cellPin;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                var image = parts[i].Image;
                int width = Math.Max(1, (int)Math.Round(image.Width * scales[i].x));
                int height = Math.Max(1, (int)Math.Round(image.Height * scales[i].y));
                scaled.Add(Resampler.Resize(image, width, height));
                pins.Add((sourcePins[i].x * width / image.Width, sourcePins[i].y * height / image.Height));
            }
        }

        /// <summary>
        /// The cell that keeps the longer side of this one and shrinks the other side until only the margin is left
        /// around the objects.
        /// </summary>
        public (int width, int height) FittedCell()
        {
            double scale = (Math.Max(cellWidth, cellHeight) - 2.0 * margin) / Math.Max(reach.x, reach.y);
            return (FittedSide(reach.x * scale), FittedSide(reach.y * scale));
        }

        // Rounded up so the objects still fit, but not for the tiny error of a length that is already whole.
        // At least 2 pixels of room, so the margin still fits in the new cell.
        int FittedSide(double length) => Math.Max(2, (int)Math.Ceiling(length - 0.001)) + 2 * margin;

        /// <summary>The object on its own canvas, the size of one cell.</summary>
        public OutputImage Cell(int index)
        {
            var canvas = new RgbaImage(cellWidth, cellHeight);
            Draw(canvas, index, 0, 0);
            return new OutputImage(canvas, new[] { CellSprite(0, 0) });
        }

        /// <summary>All objects in a grid of equal cells, keeping the rows of the source image.</summary>
        public OutputImage Sheet()
        {
            int rows = parts.Max(p => p.Row) + 1;
            var countInRow = new int[rows];
            foreach (var part in parts) countInRow[part.Row]++;

            var sheet = new RgbaImage(countInRow.Max() * cellWidth, rows * cellHeight);
            var sprites = new List<SpriteArea>();
            var nextColumn = new int[rows];
            for (int i = 0; i < parts.Count; i++)
            {
                int r = parts[i].Row;
                int x = nextColumn[r]++ * cellWidth;
                int y = (rows - 1 - r) * cellHeight; // row 0 is the top row, but texture y counts from the bottom
                Draw(sheet, i, x, y);
                sprites.Add(CellSprite(x, y));
            }

            return new OutputImage(sheet, sprites);
        }

        void Draw(RgbaImage target, int index, int cellX, int cellY)
        {
            var image = scaled[index];
            int x = cellX + (int)Math.Round(cellPin.x - pins[index].x);
            int y = cellY + (int)Math.Round(cellPin.y - pins[index].y);

            // Rounding can push an object a pixel past its cell when the margin is 0; keep it inside.
            x = Math.Max(cellX, Math.Min(x, cellX + cellWidth - image.Width));
            y = Math.Max(cellY, Math.Min(y, cellY + cellHeight - image.Height));
            target.Blit(image, x, y);
        }

        SpriteArea CellSprite(int x, int y)
        {
            return new SpriteArea(new PixelRect(x, y, cellWidth, cellHeight), (float)(spritePivot.x / cellWidth), (float)(spritePivot.y / cellHeight));
        }

        /// <summary>Where the pivot is inside a cell, in pixels.</summary>
        (double x, double y) PivotInCell()
        {
            double x = column < 0 ? margin : column > 0 ? cellWidth - margin : cellWidth / 2.0;
            double y = row < 0 ? margin : row > 0 ? cellHeight - margin : cellHeight / 2.0;
            return (x, y);
        }

        /// <summary>
        /// The point of an object that is pinned at the pivot. Corners and sides use the object's bounds. For Top and
        /// Bottom, the left-right position is the middle of the object's base (its top or bottom rows); Left and Right
        /// work the same way up and down. So a chest with sparkles on one side still stands in the same place.
        /// </summary>
        (double x, double y) PinPoint(RgbaImage image)
        {
            int rows = BandFor(image.Height), columns = BandFor(image.Width);
            double x = column < 0 ? 0
                : column > 0 ? image.Width
                : row != 0 ? BaseMiddle(image, alongRows: true, atStart: row < 0, rows)
                : image.Width / 2.0;
            double y = row < 0 ? 0
                : row > 0 ? image.Height
                : column != 0 ? BaseMiddle(image, alongRows: false, atStart: column < 0, columns)
                : image.Height / 2.0;
            return (x, y);
        }

        /// <summary>
        /// The point of every frame that is kept in the same place. Bottom and Top use the bottom or top of the frame,
        /// and sideways its bulk, starting from the middle of its bottom or top rows, with the same number of rows for
        /// every frame. Center uses the middle of its bounds.
        /// </summary>
        List<(double x, double y)> LineUpPoints(LineUp lineUp)
        {
            if (lineUp == LineUp.Center) return parts.Select(p => (p.Image.Width / 2.0, p.Image.Height / 2.0)).ToList();

            int rows = BandFor(parts.Min(p => p.Image.Height));
            bool bottom = lineUp == LineUp.Bottom;
            var middles = parts.Select(p => BaseMiddle(p.Image, alongRows: true, atStart: bottom, rows)).ToList();
            var xs = parts.Count > 1 ? LineUpBulk(middles) : middles;
            return parts.Select((p, i) => (xs[i], bottom ? 0.0 : (double)p.Image.Height)).ToList();
        }

        /// <summary>
        /// Moves each frame sideways from <paramref name="start"/>, a point in each frame, to where its solid columns
        /// best match those of all other frames, and returns the moved points: one line in every frame, through its bulk.
        /// </summary>
        List<double> LineUpBulk(List<double> start)
        {
            int n = parts.Count;
            var columns = parts.Select(p => SolidColumns(p.Image)).ToList();

            // Column x of frame i lies at x + offset[i] on a line shared by all frames, the start points at 0.
            var first = start.Select(x => -(int)Math.Round(x)).ToArray();
            var offset = (int[])first.Clone();
            int reach = Math.Max(1, (int)(parts.Max(p => p.Image.Width) * BulkReach));
            int from = first.Min() - reach;
            var all = new double[first.Select((o, i) => o + columns[i].Length).Max() + reach - from];

            void Add(int i, int sign)
            {
                for (int x = 0; x < columns[i].Length; x++) all[x + offset[i] - from] += sign * columns[i][x];
            }

            double Match(int i, int o)
            {
                double sum = 0;
                for (int x = 0; x < columns[i].Length; x++) sum += all[x + o - from] * columns[i][x];
                return sum;
            }

            for (int i = 0; i < n; i++) Add(i, 1);
            for (int round = 0; round < BulkRounds; round++)
            {
                for (int i = 0; i < n; i++)
                {
                    // Against the other frames only, and on a tie the place nearest the start.
                    Add(i, -1);
                    int best = first[i];
                    double bestMatch = Match(i, best);
                    for (int d = 1; d <= reach; d++)
                    {
                        foreach (int o in new[] { first[i] - d, first[i] + d })
                        {
                            double match = Match(i, o);
                            if (match <= bestMatch) continue;
                            bestMatch = match;
                            best = o;
                        }
                    }

                    offset[i] = best;
                    Add(i, 1);
                }
            }

            return offset.Select(o => (double)-o).ToList();
        }

        /// <summary>How many solid pixels each column of an image has.</summary>
        static int[] SolidColumns(RgbaImage image)
        {
            var count = new int[image.Width];
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image[x, y].A >= SolidAlpha) count[x]++;
            return count;
        }

        static int BandFor(int length) => Math.Max(1, (int)Math.Round(length * BaseShare));

        /// <summary>
        /// The middle of the solid pixels in the base of an object, <paramref name="band"/> pixels thick: its bottom
        /// or top rows when <paramref name="alongRows"/>, otherwise its left or right columns.
        /// </summary>
        static double BaseMiddle(RgbaImage image, bool alongRows, bool atStart, int band)
        {
            int depth = alongRows ? image.Height : image.Width;
            int across = alongRows ? image.Width : image.Height;
            band = Math.Min(band, depth);
            int from = atStart ? 0 : depth - band;

            int first = int.MaxValue, last = -1;
            for (int d = from; d < from + band; d++)
            for (int a = 0; a < across; a++)
            {
                var p = alongRows ? image[a, d] : image[d, a];
                if (p.A < SolidAlpha) continue;
                if (a < first) first = a;
                if (a > last) last = a;
            }

            return last < 0 ? across / 2.0 : (first + last + 1) / 2.0;
        }

        /// <summary>The largest scale at which all objects fit inside the cell.</summary>
        double ScaleToFill() => Math.Min((cellWidth - 2.0 * margin) / reach.x, (cellHeight - 2.0 * margin) / reach.y);

        /// <summary>
        /// With Fill: the scale along each axis at which an object that needs this much of a cell at scale 1 fills the
        /// cell up to the margin. When the two differ by more than <see cref="MaxStretch"/>, the smaller one for both,
        /// so the object keeps its shape.
        /// </summary>
        (double x, double y) FillScale((double x, double y) objectReach)
        {
            double x = (cellWidth - 2.0 * margin) / objectReach.x;
            double y = (cellHeight - 2.0 * margin) / objectReach.y;
            double even = Math.Min(x, y);
            return Math.Max(x, y) <= even * (1 + MaxStretch) ? (x, y) : (even, even);
        }

        /// <summary>
        /// Along one axis: how much of a cell an object needs at scale 1 when it reaches <paramref name="before"/>
        /// pixels before its pin and <paramref name="after"/> pixels after it. A pin in the middle of the cell has
        /// the same room on both sides, so the longer reach counts twice.
        /// </summary>
        static double Reach(int side, double before, double after)
        {
            if (side < 0) return after;
            if (side > 0) return before;
            return 2 * Math.Max(before, after);
        }
    }
}
