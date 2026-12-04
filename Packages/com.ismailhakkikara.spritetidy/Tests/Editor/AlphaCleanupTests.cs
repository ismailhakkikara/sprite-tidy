using IsmailHakkiKara.SpriteTidy.Core;
using NUnit.Framework;
using static IsmailHakkiKara.SpriteTidy.Tests.TestImages;

namespace IsmailHakkiKara.SpriteTidy.Tests
{
    public class AlphaCleanupTests
    {
        /// <summary>A solid object in the middle of a transparent picture covered with a faint haze of this alpha.</summary>
        static RgbaImage HazyPicture(byte haze)
        {
            var image = Filled(400, 300, new Rgba32(200, 210, 230, haze));
            FillRect(image, 150, 120, 100, 60, Red);
            return image;
        }

        [Test]
        public void AutoHazeIsJustAboveAHazeOverThePicture()
        {
            Assert.AreEqual(23, AlphaCleanup.AutoHaze(HazyPicture(15)), "one and a half times 15, and 1 more");
        }

        [TestCase(0)]
        [TestCase(5)]
        public void AutoHazeIsTheDefaultWithoutAHazeYouCouldSee(int haze)
        {
            Assert.AreEqual(AlphaCleanup.DefaultHaze, AlphaCleanup.AutoHaze(HazyPicture((byte)haze)));
        }

        [Test]
        public void AutoHazeKeepsAShadowYouCanSee()
        {
            Assert.AreEqual(AlphaCleanup.DefaultHaze, AlphaCleanup.AutoHaze(HazyPicture(60)));
        }

        [Test]
        public void AutoHazeKeepsAGlowAroundTheObject()
        {
            // A faint glow 10 pixels around the object: within the reach of a glow, which is 12 pixels here.
            var image = Transparent(400, 300);
            FillRect(image, 140, 110, 120, 80, new Rgba32(255, 255, 200, 20));
            FillRect(image, 150, 120, 100, 60, Red);

            Assert.AreEqual(AlphaCleanup.DefaultHaze, AlphaCleanup.AutoHaze(image));
        }

        [Test]
        public void AutoHazeKeepsAFaintPictureWithNothingSolid()
        {
            Assert.AreEqual(AlphaCleanup.DefaultHaze, AlphaCleanup.AutoHaze(Filled(100, 100, new Rgba32(200, 210, 230, 15))));
        }

        [Test]
        public void MakesNearlyOpaquePixelsOpaqueAndClearsHaze()
        {
            var image = new RgbaImage(3, 1);
            image[0, 0] = new Rgba32(10, 20, 30, 252);
            image[1, 0] = new Rgba32(10, 20, 30, 128);
            image[2, 0] = new Rgba32(10, 20, 30, 5);

            AlphaCleanup.Apply(image);

            Assert.AreEqual(new Rgba32(10, 20, 30, 255), image[0, 0]);
            Assert.AreEqual(new Rgba32(10, 20, 30, 128), image[1, 0]);
            Assert.AreEqual(Rgba32.Transparent, image[2, 0]);
        }
    }
}
