using System;
using System.Collections.Generic;
using System.Linq;

namespace IsmailHakkiKara.SpriteTidy.Core
{
    /// <summary>Does the image show one object or several?</summary>
    public enum ImageMode
    {
        Single,
        Multiple,
    }

    /// <summary>How the objects of a <see cref="ImageMode.Multiple"/> image are saved.</summary>
    public enum OutputType
    {
        /// <summary>
        /// One texture with the objects in a grid of equal cells, in the same rows as the source. For animations: the
        /// frames are lined up (see <see cref="LineUp"/>), so they don't move, and the whole animation is placed at the pivot.
        /// </summary>
        Sheet,

        /// <summary>One file for each object. To pack them for performance, add them to a Unity Sprite Atlas.</summary>
        Separate,
    }

    /// <summary>How the objects of an image are scaled to their sprites.</summary>
    public enum Scaling
    {
        /// <summary>
        /// One scale for all objects of an image, so they keep their sizes against each other, like a small coin and a
        /// big chest. The biggest object fills its sprite.
        /// </summary>
        Same,

        /// <summary>
        /// Each object fills its sprite on its own, up to the margin. For variants of one thing, like a label or a
        /// button in several colors, that were drawn a bit different in size. An object whose shape is a bit different
        /// from the sprite's is stretched by up to 10% to fill it; one whose shape is further off keeps it and is
        /// placed at the pivot. The frames of a <see cref="OutputType.Sheet"/> are not lined up.
        /// </summary>
        Fill,
    }

    /// <summary>
    /// Which part of every frame of a <see cref="OutputType.Sheet"/> is kept in the same place. Not used with
    /// <see cref="Scaling.Fill"/>.
    /// </summary>
    public enum LineUp
    {
        /// <summary>The base, for things that stand on the ground.</summary>
        Bottom,

        /// <summary>The middle, for things that spin or grow from their middle.</summary>
        Center,

        /// <summary>The top, when effects appear below the object.</summary>
        Top,
    }

    /// <summary>Where the object sits inside its sprite. The sprite pivot is set to the same point.</summary>
    public enum Pivot
    {
        TopLeft,
        Top,
        TopRight,
        Left,
        Center,
        Right,
        BottomLeft,
        Bottom,
        BottomRight,
    }

    [Serializable]
    public sealed class FixSettings
    {
        public ImageMode Mode = ImageMode.Single;
        public OutputType Output = OutputType.Sheet;

        /// <summary>Width of each sprite, in pixels.</summary>
        public int Width = 512;

        /// <summary>Height of each sprite, in pixels.</summary>
        public int Height = 512;

        /// <summary>Empty pixels between the object and the edges of its sprite.</summary>
        public int Margin = 8;

        public Pivot Pivot = Pivot.Center;

        /// <summary>Only for <see cref="OutputType.Sheet"/> with <see cref="Scaling.Same"/>.</summary>
        public LineUp LineUp = LineUp.Bottom;

        public Scaling Scale = Scaling.Same;
    }

    /// <summary>The source image after background removal and alpha cleanup, and the objects found in it.</summary>
    public sealed class CleanImage
    {
        public CleanImage(BackgroundType background, RgbaImage image, IReadOnlyList<ImagePart> parts)
            : this(background, image, parts, Array.Empty<Rgba32>(), default, BackgroundRemover.DefaultTolerance)
        {
        }

        public CleanImage(BackgroundType background, RgbaImage image, IReadOnlyList<ImagePart> parts,
            IReadOnlyList<Rgba32> backgroundColors, Rgba32 backgroundAverage, int tolerance)
            : this(background, image, parts, backgroundColors, backgroundAverage, tolerance, AlphaCleanup.DefaultHaze)
        {
        }

        public CleanImage(BackgroundType background, RgbaImage image, IReadOnlyList<ImagePart> parts,
            IReadOnlyList<Rgba32> backgroundColors, Rgba32 backgroundAverage, int tolerance, int haze)
        {
            Background = background;
            Image = image;
            Parts = parts;
            BackgroundColors = backgroundColors;
            BackgroundAverage = backgroundAverage;
            Tolerance = tolerance;
            Haze = haze;
        }

        public BackgroundType Background { get; }

        public RgbaImage Image { get; }

        public IReadOnlyList<ImagePart> Parts { get; }

        /// <summary>The colors of the background: none when it was transparent, one plain color, or two checkerboard colors.</summary>
        public IReadOnlyList<Rgba32> BackgroundColors { get; }

        /// <summary>The average color of the pixels that were removed as background.</summary>
        public Rgba32 BackgroundAverage { get; }

        /// <summary>The tolerance the background was removed with.</summary>
        public int Tolerance { get; }

        /// <summary>The haze that was cleared: pixels with less alpha than this.</summary>
        public int Haze { get; }
    }

    /// <summary>One sprite inside an output image: its rectangle, and its pivot from 0 to 1 inside that rectangle.</summary>
    public sealed class SpriteArea
    {
        public SpriteArea(PixelRect rect, float pivotX, float pivotY)
        {
            Rect = rect;
            PivotX = pivotX;
            PivotY = pivotY;
        }

        public PixelRect Rect { get; }

        public float PivotX { get; }

        public float PivotY { get; }
    }

    /// <summary>One image file to save, and the sprites in it.</summary>
    public sealed class OutputImage
    {
        public OutputImage(RgbaImage image, IReadOnlyList<SpriteArea> sprites)
        {
            Image = image;
            Sprites = sprites;
        }

        public RgbaImage Image { get; }

        public IReadOnlyList<SpriteArea> Sprites { get; }
    }

    /// <summary>
    /// Fixes a generated image in two steps. <see cref="Clean"/> removes the background, cleans up alpha and finds the
    /// objects; it is the slow step. <see cref="Arrange"/> scales the objects and lays them out as the settings say.
    /// </summary>
    public static class SpriteFixer
    {
        public static IReadOnlyList<OutputImage> Fix(RgbaImage source, FixSettings settings) => Arrange(Clean(source), settings);

        /// <summary>
        /// Removes the background, cleans up alpha and finds the objects. The background is removed with the tolerance
        /// <see cref="BackgroundRemover.AutoTolerance"/> chooses for the image, and the haze cleared is the one
        /// <see cref="AlphaCleanup.AutoHaze"/> chooses.
        /// </summary>
        public static CleanImage Clean(RgbaImage source) => Clean(source, BackgroundRemover.AutoTolerance(source));

        /// <summary>
        /// Removes the background, cleans up alpha and finds the objects. The haze cleared is the one
        /// <see cref="AlphaCleanup.AutoHaze"/> chooses.
        /// </summary>
        /// <param name="tolerance">How far (RGB distance) a pixel's color may be from a background color and still count as background.</param>
        public static CleanImage Clean(RgbaImage source, int tolerance) => CleanWith(source, tolerance, null);

        /// <summary>Removes the background, cleans up alpha and finds the objects.</summary>
        /// <param name="tolerance">How far (RGB distance) a pixel's color may be from a background color and still count as background.</param>
        /// <param name="haze">Pixels with less alpha than this are cleared, after the background is removed.</param>
        public static CleanImage Clean(RgbaImage source, int tolerance, int haze) => CleanWith(source, tolerance, haze);

        static CleanImage CleanWith(RgbaImage source, int tolerance, int? haze)
        {
            var image = source.Clone();
            var background = BackgroundRemover.Remove(image, tolerance, out var colors, out var average);
            int cleared = haze ?? AlphaCleanup.AutoHaze(image);
            AlphaCleanup.Apply(image, cleared);
            return new CleanImage(background, image, ObjectFinder.Find(image), colors, average, tolerance, cleared);
        }

        /// <summary>
        /// Removes the background that shows through holes in some of the objects, like the inside of a handle or the
        /// middle of a ring: closed areas inside the object that have the background's color. <see cref="Clean"/>
        /// already removes holes that show a checkerboard. On plain and textured backgrounds a closed area of the
        /// background color may be part of the art, so this is only done for the objects asked for.
        /// </summary>
        /// <param name="parts">The objects whose holes are cleared, as indexes into <see cref="CleanImage.Parts"/>.</param>
        public static CleanImage ClearHoles(CleanImage clean, IEnumerable<int> parts)
        {
            var chosen = new HashSet<int>(parts);
            if (clean.BackgroundColors.Count == 0 || !chosen.Any(i => i >= 0 && i < clean.Parts.Count)) return clean;

            var colors = clean.BackgroundColors.ToArray();
            var image = clean.Image.Clone();
            var cleared = new List<ImagePart>(clean.Parts.Count);
            for (int i = 0; i < clean.Parts.Count; i++)
            {
                var part = clean.Parts[i];
                var holeless = chosen.Contains(i) ? BackgroundRemover.ClearHoles(part.Image, colors, clean.BackgroundAverage, clean.Tolerance) : part.Image;
                if (holeless == part.Image)
                {
                    cleared.Add(part);
                    continue;
                }

                // Copy only the changed pixels: the bounds of objects can overlap.
                for (int y = 0; y < holeless.Height; y++)
                for (int x = 0; x < holeless.Width; x++)
                    if (holeless[x, y] != part.Image[x, y]) image[part.SourceRect.X + x, part.SourceRect.Y + y] = holeless[x, y];
                cleared.Add(new ImagePart(holeless, part.SourceRect, part.Row));
            }

            return new CleanImage(clean.Background, image, cleared, colors, clean.BackgroundAverage, clean.Tolerance, clean.Haze);
        }

        /// <summary>
        /// For a sprite sheet whose frames sit in a grid of equal cells: makes each cell one frame, with everything
        /// in it, so loose pieces like a shadow under a jumping character or the sparks of an explosion stay with
        /// their frame instead of becoming objects of their own. See <see cref="ObjectFinder.FindFrames"/>.
        /// </summary>
        /// <returns>The image with the frames as its <see cref="CleanImage.Parts"/>.</returns>
        public static CleanImage SplitGrid(CleanImage clean, int columns, int rows)
        {
            var frames = ObjectFinder.FindFrames(clean.Image, columns, rows);
            return new CleanImage(clean.Background, clean.Image, frames, clean.BackgroundColors, clean.BackgroundAverage, clean.Tolerance, clean.Haze);
        }

        /// <summary>
        /// Works out the columns and rows of the grid the frames of a sprite sheet sit in, from the empty gaps between
        /// them. 1 × 1 when they don't sit in a grid of equal cells.
        /// </summary>
        public static (int columns, int rows) GuessGrid(CleanImage clean) => FrameGrid.Guess(clean.Image, clean.Parts);

        public static IReadOnlyList<OutputImage> Arrange(CleanImage clean, FixSettings settings)
        {
            var parts = PartsOf(clean, settings);
            if (parts.Count == 0) return Array.Empty<OutputImage>();

            var layout = LayoutOf(parts, settings);
            if (IsSheet(settings)) return new[] { layout.Sheet() };
            return Enumerable.Range(0, parts.Count).Select(layout.Cell).ToList();
        }

        /// <summary>
        /// The size that keeps the longer side of the settings and shrinks the other side until only the margin is
        /// left around the objects. With several images, the smallest such size that fits all of them, so each one
        /// keeps its scale. The size of the settings when no image has objects.
        /// </summary>
        public static (int width, int height) FitSize(IEnumerable<CleanImage> images, FixSettings settings)
        {
            int width = 0, height = 0;
            foreach (var clean in images)
            {
                var parts = PartsOf(clean, settings);
                if (parts.Count == 0) continue;

                var fitted = LayoutOf(parts, settings).FittedCell();
                width = Math.Max(width, fitted.width);
                height = Math.Max(height, fitted.height);
            }

            return width == 0 ? (settings.Width, settings.Height) : (width, height);
        }

        static bool IsSheet(FixSettings settings) => settings.Mode == ImageMode.Multiple && settings.Output == OutputType.Sheet;

        static List<ImagePart> PartsOf(CleanImage clean, FixSettings settings)
        {
            var parts = clean.Parts.ToList();

            // An image that shows a single object: all objects back into one.
            return parts.Count > 0 && settings.Mode == ImageMode.Single ? new List<ImagePart> { ImagePart.Combine(parts, 0) } : parts;
        }

        static SpriteLayout LayoutOf(List<ImagePart> parts, FixSettings settings)
        {
            int margin = Math.Max(0, Math.Min(settings.Margin, Math.Min(settings.Width, settings.Height) / 2 - 1));
            bool fill = settings.Scale == Scaling.Fill;
            var lineUp = IsSheet(settings) && !fill ? settings.LineUp : (LineUp?)null;
            return new SpriteLayout(parts, settings.Width, settings.Height, margin, settings.Pivot, lineUp, fill);
        }
    }
}
