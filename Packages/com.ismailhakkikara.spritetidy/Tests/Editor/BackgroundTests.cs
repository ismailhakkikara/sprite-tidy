using System;
using IsmailHakkiKara.SpriteTidy.Core;
using NUnit.Framework;
using static IsmailHakkiKara.SpriteTidy.Tests.TestImages;

namespace IsmailHakkiKara.SpriteTidy.Tests
{
    public class BackgroundDetectorTests
    {
        [Test]
        public void FindsTransparentBackground()
        {
            var image = Transparent(64, 64);
            FillRect(image, 20, 20, 24, 24, Red);

            Assert.AreEqual(BackgroundType.Transparent, BackgroundDetector.Detect(image, out _));
        }

        [Test]
        public void FindsPlainBackgroundEvenWhenAnObjectTouchesTheBorder()
        {
            var image = Filled(64, 64, White);
            FillRect(image, 40, 20, 24, 24, Red);

            Assert.AreEqual(BackgroundType.Solid, BackgroundDetector.Detect(image, out var colors));
            Assert.AreEqual(White, colors[0]);
        }

        [Test]
        public void FindsLightCheckerboard()
        {
            var image = Checkerboard(128, 128, 8, White, LightGray);
            FillDisc(image, 64, 64, 40, Red);

            Assert.AreEqual(BackgroundType.Checkerboard, BackgroundDetector.Detect(image, out var colors));
            CollectionAssert.AreEquivalent(new[] { White, LightGray }, colors);
        }

        [Test]
        public void FindsCheckerboardWhoseColorsAreNearlyTheSame()
        {
            // Measured from a generated image: the two colors are less than 10 apart.
            var image = Checkerboard(160, 120, 17, new Rgba32(15, 17, 19), new Rgba32(20, 22, 24));

            Assert.AreEqual(BackgroundType.Checkerboard, BackgroundDetector.Detect(image, out _));
        }

        [Test]
        public void NoiseOnAPlainBackgroundIsNotACheckerboard()
        {
            var random = new Random(1);
            var image = new RgbaImage(160, 120);
            for (int i = 0; i < image.Pixels.Length; i++)
            {
                byte v = (byte)(18 + random.Next(-3, 4));
                image.Pixels[i] = new Rgba32(v, v, v);
            }

            Assert.AreEqual(BackgroundType.Solid, BackgroundDetector.Detect(image, out _));
        }
    }

    public class BackgroundRemoverTests
    {
        [Test]
        public void RemovesPlainBackground()
        {
            var image = Filled(64, 64, White);
            FillOutlinedRect(image, 20, 20, 24, 24, 2, Red, Outline);

            Assert.AreEqual(BackgroundType.Solid, BackgroundRemover.Remove(image));

            Assert.AreEqual(0, image[0, 0].A);
            Assert.AreEqual(0, image[10, 50].A);
            Assert.AreEqual(Red, image[32, 32]);
            Assert.AreEqual(24 * 24, Count(image, p => p.A > 0));
        }

        [Test]
        public void RemovesCheckerboardShowingThroughAHole()
        {
            var image = Checkerboard(128, 128, 8, White, LightGray);
            FillDisc(image, 64, 64, 40, Outline);
            FillDisc(image, 64, 64, 37, Gold);
            FillDisc(image, 64, 64, 23, Outline);
            ForEachInDisc(image, 64, 64, 20, (x, y) => image[x, y] = CheckerColor(x, y, 8, White, LightGray));

            BackgroundRemover.Remove(image);

            Assert.AreEqual(0, image[64, 64].A, "hole in the middle of the ring");
            Assert.AreEqual(0, image[2, 2].A, "outside the ring");
            Assert.AreEqual(Gold, image[64 + 30, 64], "body of the ring");
        }

        [Test]
        public void RemovesTheSoftLinesBetweenCheckerboardSquares()
        {
            // Measured from a generated image: the pixels between two squares mix both colors, and the mix is
            // farther than the tolerance from either color.
            var light = new Rgba32(203, 202, 202);
            var dark = new Rgba32(147, 147, 147);
            var mix = new Rgba32(175, 175, 175);
            var image = Checkerboard(160, 160, 16, light, dark);
            for (int y = 0; y < 160; y++)
            for (int x = 0; x < 160; x++)
                if (x % 16 == 0 || y % 16 == 0) image[x, y] = mix;
            FillOutlinedRect(image, 50, 50, 60, 60, 3, Red, Outline);

            BackgroundRemover.Remove(image);

            Assert.AreEqual(60 * 60, Count(image, p => p.A > 0), "only the object is left");
        }

        [Test]
        public void KeepsClosedAreasOnPlainBackgrounds()
        {
            // A dark panel in a gold frame on black: the panel is close to the background color but part of the art.
            var image = Filled(64, 64, Black);
            FillOutlinedRect(image, 12, 12, 40, 40, 3, new Rgba32(12, 12, 12), Gold);

            BackgroundRemover.Remove(image);

            Assert.AreEqual(255, image[32, 32].A);
        }

        [Test]
        public void KeepsOutlinesThatAreCloseToADarkCheckerboard()
        {
            var darkA = new Rgba32(15, 17, 19);
            var darkB = new Rgba32(20, 22, 24);
            var image = Checkerboard(160, 160, 17, darkA, darkB);
            FillDisc(image, 80, 80, 60, new Rgba32(240, 240, 240)); // sticker-style white stroke
            // A dark outline, nearly the background color and shaded from darker to lighter like real outlines,
            // so it matches both checkerboard colors.
            ForEachInDisc(image, 80, 80, 56, (x, y) =>
            {
                double r = Math.Sqrt((x + 0.5 - 80) * (x + 0.5 - 80) + (y + 0.5 - 80) * (y + 0.5 - 80));
                byte v = (byte)(12 + Math.Max(0, r - 50) * 2);
                image[x, y] = new Rgba32(v, (byte)(v + 2), (byte)(v + 4));
            });
            FillDisc(image, 80, 80, 50, new Rgba32(180, 180, 190));
            ForEachInDisc(image, 80, 80, 20, (x, y) => image[x, y] = CheckerColor(x, y, 17, darkA, darkB));

            BackgroundRemover.Remove(image);

            Assert.AreEqual(255, image[80 + 51, 80].A, "the outline stays");
            Assert.AreEqual(255, image[80 + 55, 80].A, "the outline stays");
            Assert.AreEqual(0, image[80, 80].A, "the hole is cleared");
        }

        [Test]
        public void UnblendsSoftEdgePixels()
        {
            var dark = new Rgba32(40, 40, 40);
            var image = Filled(32, 32, White);
            FillRect(image, 10, 10, 12, 12, dark);
            // A one-pixel soft edge: half dark, half white.
            FillRect(image, 9, 10, 1, 12, new Rgba32(148, 148, 148));

            BackgroundRemover.Remove(image);

            var edge = image[9, 15];
            Assert.That(edge.A, Is.InRange(115, 140), "alpha follows the blend");
            Assert.That(Math.Abs(edge.R - dark.R), Is.LessThanOrEqualTo(6), "the white is gone from the color");
            Assert.AreEqual(dark, image[15, 15]);
        }

        [Test]
        public void LeavesTransparentImagesAlone()
        {
            var image = Transparent(32, 32);
            FillRect(image, 8, 8, 16, 16, White);
            var before = image.Clone();

            Assert.AreEqual(BackgroundType.Transparent, BackgroundRemover.Remove(image));
            CollectionAssert.AreEqual(before.Pixels, image.Pixels);
        }
    }

    public class AutoToleranceTests
    {
        [Test]
        public void IsTheDefaultOnAPlainBackground()
        {
            var image = Filled(64, 64, White);
            FillOutlinedRect(image, 20, 20, 24, 24, 2, Red, Outline);

            Assert.AreEqual(BackgroundRemover.DefaultTolerance, BackgroundRemover.AutoTolerance(image));
        }

        [Test]
        public void IsTheDefaultOnACheckerboard()
        {
            var image = Checkerboard(128, 128, 8, White, LightGray);
            FillDisc(image, 64, 64, 40, Red);

            Assert.AreEqual(BackgroundRemover.DefaultTolerance, BackgroundRemover.AutoTolerance(image));
        }

        [Test]
        public void LeavesOutAnObjectAlongTheBorder()
        {
            var image = Filled(64, 64, White);
            FillRect(image, 0, 0, 64, 20, Red);

            Assert.AreEqual(BackgroundRemover.DefaultTolerance, BackgroundRemover.AutoTolerance(image));
        }

        [Test]
        public void RisesForPaperSoAllOfItIsRemoved()
        {
            var image = Paper(200, 200, seed: 2);
            FillOutlinedRect(image, 60, 60, 80, 80, 3, Gold, Outline);

            Assert.That(BackgroundRemover.AutoTolerance(image),
                Is.InRange(BackgroundRemover.DefaultTolerance + 1, BackgroundRemover.MaxAutoTolerance));

            var withDefault = image.Clone();
            BackgroundRemover.Remove(withDefault, BackgroundRemover.DefaultTolerance);
            Assert.Greater(Count(withDefault, p => p.A > 0), 80 * 80, "the default leaves bits of paper");

            BackgroundRemover.Remove(image);
            Assert.AreEqual(80 * 80, Count(image, p => p.A > 0), "only the object is left");
            Assert.AreEqual(Gold, image[100, 100]);
        }

        [Test]
        public void SpecksOfPaperDontMakeObjectsBigger()
        {
            var image = Paper(200, 200, seed: 2);
            FillOutlinedRect(image, 60, 60, 80, 80, 3, Gold, Outline);
            // A light speck of paper next to the object, just beyond the tolerance (about 60 from the paper colors).
            FillRect(image, 50, 100, 3, 3, new Rgba32(240, 230, 220));

            var clean = SpriteFixer.Clean(image, 55);

            Assert.AreEqual(1, clean.Parts.Count);
            Assert.AreEqual(new PixelRect(60, 60, 80, 80), clean.Parts[0].SourceRect);
        }

        [Test]
        public void RejectsANegativeTolerance()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => BackgroundRemover.Remove(Filled(8, 8, White), -1));
        }
    }

    public class LightRimTests
    {
        static readonly Rgba32 Paper = new Rgba32(240, 225, 210);

        // Lighter than the paper, nearly white, and just beyond the default tolerance from it (56 away).
        static readonly Rgba32 Rim = new Rgba32(255, 255, 255);

        [Test]
        public void RemovesTheLightRimInANarrowGapOfTheObject()
        {
            // A gap between two parts of the object, like a plume and a helmet, open to the background at the top.
            var image = Filled(400, 400, Paper);
            FillOutlinedRect(image, 140, 140, 120, 120, 3, Gold, Outline);
            FillRect(image, 195, 240, 9, 20, Outline);
            FillRect(image, 198, 252, 3, 8, Rim);

            BackgroundRemover.Remove(image, BackgroundRemover.DefaultTolerance);

            Assert.AreEqual(0, image[199, 255].A, "the rim in the gap");
            Assert.AreEqual(Gold, image[200, 200]);
            Assert.AreEqual(255, image[196, 255].A, "the outline of the gap");
        }

        [Test]
        public void KeepsAHighlightThatReachesTheBackground()
        {
            // A highlight on a sleeve, which is shaded, not outlined, where it reaches the background.
            var image = Filled(400, 400, Paper);
            FillOutlinedRect(image, 140, 140, 120, 120, 3, Gold, Outline);
            FillRect(image, 190, 240, 20, 30, new Rgba32(150, 150, 150));
            FillRect(image, 198, 262, 3, 8, Rim);

            BackgroundRemover.Remove(image, BackgroundRemover.DefaultTolerance);

            Assert.AreEqual(Rim, image[199, 265]);
        }

        [Test]
        public void RemovesSpecksOfTheLightRimAtTheDefaultTolerance()
        {
            var image = Filled(200, 200, Paper);
            FillOutlinedRect(image, 60, 60, 80, 80, 3, Gold, Outline);
            FillRect(image, 50, 100, 2, 2, Rim);

            var clean = SpriteFixer.Clean(image, BackgroundRemover.DefaultTolerance);

            Assert.AreEqual(1, clean.Parts.Count);
            Assert.AreEqual(new PixelRect(60, 60, 80, 80), clean.Parts[0].SourceRect);
        }
    }

    public class ClearHolesTests
    {
        /// <summary>A gold ring with an outline, showing <paramref name="hole"/> in its middle.</summary>
        static void DrawRing(RgbaImage image, double x, double y, Rgba32 hole)
        {
            FillDisc(image, x, y, 40, Outline);
            FillDisc(image, x, y, 37, Gold);
            FillDisc(image, x, y, 23, Outline);
            FillDisc(image, x, y, 20, hole);
        }

        /// <summary>The pixel of an object at a point of the source image.</summary>
        static Rgba32 At(ImagePart part, int x, int y) => part.Image[x - part.SourceRect.X, y - part.SourceRect.Y];

        [Test]
        public void ClearsTheMiddleOfARingOnAPlainBackground()
        {
            var image = Filled(128, 128, White);
            DrawRing(image, 64, 64, White);
            var clean = SpriteFixer.Clean(image);
            Assert.AreEqual(255, At(clean.Parts[0], 64, 64).A, "kept unless asked for");

            var cleared = SpriteFixer.ClearHoles(clean, new[] { 0 });

            Assert.AreEqual(0, At(cleared.Parts[0], 64, 64).A, "the middle of the ring");
            Assert.AreEqual(Gold, At(cleared.Parts[0], 64 + 30, 64), "the ring itself");
            Assert.AreEqual(0, cleared.Image[64, 64].A, "the whole image too");
        }

        [Test]
        public void ClearsPaperButKeepsLightPartsOfTheObject()
        {
            // A highlight that is within the tolerance of the paper colors (about 59 away), but not the paper color
            // on average.
            var highlight = new Rgba32(245, 228, 160);
            var paper = Paper(200, 200, seed: 2);
            var image = paper.Clone();
            FillOutlinedRect(image, 40, 40, 120, 120, 3, Gold, Outline);
            FillOutlinedRect(image, 55, 60, 40, 80, 3, Gold, Outline);

            // Paper in the hole, a little lighter than around the object: about 10 from the average of the paper, a
            // little more than the real holes measured in generated images. It is nearly all nearer the lighter of the
            // two shades, so it doesn't pass as a checkerboard hole.
            for (int y = 63; y < 137; y++)
            for (int x = 58; x < 92; x++)
            {
                var p = paper[x, y];
                image[x, y] = new Rgba32((byte)Math.Min(255, p.R + 2), (byte)Math.Min(255, p.G + 2), (byte)Math.Min(255, p.B + 2));
            }

            FillRect(image, 110, 60, 30, 80, highlight);
            var clean = SpriteFixer.Clean(image, 60);
            Assert.AreEqual(255, At(clean.Parts[0], 75, 100).A, "kept unless asked for");

            var cleared = SpriteFixer.ClearHoles(clean, new[] { 0 });

            Assert.AreEqual(1, cleared.Parts.Count);
            Assert.AreEqual(0, At(cleared.Parts[0], 75, 100).A, "the paper in the hole");
            Assert.AreEqual(highlight, At(cleared.Parts[0], 125, 100), "the highlight");
            Assert.AreEqual(Gold, At(cleared.Parts[0], 100, 50));
        }

        [Test]
        public void KeepsAHighlightThatIsNearlyThePaperColor()
        {
            // Silver armor on warm paper: its highlight is within the tolerance and only 14 from the paper color.
            var paper = new Rgba32(243, 226, 210);
            var highlight = new Rgba32(238, 230, 222);
            var image = Filled(128, 128, paper);
            DrawRing(image, 64, 64, highlight);

            var cleared = SpriteFixer.ClearHoles(SpriteFixer.Clean(image, BackgroundRemover.DefaultTolerance), new[] { 0 });

            Assert.AreEqual(highlight, At(cleared.Parts[0], 64, 64));
        }

        [Test]
        public void LeavesObjectsThatAreNotAskedForAlone()
        {
            var image = Filled(256, 128, White);
            DrawRing(image, 64, 64, White);
            DrawRing(image, 192, 64, White);

            var cleared = SpriteFixer.ClearHoles(SpriteFixer.Clean(image), new[] { 1 });

            Assert.AreEqual(255, At(cleared.Parts[0], 64, 64).A, "the left ring was not asked for");
            Assert.AreEqual(0, At(cleared.Parts[1], 192, 64).A);
        }

        [Test]
        public void DoesNothingWithoutABackground()
        {
            var image = Transparent(128, 128);
            DrawRing(image, 64, 64, White);
            var clean = SpriteFixer.Clean(image);

            Assert.AreSame(clean, SpriteFixer.ClearHoles(clean, new[] { 0 }));
        }
    }
}
