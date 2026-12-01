using System;
using System.Linq;
using IsmailHakkiKara.SpriteTidy.Core;
using NUnit.Framework;
using static IsmailHakkiKara.SpriteTidy.Tests.TestImages;

namespace IsmailHakkiKara.SpriteTidy.Tests
{
    public class GridTests
    {
        static readonly Rgba32 Shadow = new Rgba32(60, 50, 40);

        /// <summary>
        /// A character standing on its shadow in a 100 × 100 cell, or jumping above it, with the left edge of the cell
        /// at <paramref name="x"/> and its bottom at <paramref name="y"/>.
        /// </summary>
        static void DrawFrame(RgbaImage image, int x, int y, bool jumping)
        {
            FillRect(image, x + 35, y + 10, 30, 6, Shadow);
            FillRect(image, x + 30, y + (jumping ? 40 : 16), 40, 40, Red);
        }

        static CleanImage CleanOf(RgbaImage image) => SpriteFixer.Clean(image);

        [Test]
        public void AShadowApartFromItsCharacterStaysInItsFrame()
        {
            var image = Transparent(300, 100);
            DrawFrame(image, 0, 0, false);
            DrawFrame(image, 100, 0, true);
            DrawFrame(image, 200, 0, false);

            Assert.AreEqual(4, ObjectFinder.Find(image).Count, "found by objects, the shadow is an object of its own");

            var frames = ObjectFinder.FindFrames(image, 3, 1);

            Assert.AreEqual(3, frames.Count);
            Assert.AreEqual(new PixelRect(130, 10, 40, 70), frames[1].SourceRect, "the jumping character and its shadow");
            Assert.IsTrue(frames.All(f => f.Row == 0));
        }

        [Test]
        public void SparksFarApartAreOneFrame()
        {
            // An explosion: a big blast in the first cell, and only small sparks far apart in the second.
            var image = Transparent(200, 100);
            FillRect(image, 20, 20, 60, 60, Gold);
            foreach (var (x, y) in new[] { (110, 10), (185, 15), (140, 85), (115, 60), (180, 70) }) FillRect(image, x, y, 6, 6, Gold);

            var frames = ObjectFinder.FindFrames(image, 2, 1);

            Assert.AreEqual(2, frames.Count);
            Assert.AreEqual(PixelRect.FromMinMax(110, 10, 191, 91), frames[1].SourceRect, "all sparks are kept");
        }

        [Test]
        public void LeavesOutEmptyCellsAndRows()
        {
            var image = Transparent(200, 300);
            FillRect(image, 30, 230, 40, 40, Red);  // top left
            FillRect(image, 130, 230, 40, 40, Red); // top right
            FillRect(image, 30, 30, 40, 40, Gold);  // bottom left; the middle row is empty

            var frames = ObjectFinder.FindFrames(image, 2, 3);

            CollectionAssert.AreEqual(new[] { (30, 230), (130, 230), (30, 30) }, frames.Select(f => (f.SourceRect.X, f.SourceRect.Y)).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 0, 1 }, frames.Select(f => f.Row).ToArray());
        }

        [Test]
        public void NoPieceIsCut()
        {
            // The character reaches past the border between the cells, but its middle is in the first one.
            var image = Transparent(200, 100);
            FillRect(image, 50, 30, 70, 40, Red);
            FillRect(image, 150, 30, 30, 40, Gold);

            var frames = ObjectFinder.FindFrames(image, 2, 1);

            Assert.AreEqual(2, frames.Count);
            Assert.AreEqual(new PixelRect(50, 30, 70, 40), frames[0].SourceRect);
        }

        [Test]
        public void SpecksDontStretchAFrameOrMakeOne()
        {
            // Specks left from the background, in a sheet as big as generated ones.
            var image = Transparent(1024, 512);
            FillRect(image, 200, 150, 120, 200, Red);
            FillRect(image, 160, 120, 2, 2, Shadow); // near the character, in its cell
            FillRect(image, 700, 300, 2, 2, Shadow); // alone in the other cell

            var frames = ObjectFinder.FindFrames(image, 2, 1);

            Assert.AreEqual(1, frames.Count);
            Assert.AreEqual(new PixelRect(200, 150, 120, 200), frames[0].SourceRect);
        }

        [Test]
        public void RejectsAGridWithoutCells()
        {
            var clean = CleanOf(Transparent(100, 100));

            Assert.Throws<ArgumentOutOfRangeException>(() => SpriteFixer.SplitGrid(clean, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => SpriteFixer.SplitGrid(clean, 1, 0));
        }

        [Test]
        public void GuessesTheGridFromTheGapsBetweenFrames()
        {
            var image = Transparent(300, 200);
            for (int column = 0; column < 3; column++)
            {
                DrawFrame(image, column * 100, 100, column == 1);
                DrawFrame(image, column * 100, 0, column != 1);
            }

            Assert.AreEqual((3, 2), SpriteFixer.GuessGrid(CleanOf(image)));
        }

        [Test]
        public void GuessesNoGridForOneObject()
        {
            var image = Transparent(300, 200);
            FillRect(image, 100, 50, 100, 100, Red);

            Assert.AreEqual((1, 1), SpriteFixer.GuessGrid(CleanOf(image)));
        }

        [Test]
        public void GuessesNoColumnsWhenFramesTouch()
        {
            // Three frames side by side with no gap between them, in two rows that have one.
            var image = Transparent(300, 200);
            FillRect(image, 0, 20, 300, 60, Red);
            FillRect(image, 0, 120, 300, 60, Gold);

            Assert.AreEqual((1, 2), SpriteFixer.GuessGrid(CleanOf(image)));
        }

        [Test]
        public void AJumpStaysAJumpInASheet()
        {
            var image = Transparent(200, 100);
            DrawFrame(image, 0, 0, false);
            DrawFrame(image, 100, 0, true);
            var settings = new FixSettings { Mode = ImageMode.Multiple, Output = OutputType.Sheet, Width = 128, Height = 128, Margin = 4, Pivot = Pivot.Bottom };

            Assert.AreEqual(3, SpriteFixer.Arrange(CleanOf(image), settings)[0].Sprites.Count, "split by objects, the shadow is a sprite of its own");

            var sheet = SpriteFixer.Arrange(SpriteFixer.SplitGrid(CleanOf(image), 2, 1), settings)[0];

            Assert.AreEqual(2, sheet.Sprites.Count);
            var standing = sheet.Image.Crop(sheet.Sprites[0].Rect);
            var jumping = sheet.Image.Crop(sheet.Sprites[1].Rect);
            Assert.AreEqual(standing.FindBounds().Y, jumping.FindBounds().Y, "the shadows are on the same line");
            Assert.That(RedBottom(jumping) - RedBottom(standing), Is.EqualTo(24 * 120 / 70.0).Within(2), "the character jumps as high as in the source");
        }

        /// <summary>The lowest row with a red pixel.</summary>
        static int RedBottom(RgbaImage image)
        {
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image[x, y].A == 255 && image[x, y].R > 150 && image[x, y].G < 100) return y;
            return -1;
        }
    }
}
