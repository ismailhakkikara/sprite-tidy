using System;
using System.Collections.Generic;
using System.Linq;
using IsmailHakkiKara.SpriteTidy.Core;
using NUnit.Framework;
using static IsmailHakkiKara.SpriteTidy.Tests.TestImages;

namespace IsmailHakkiKara.SpriteTidy.Tests
{
    public class SpriteFixerTests
    {
        static IReadOnlyList<OutputImage> Fix(RgbaImage image, ImageMode mode, OutputType output = OutputType.Sheet, int size = 128,
            Pivot pivot = Pivot.Center, LineUp lineUp = LineUp.Bottom, int margin = 2, int? height = null, Scaling scale = Scaling.Same)
        {
            var settings = new FixSettings
            {
                Mode = mode, Output = output, Width = size, Height = height ?? size, Margin = margin, Pivot = pivot, LineUp = lineUp, Scale = scale,
            };
            return SpriteFixer.Fix(image, settings);
        }

        /// <summary>A plain object of this size on a transparent image, with room around it.</summary>
        static RgbaImage ObjectOf(int width, int height)
        {
            var image = Transparent(width + 20, height + 20);
            FillRect(image, 10, 10, width, height, Red);
            return image;
        }

        static (int width, int height) FitSize(FixSettings settings, params RgbaImage[] images)
        {
            return SpriteFixer.FitSize(images.Select(image => SpriteFixer.Clean(image)), settings);
        }

        /// <summary>The middle of the widest row of solid pixels in each cell of a sheet, and that row.</summary>
        static List<(double middle, int row)> WidestRows(OutputImage sheet)
        {
            var result = new List<(double middle, int row)>();
            foreach (var sprite in sheet.Sprites)
            {
                var cell = sheet.Image.Crop(sprite.Rect);
                int bestWidth = -1, bestRow = 0;
                double bestMiddle = 0;
                for (int y = 0; y < cell.Height; y++)
                {
                    int first = -1, last = -1;
                    for (int x = 0; x < cell.Width; x++)
                    {
                        if (cell[x, y].A < 128) continue;
                        if (first < 0) first = x;
                        last = x;
                    }

                    if (first < 0 || last - first <= bestWidth) continue;
                    bestWidth = last - first;
                    bestMiddle = (first + last + 1) / 2.0;
                    bestRow = y;
                }

                result.Add((bestMiddle, bestRow));
            }

            return result;
        }

        /// <summary>
        /// Two objects, like two colors of one label that a generator drew a bit different in size: the first is
        /// 100 × 50, the second has the given size.
        /// </summary>
        static RgbaImage TwoVariants(int secondWidth, int secondHeight = 50)
        {
            var image = Transparent(300, 100);
            FillRect(image, 10, 10, 100, 50, Red);
            FillRect(image, 150, 10, secondWidth, secondHeight, Gold);
            return image;
        }

        static RgbaImage BigAndSmallSquare()
        {
            var image = Transparent(300, 150);
            FillRect(image, 20, 25, 100, 100, Red);
            FillRect(image, 200, 50, 50, 50, Gold);
            return image;
        }

        [Test]
        public void SingleModeMakesOneSpriteFromEverything()
        {
            var result = Fix(BigAndSmallSquare(), ImageMode.Single);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(128, result[0].Image.Width);
            Assert.AreEqual(128, result[0].Image.Height);
            Assert.AreEqual(1, result[0].Sprites.Count);
            Assert.AreEqual(new PixelRect(0, 0, 128, 128), result[0].Sprites[0].Rect);
            Assert.That(result[0].Image.FindBounds().Width, Is.InRange(123, 125), "both squares together fill the sprite");
        }

        [TestCase(16, 16, 96)]
        [TestCase(0, 0, 128)]
        public void MarginKeepsEmptySpaceAroundTheObject(int margin, int expectedStart, int expectedSize)
        {
            var image = Transparent(100, 100);
            FillRect(image, 20, 20, 60, 60, Red);

            var result = Fix(image, ImageMode.Single, margin: margin);

            Assert.AreEqual(new PixelRect(expectedStart, expectedStart, expectedSize, expectedSize), result[0].Image.FindBounds());
        }

        [Test]
        public void AWideSpriteUsesItsWidthAndItsHeight()
        {
            var result = Fix(ObjectOf(100, 50), ImageMode.Single, size: 128, height: 64);

            Assert.AreEqual(128, result[0].Image.Width);
            Assert.AreEqual(64, result[0].Image.Height);
            Assert.AreEqual(new PixelRect(0, 0, 128, 64), result[0].Sprites[0].Rect);
            Assert.AreEqual(new PixelRect(4, 2, 120, 60), result[0].Image.FindBounds(), "the height limits the scale");
        }

        [TestCase(Pivot.Center, 0.5f, 0.5f)]
        [TestCase(Pivot.Bottom, 0.5f, 2f / 32f)]
        [TestCase(Pivot.TopRight, 126f / 128f, 30f / 32f)]
        public void ThePivotOfAWideSpriteIsInsideItsOwnSides(Pivot pivot, float expectedX, float expectedY)
        {
            var sprite = Fix(ObjectOf(100, 20), ImageMode.Single, size: 128, height: 32, pivot: pivot)[0].Sprites[0];

            Assert.AreEqual(expectedX, sprite.PivotX);
            Assert.AreEqual(expectedY, sprite.PivotY);
        }

        [Test]
        public void TheMarginStaysBelowHalfOfTheShorterSide()
        {
            var result = Fix(ObjectOf(100, 100), ImageMode.Single, size: 128, height: 8, margin: 16);

            Assert.AreEqual(new PixelRect(63, 3, 2, 2), result[0].Image.FindBounds(), "a margin of 3 leaves 2 pixels of room");
        }

        [Test]
        public void FitShrinksTheShorterSideOfALine()
        {
            var image = ObjectOf(1000, 40);
            var settings = new FixSettings { Margin = 8 };

            Assert.AreEqual((512, 36), FitSize(settings, image));

            settings.Height = 36;
            Assert.AreEqual(new PixelRect(8, 8, 496, 20), SpriteFixer.Fix(image, settings)[0].Image.FindBounds(), "the same scale, with only the margin left");
        }

        [Test]
        public void FitShrinksTheWidthOfATallObject()
        {
            Assert.AreEqual((36, 512), FitSize(new FixSettings { Margin = 8 }, ObjectOf(40, 1000)));
        }

        [Test]
        public void FitGivesTheSameSizeWhenPressedAgain()
        {
            Assert.AreEqual((512, 36), FitSize(new FixSettings { Height = 36, Margin = 8 }, ObjectOf(1000, 40)));
        }

        [Test]
        public void FitRepairsASideThatWasMadeTooShort()
        {
            Assert.AreEqual((512, 34), FitSize(new FixSettings { Height = 16, Margin = 7 }, ObjectOf(1000, 40)));
        }

        [Test]
        public void FitFitsAllImages()
        {
            var settings = new FixSettings { Margin = 8 };

            Assert.AreEqual((512, 66), FitSize(settings, ObjectOf(1000, 40), ObjectOf(1000, 100)));
            Assert.AreEqual((512, 512), FitSize(settings, ObjectOf(1000, 40), ObjectOf(40, 1000)), "one is wide and one is tall");
        }

        [Test]
        public void FitKeepsTheSizeWhenThereAreNoObjects()
        {
            Assert.AreEqual((300, 200), FitSize(new FixSettings { Width = 300, Height = 200 }, Transparent(32, 32)));
        }

        [Test]
        public void FitNeverLeavesAThinLineWithoutRoom()
        {
            Assert.AreEqual((512, 2), FitSize(new FixSettings { Margin = 0 }, ObjectOf(4000, 2)));
        }

        [TestCase(Pivot.Center)]
        [TestCase(Pivot.Bottom)]
        [TestCase(Pivot.TopLeft)]
        [TestCase(Pivot.Right)]
        public void FitKeepsObjectsInsideTheMarginWhateverThePivot(Pivot pivot)
        {
            // A wide body with something sticking out on its left at the top, so its base is not in its middle.
            var image = Transparent(300, 100);
            FillRect(image, 40, 20, 200, 40, Red);
            FillRect(image, 20, 45, 20, 15, Gold);
            var settings = new FixSettings { Width = 256, Height = 256, Margin = 4, Pivot = pivot };

            (settings.Width, settings.Height) = FitSize(settings, image);

            var bounds = SpriteFixer.Fix(image, settings)[0].Image.FindBounds();
            Assert.AreEqual(256, settings.Width);
            Assert.That(settings.Height, Is.LessThan(256));
            Assert.That(bounds.X, Is.GreaterThanOrEqualTo(4));
            Assert.That(bounds.Y, Is.GreaterThanOrEqualTo(4));
            Assert.That(bounds.XMax, Is.LessThanOrEqualTo(settings.Width - 4));
            Assert.That(bounds.YMax, Is.LessThanOrEqualTo(settings.Height - 4));
        }

        [Test]
        public void FitUsesTheWholeBlockOfASheet()
        {
            // The frames are as wide, and the last one is taller, so it decides the height of the cells.
            var image = Transparent(400, 80);
            FillRect(image, 10, 10, 100, 20, Red);
            FillRect(image, 140, 10, 100, 20, Red);
            FillRect(image, 270, 10, 100, 30, Red);
            var settings = new FixSettings { Mode = ImageMode.Multiple, Output = OutputType.Sheet, Width = 128, Height = 128, Margin = 2 };

            (settings.Width, settings.Height) = FitSize(settings, image);
            Assert.AreEqual((128, 42), (settings.Width, settings.Height));

            var sheet = SpriteFixer.Fix(image, settings)[0];
            Assert.AreEqual(3 * 128, sheet.Image.Width);
            Assert.AreEqual(42, sheet.Image.Height);
            foreach (var sprite in sheet.Sprites)
            {
                var bounds = sheet.Image.Crop(sprite.Rect).FindBounds();
                Assert.AreEqual(2, bounds.Y, "standing on the bottom margin");
                Assert.That(bounds.YMax, Is.LessThanOrEqualTo(40));
            }
        }

        [Test]
        public void AllObjectsShareOneScale()
        {
            var result = Fix(BigAndSmallSquare(), ImageMode.Multiple, OutputType.Separate);

            Assert.AreEqual(2, result.Count);
            Assert.That(result[0].Image.FindBounds().Width, Is.InRange(123, 125));
            Assert.That(result[1].Image.FindBounds().Width, Is.InRange(61, 63), "the small square stays half as big");
        }

        [Test]
        public void FillLeavesOnlyTheMarginAroundEveryObject()
        {
            var image = TwoVariants(96);
            var settings = new FixSettings
            {
                Mode = ImageMode.Multiple, Output = OutputType.Separate, Width = 128, Height = 128, Margin = 4, Scale = Scaling.Fill,
            };

            (settings.Width, settings.Height) = FitSize(settings, image);
            Assert.AreEqual((128, 68), (settings.Width, settings.Height));

            var result = SpriteFixer.Fix(image, settings);
            Assert.AreEqual(2, result.Count);
            foreach (var output in result) Assert.AreEqual(new PixelRect(4, 4, 120, 60), output.Image.FindBounds());

            settings.Scale = Scaling.Same;
            Assert.AreEqual(115, SpriteFixer.Fix(image, settings)[1].Image.FindBounds().Width, "with one scale, the narrower one has more room on its sides");
        }

        [TestCase(Pivot.Center, 14)]
        [TestCase(Pivot.Left, 4)]
        [TestCase(Pivot.Right, 24)]
        public void FillKeepsTheShapeOfAnObjectThatIsFurtherOff(Pivot pivot, int expectedX)
        {
            // The sprites have room for 120 × 60: the second object would have to be stretched by 20% to fill it.
            var result = Fix(TwoVariants(100, 60), ImageMode.Multiple, OutputType.Separate, 128, pivot, margin: 4, height: 68, scale: Scaling.Fill);

            Assert.AreEqual(new PixelRect(4, 4, 120, 60), result[0].Image.FindBounds());
            Assert.AreEqual(new PixelRect(expectedX, 4, 100, 60), result[1].Image.FindBounds(), "not stretched, placed at the pivot");
        }

        [Test]
        public void FillFillsEveryCellOfASheet()
        {
            var sheet = Fix(TwoVariants(96), ImageMode.Multiple, OutputType.Sheet, 128, margin: 4, height: 68, scale: Scaling.Fill)[0];

            Assert.AreEqual(2, sheet.Sprites.Count);
            foreach (var sprite in sheet.Sprites)
            {
                Assert.AreEqual(new PixelRect(4, 4, 120, 60), sheet.Image.Crop(sprite.Rect).FindBounds());
                Assert.AreEqual(0.5f, sprite.PivotX);
                Assert.AreEqual(0.5f, sprite.PivotY);
            }
        }

        [TestCase(Scaling.Same, 115)]
        [TestCase(Scaling.Fill, 120)]
        public void FillStretchesASingleObjectALittle(Scaling scale, int expectedWidth)
        {
            var result = Fix(ObjectOf(96, 50), ImageMode.Single, size: 128, height: 68, margin: 4, scale: scale);

            Assert.AreEqual(expectedWidth, result[0].Image.FindBounds().Width);
            Assert.AreEqual(60, result[0].Image.FindBounds().Height);
        }

        [Test]
        public void BottomPivotStandsObjectsOnOneLineCenteredOnTheirBase()
        {
            // Three frames with the same body; the middle one has something sticking out on its left.
            var image = Transparent(300, 100);
            FillRect(image, 20, 10, 40, 30, Red);
            FillRect(image, 120, 10, 40, 30, Red);
            FillRect(image, 108, 30, 12, 10, Gold);
            FillRect(image, 220, 10, 40, 30, Red);

            var result = Fix(image, ImageMode.Multiple, OutputType.Separate, 128, Pivot.Bottom);

            Assert.AreEqual(3, result.Count);
            var baseWidths = new List<int>();
            foreach (var output in result)
            {
                var bounds = output.Image.FindBounds();
                Assert.AreEqual(2, bounds.Y, "standing on the bottom margin");

                int first = -1, last = -1;
                for (int x = 0; x < 128; x++)
                {
                    if (output.Image[x, bounds.Y].A < 128) continue;
                    if (first < 0) first = x;
                    last = x;
                }

                Assert.That((first + last + 1) / 2.0, Is.EqualTo(64).Within(1), "base centered");
                baseWidths.Add(last - first + 1);
                Assert.AreEqual(0.5f, output.Sprites[0].PivotX);
                Assert.AreEqual(2f / 128f, output.Sprites[0].PivotY);
            }

            Assert.That(baseWidths.Max() - baseWidths.Min(), Is.LessThanOrEqualTo(1), "every frame has the same size");
        }

        [TestCase(Pivot.Center)]
        [TestCase(Pivot.Bottom)]
        [TestCase(Pivot.TopLeft)]
        public void SheetFramesStayInPlaceWhateverThePivot(Pivot pivot)
        {
            // Like a chest opening: the same box in every frame, a lid that grows upward in the second frame and
            // a sparkle on the left in the third. Their bounds differ, but the box must not move.
            var image = Transparent(400, 150);
            FillRect(image, 20, 10, 60, 40, Red);
            FillRect(image, 150, 10, 60, 40, Red);
            FillRect(image, 150, 50, 60, 40, Gold);
            FillRect(image, 280, 10, 60, 40, Red);
            FillRect(image, 266, 30, 14, 10, Gold);

            var sheet = Fix(image, ImageMode.Multiple, OutputType.Sheet, 128, pivot)[0];

            var bottoms = new List<int>();
            var baseMiddles = new List<double>();
            foreach (var sprite in sheet.Sprites)
            {
                var cell = sheet.Image.Crop(sprite.Rect);
                int bottom = cell.FindBounds().Y;
                int first = -1, last = -1;
                for (int x = 0; x < cell.Width; x++)
                {
                    if (cell[x, bottom].A < 128) continue;
                    if (first < 0) first = x;
                    last = x;
                }

                bottoms.Add(bottom);
                baseMiddles.Add((first + last + 1) / 2.0);
            }

            Assert.That(bottoms.Max() - bottoms.Min(), Is.LessThanOrEqualTo(1), "the box stays on one line");
            Assert.That(baseMiddles.Max() - baseMiddles.Min(), Is.LessThanOrEqualTo(1), "the box does not slide sideways");
            Assert.AreEqual(1, sheet.Sprites.Select(s => (s.PivotX, s.PivotY)).Distinct().Count(), "one pivot for all frames");
        }

        [Test]
        public void BottomLineUpIgnoresAFootThatSticksOutBelow()
        {
            // Like a slanted chest: in the middle frame one foot reaches lower than the rest, so its lowest rows
            // show only that foot. The body must still line up with the other frames.
            var image = Transparent(300, 260);
            foreach (int x in new[] { 20, 200 })
            {
                FillRect(image, x, 20, 10, 10, Gold);      // left foot
                FillRect(image, x + 50, 20, 10, 10, Gold); // right foot
                FillRect(image, x, 30, 60, 190, Red);      // body
            }

            FillRect(image, 160, 20, 10, 25, Gold); // right foot, sticking out below
            FillRect(image, 110, 45, 60, 190, Red); // body

            var sheet = Fix(image, ImageMode.Multiple, OutputType.Sheet, 128, Pivot.Center)[0];

            var middles = WidestRows(sheet).Select(r => r.middle).ToList();
            Assert.That(middles.Max() - middles.Min(), Is.LessThanOrEqualTo(1), "the bodies line up");
        }

        [Test]
        public void TheBodyStaysInPlaceWhenASwordReachesTheGround()
        {
            // The same body in every frame; in the middle one a sword lies on the ground to its right, so the bottom
            // rows of that frame are much wider than its body.
            var image = Transparent(450, 150);
            foreach (int x in new[] { 20, 160, 330 }) FillRect(image, x, 10, 60, 100, Red);
            FillRect(image, 220, 10, 50, 8, Gold);

            var sheet = Fix(image, ImageMode.Multiple, OutputType.Sheet, 128, Pivot.Bottom)[0];

            var lefts = sheet.Sprites.Select(s =>
            {
                var cell = sheet.Image.Crop(s.Rect);
                int left = int.MaxValue;
                for (int y = 0; y < cell.Height; y++)
                for (int x = 0; x < cell.Width; x++)
                    if (cell[x, y].A == 255 && cell[x, y].G < 100) left = Math.Min(left, x);
                return left;
            }).ToList();
            Assert.AreEqual(3, lefts.Count);
            Assert.That(lefts.Max() - lefts.Min(), Is.LessThanOrEqualTo(1), "the body does not jump sideways");
        }

        [Test]
        public void TopLineUpKeepsTheObjectStillWhenEffectsChangeBelowIt()
        {
            // A box with a flame under it that grows from frame to frame.
            var image = Transparent(300, 200);
            int[] flameWidths = { 10, 30, 50 };
            int[] flameHeights = { 20, 50, 80 };
            for (int i = 0; i < 3; i++)
            {
                int x = 20 + i * 90;
                FillRect(image, x, 100, 60, 60, Red);
                FillRect(image, x + 30 - flameWidths[i] / 2, 100 - flameHeights[i], flameWidths[i], flameHeights[i], Gold);
            }

            var sheet = Fix(image, ImageMode.Multiple, OutputType.Sheet, 128, Pivot.Center, LineUp.Top)[0];

            var widest = WidestRows(sheet);
            Assert.That(widest.Max(r => r.middle) - widest.Min(r => r.middle), Is.LessThanOrEqualTo(1), "the box does not slide sideways");
            var tops = sheet.Sprites.Select(s => sheet.Image.Crop(s.Rect).FindBounds().YMax).ToList();
            Assert.That(tops.Max() - tops.Min(), Is.LessThanOrEqualTo(1), "the box stays at the same height");
        }

        [Test]
        public void SheetKeepsTheRowsOfTheSource()
        {
            var image = Transparent(300, 200);
            for (int i = 0; i < 3; i++) FillRect(image, 20 + i * 100, 130, 40, 40, Red);
            for (int i = 0; i < 2; i++) FillRect(image, 20 + i * 100, 30, 40, 40, Gold);

            var result = Fix(image, ImageMode.Multiple, OutputType.Sheet, 64);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(3 * 64, result[0].Image.Width);
            Assert.AreEqual(2 * 64, result[0].Image.Height);
            var rects = result[0].Sprites.Select(s => s.Rect).ToArray();
            Assert.AreEqual(5, rects.Length);
            Assert.AreEqual(new PixelRect(0, 64, 64, 64), rects[0], "the first sprite is top left");
            Assert.AreEqual(new PixelRect(128, 64, 64, 64), rects[2]);
            Assert.AreEqual(new PixelRect(0, 0, 64, 64), rects[3], "the second row starts on the left");
        }

        [Test]
        public void SheetCellsCanBeWiderThanTall()
        {
            var image = Transparent(300, 200);
            for (int i = 0; i < 3; i++) FillRect(image, 20 + i * 100, 130, 60, 20, Red);
            for (int i = 0; i < 2; i++) FillRect(image, 20 + i * 100, 30, 60, 20, Gold);

            var result = Fix(image, ImageMode.Multiple, OutputType.Sheet, 64, height: 32);

            Assert.AreEqual(3 * 64, result[0].Image.Width);
            Assert.AreEqual(2 * 32, result[0].Image.Height);
            var rects = result[0].Sprites.Select(s => s.Rect).ToArray();
            Assert.AreEqual(new PixelRect(0, 32, 64, 32), rects[0], "the first sprite is top left");
            Assert.AreEqual(new PixelRect(128, 32, 64, 32), rects[2]);
            Assert.AreEqual(new PixelRect(0, 0, 64, 32), rects[3], "the second row starts on the left");
        }

        [Test]
        public void CleansUpACheckerboardSheet()
        {
            var image = Checkerboard(256, 128, 8, White, LightGray);
            FillDisc(image, 64, 64, 40, Outline);
            FillDisc(image, 64, 64, 36, Gold);
            FillDisc(image, 192, 64, 30, Outline);
            FillDisc(image, 192, 64, 26, Red);

            var result = Fix(image, ImageMode.Multiple, OutputType.Separate);

            Assert.AreEqual(2, result.Count);
            foreach (var output in result)
            {
                Assert.AreEqual(0, output.Image[0, 0].A);
                Assert.AreEqual(255, output.Image[64, 64].A);
            }
        }

        [Test]
        public void ClearsAHazeOverATransparentPicture()
        {
            var image = Filled(400, 300, new Rgba32(200, 210, 230, 15));
            FillRect(image, 150, 120, 100, 60, Red);

            var clean = SpriteFixer.Clean(image);

            Assert.AreEqual(23, clean.Haze);
            Assert.AreEqual(1, clean.Parts.Count);
            Assert.AreEqual(new PixelRect(150, 120, 100, 60), clean.Parts[0].SourceRect, "the haze next to the object is not its glow");

            var hazy = SpriteFixer.Clean(image, BackgroundRemover.DefaultTolerance, AlphaCleanup.DefaultHaze);
            Assert.AreEqual(AlphaCleanup.DefaultHaze, hazy.Haze);
            Assert.AreEqual(new PixelRect(138, 108, 124, 84), hazy.Parts[0].SourceRect, "with a haze set by hand, it is kept as glow");
        }

        [Test]
        public void DoesNotChangeTheSourceImage()
        {
            var image = Checkerboard(64, 64, 8, White, LightGray);
            FillDisc(image, 32, 32, 20, Red);
            var before = image.Clone();

            Fix(image, ImageMode.Single);

            CollectionAssert.AreEqual(before.Pixels, image.Pixels);
        }

        [Test]
        public void NothingToFixGivesNoImages()
        {
            Assert.AreEqual(0, Fix(Transparent(32, 32), ImageMode.Multiple).Count);
        }
    }
}
