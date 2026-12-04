using System;

namespace IsmailHakkiKara.SpriteTidy.Core
{
    /// <summary>Makes nearly opaque pixels fully opaque and removes nearly invisible haze.</summary>
    public static class AlphaCleanup
    {
        // Generated "transparent" images keep most of their solid pixels at alpha 250–253,
        // which makes sprites a little see-through. Alpha from this value up becomes 255.
        const int OpaqueFrom = 240;

        /// <summary>Alpha below this value is haze you can hardly see; it becomes 0.</summary>
        public const int DefaultHaze = 8;

        /// <summary>The highest haze that can be set: fainter than half opaque, so solid pixels always stay.</summary>
        public const int MaxHaze = ObjectFinder.SolidAlpha - 1;

        // Some generators that make the background transparent leave a haze over much of the picture, alpha up to
        // about 20, that you can hardly see. Next to an object it would count as the object's glow and make its bounds
        // bigger on every side. It is measured on the faint pixels farther from every object than a glow reaches: when
        // they cover at least this share of the picture, they are haze...
        const double HazeShare = 0.01;

        // ... and its level is the alpha that this share of them stay at or under, so a few stray pixels don't count ...
        const double HazeLevelShare = 0.999;

        // ... unless that is more than this: then they are the tail of a big glow or shadow, which you can see.
        const int MaxHazeLevel = 32;

        // Pixels must be this much stronger than the haze to stay.
        const double HazeHeadroom = 1.5;

        public static void Apply(RgbaImage image) => Apply(image, DefaultHaze);

        /// <param name="haze">Alpha below this value becomes 0.</param>
        public static void Apply(RgbaImage image, int haze)
        {
            var pixels = image.Pixels;
            for (int i = 0; i < pixels.Length; i++)
            {
                byte a = pixels[i].A;
                if (a >= OpaqueFrom) pixels[i].A = 255;
                else if (a < haze) pixels[i] = Rgba32.Transparent;
            }
        }

        /// <summary>
        /// The haze that suits an image with a transparent background, to pass to <see cref="Apply(RgbaImage, int)"/>:
        /// <see cref="DefaultHaze"/>, or, when a faint haze covers much of the picture away from the objects, just above
        /// it, so it doesn't make the objects look bigger than they are.
        /// </summary>
        public static int AutoHaze(RgbaImage image)
        {
            int w = image.Width, h = image.Height, n = w * h;
            var pixels = image.Pixels;

            // How far each pixel is from the nearest solid one, up to the reach of a glow.
            var near = new bool[n];
            var distance = new int[n];
            var queue = new int[n];
            int tail = 0;
            for (int i = 0; i < n; i++)
            {
                if (pixels[i].A < ObjectFinder.SolidAlpha) continue;
                near[i] = true;
                queue[tail++] = i;
            }

            // Nothing solid: everything faint may be the picture itself.
            if (tail == 0) return DefaultHaze;

            int reach = ObjectFinder.GlowSteps(w, h);
            for (int head = 0; head < tail; head++)
            {
                int i = queue[head];
                if (distance[i] >= reach) continue;
                int x = i % w;
                if (x > 0) Visit(i, i - 1);
                if (x < w - 1) Visit(i, i + 1);
                if (i >= w) Visit(i, i - w);
                if (i < (h - 1) * w) Visit(i, i + w);
            }

            void Visit(int from, int to)
            {
                if (near[to]) return;
                near[to] = true;
                distance[to] = distance[from] + 1;
                queue[tail++] = to;
            }

            var count = new int[ObjectFinder.SolidAlpha];
            int far = 0;
            for (int i = 0; i < n; i++)
            {
                byte a = pixels[i].A;
                if (near[i] || a < DefaultHaze || a >= ObjectFinder.SolidAlpha) continue;
                count[a]++;
                far++;
            }

            if (far < HazeShare * n) return DefaultHaze;

            int under = 0;
            for (int a = DefaultHaze; a < ObjectFinder.SolidAlpha; a++)
            {
                under += count[a];
                if (under < HazeLevelShare * far) continue;
                return a > MaxHazeLevel ? DefaultHaze : Math.Max(DefaultHaze, (int)(a * HazeHeadroom) + 1);
            }

            return DefaultHaze;
        }
    }
}
