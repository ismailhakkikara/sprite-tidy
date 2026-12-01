using System;
using System.Linq;

namespace IsmailHakkiKara.SpriteTidy.Core
{
    /// <summary>
    /// Removes plain and checkerboard backgrounds. The background is filled in from the image border, holes that show
    /// a checkerboard (like the middle of a ring) are removed too, and the soft edge pixels are un-blended so no light
    /// or dark halo is left around the objects.
    /// </summary>
    public static class BackgroundRemover
    {
        /// <summary>
        /// The usual tolerance: how far (RGB distance) a pixel's color may be from a background color and still count
        /// as background. <see cref="AutoTolerance"/> never chooses less.
        /// </summary>
        public const int DefaultTolerance = 40;

        /// <summary>
        /// The highest tolerance <see cref="AutoTolerance"/> chooses. On dirty paper the measured spread is far higher
        /// (the edges of generated paper are its dirtiest part), so this limit decides. Measured on generated images:
        /// 60 removed the faces of a light-skinned character and 70 cut into a dusty brown edge, while 50, with the
        /// specks removed, cleaned the paper as well as 60.
        /// </summary>
        public const int MaxAutoTolerance = 50;

        // AutoTolerance covers this share of the background pixels near the border, and adds this much on top for the
        // blotches inside the image that stray further than any near the border.
        const double AutoShare = 0.98;
        const double AutoMargin = 1.5;

        // Pixels near the border this far from the background colors belong to objects touching the border;
        // AutoTolerance leaves them out.
        const double AutoIgnore = 2.0 * MaxAutoTolerance;

        // Width in pixels of the soft edge whose colors are un-blended from the background.
        const int EdgeWidth = 2;

        // Below this distance between object and background color an edge pixel can't be un-blended reliably.
        const int MinUnblendContrast = 30;

        // Smallest hole that is removed, as a share of the image area.
        const double MinHoleShare = 0.0005;

        // Each of the two checkerboard colors must cover at least this share of a hole.
        const double MinHoleColorShare = 0.2;

        // A hole must be at least this wide (share of the image's longer side). A real hole shows at least one
        // checkerboard square; a dark outline next to a dark checkerboard is only a few pixels wide.
        const double MinHoleWidth = 0.01;

        // Lowest tolerance used when looking for checkerboard holes.
        const int MinHoleTolerance = 6;

        // How far a found hole may grow with the full tolerance, as a share of the image's longer side.
        const double HoleGrowth = 0.01;

        // Holes cleared on request (ClearHoles) must have nearly the background's average color. Light parts of the
        // object, like highlights, can be within the tolerance of the background colors, but on average they are not
        // the background color. Measured on generated sheets on paper: real holes, between the legs of a character or
        // inside the handle of a cup, were 3 to 9 away from the average; highlights of silver armor 14 to 20.
        const double MaxHoleAverageDistance = 12;

        // Holes cleared on request must cover at least this share of the object and be this deep, so specks of the
        // background color in the object's own shading stay.
        const double MinRequestedHoleShare = 0.001;
        const int MinRequestedHoleHalfWidth = 2;

        // Pixels of the background stray just beyond the tolerance and are left as specks, on textured backgrounds and
        // in the light rim generators draw around objects. An area the background closes in that is at most this share
        // of the image, with all its pixels within SpeckReach times the tolerance of the background colors, is such a
        // speck. Left alone, specks join the nearest object as loose bits and make it look bigger than it is.
        const double MaxSpeckShare = 0.001;
        const double SpeckReach = 1.5;

        // In narrow gaps between parts of an object, like a plume and a helmet or an arm and a body, generators often
        // draw the background lighter, nearly white, so the tolerance doesn't reach it. Such a pocket is an area of
        // colors within SpeckReach times the tolerance of the background colors, that the background touches, at most
        // this share of the image, and closed in by the object: at least half of its edge is the object. Most of that
        // must be outline, pixels this much darker than the background; or, when the pocket is this much lighter than
        // the background, a smaller part. Light parts of an object that reach the background, like the highlight on a
        // helmet or a sleeve, are closed in by its shading instead. Measured on generated sheets: pockets had 42% to
        // 100% outline around them, highlights 4% to 41%, and the highlights with more than 30% were not lighter than
        // the background.
        const double MaxPocketShare = 0.0002;
        const double MinPocketObjectShare = 0.5;
        const double MinPocketOutlineShare = 0.6;
        const double MinLightPocketOutlineShare = 0.4;
        const int OutlineDarkness = 100;
        const int PocketLightness = 15;

        /// <summary>
        /// Makes the background of <paramref name="image"/> transparent and returns what kind it was. Uses the
        /// tolerance <see cref="AutoTolerance"/> chooses for the image.
        /// </summary>
        public static BackgroundType Remove(RgbaImage image) => Remove(image, AutoTolerance(image));

        /// <summary>Makes the background of <paramref name="image"/> transparent and returns what kind it was.</summary>
        /// <param name="tolerance">How far (RGB distance) a pixel's color may be from a background color and still count as background.</param>
        public static BackgroundType Remove(RgbaImage image, int tolerance) => Remove(image, tolerance, out _, out _);

        /// <param name="colors">The background colors: none, one, or the two checkerboard colors.</param>
        /// <param name="average">The average color of the pixels removed as background.</param>
        internal static BackgroundType Remove(RgbaImage image, int tolerance, out Rgba32[] colors, out Rgba32 average)
        {
            if (tolerance < 0) throw new ArgumentOutOfRangeException(nameof(tolerance));

            average = default;
            var type = BackgroundDetector.Detect(image, out colors);
            if (type == BackgroundType.Transparent) return type;

            int w = image.Width, h = image.Height, n = w * h;
            var pixels = image.Pixels;
            var matches = MatchColors(pixels, colors, tolerance);

            var background = new bool[n];
            var queue = new int[n];
            FloodFromBorder(matches, background, queue, w, h);

            // On a plain background, a closed area of the same color is often part of the art (a black panel inside a
            // frame), so only checkerboard holes are removed. A hole must show both checkerboard colors. When the two
            // colors are close (dark checkerboards), that test only works if hole pixels match them closely; with the
            // full tolerance, dark outlines would pass as holes. A found hole then grows a short way with the full
            // tolerance to take in the noise and shading generators add inside it.
            if (type == BackgroundType.Checkerboard)
            {
                double colorDistance = Math.Sqrt(Rgba32.DistanceSquared(colors[0], colors[1]));
                double holeTolerance = Math.Min(tolerance, Math.Max(Math.Max(MinHoleTolerance, tolerance / 3.0), colorDistance / 2));
                var holeMatches = MatchColors(pixels, colors, holeTolerance);
                int minArea = Math.Max(16, (int)(n * MinHoleShare));
                int minHalfWidth = Math.Max(4, (int)Math.Round(Math.Max(w, h) * MinHoleWidth / 2));
                int growSteps = Math.Max(2, (int)Math.Round(Math.Max(w, h) * HoleGrowth));
                FillHoles(pixels, holeMatches, matches, background, queue, w, h, colors, minArea, minHalfWidth, growSteps);
            }

            RemoveSpecks(pixels, colors, background, queue, w, h, tolerance);
            RefineEdges(pixels, background, queue, w, h, EdgeWidth);
            average = AverageOf(pixels, background);

            for (int i = 0; i < n; i++)
                if (background[i]) pixels[i] = Rgba32.Transparent;

            // Pockets show only once the soft edges are un-blended: before, a blended pixel can close their opening.
            var pockets = FindPockets(pixels, colors, queue, w, h, tolerance);
            if (pockets != null)
            {
                RefineEdges(pixels, pockets, queue, w, h, EdgeWidth);
                for (int i = 0; i < n; i++)
                    if (pockets[i]) pixels[i] = Rgba32.Transparent;
            }

            return type;
        }

        /// <summary>
        /// Marks the specks of background that the tolerance left as background too: small areas the background closes
        /// in, whose pixels are all close to the background colors. Details inside objects are joined to the object,
        /// so they are not closed in by the background.
        /// </summary>
        static void RemoveSpecks(Rgba32[] pixels, Rgba32[] colors, bool[] background, int[] queue, int w, int h, int tolerance)
        {
            int n = w * h;
            int maxArea = Math.Max(16, (int)(n * MaxSpeckShare));
            double reach = SpeckReach * tolerance;
            double reach2 = reach * reach;
            var seen = new bool[n];
            for (int start = 0; start < n; start++)
            {
                if (background[start] || seen[start]) continue;

                int count = 0;
                bool speck = true;
                seen[start] = true;
                queue[count++] = start;
                for (int k = 0; k < count; k++)
                {
                    int i = queue[k], x = i % w;
                    if (speck && pixels[i].A >= BackgroundDetector.TransparentAlpha && DistanceSquaredToBackground(pixels[i], colors) > reach2)
                        speck = false;
                    if (x > 0) Add(i - 1);
                    if (x < w - 1) Add(i + 1);
                    if (i >= w) Add(i - w);
                    if (i < n - w) Add(i + w);
                }

                if (!speck || count > maxArea) continue;
                for (int k = 0; k < count; k++) background[queue[k]] = true;

                void Add(int j)
                {
                    if (background[j] || seen[j]) return;
                    seen[j] = true;
                    queue[count++] = j;
                }
            }
        }

        /// <summary>
        /// Finds the pockets of background the tolerance didn't reach, in an image whose background is already
        /// transparent: small areas of nearly the background color that the background touches, closed in by the
        /// object's outline, or partly by it when they are lighter than the background. Returns null when there are none.
        /// </summary>
        static bool[] FindPockets(Rgba32[] pixels, Rgba32[] colors, int[] queue, int w, int h, int tolerance)
        {
            // On a dark background there is no outline darker than it, and no light rim either.
            int backgroundLightness = colors.Min(Luminance);
            int outline = backgroundLightness - OutlineDarkness;
            if (outline <= 0) return null;

            int n = w * h;
            int maxArea = Math.Max(16, (int)(n * MaxPocketShare));
            double reach = SpeckReach * tolerance;
            double reach2 = reach * reach;
            var near = new bool[n];
            for (int i = 0; i < n; i++)
                near[i] = pixels[i].A >= BackgroundDetector.TransparentAlpha && DistanceSquaredToBackground(pixels[i], colors) <= reach2;

            bool[] pockets = null;
            var seen = new bool[n];
            for (int start = 0; start < n; start++)
            {
                if (!near[start] || seen[start]) continue;

                // Count what is around the area: background, outline, or other parts of the object.
                int count = 0, touching = 0, dark = 0, other = 0;
                long lightness = 0;
                seen[start] = true;
                queue[count++] = start;
                for (int k = 0; k < count; k++)
                {
                    int i = queue[k], x = i % w;
                    lightness += Luminance(pixels[i]);
                    if (x > 0) Look(i - 1);
                    if (x < w - 1) Look(i + 1);
                    if (i >= w) Look(i - w);
                    if (i < n - w) Look(i + w);
                }

                int closing = dark + other;
                if (touching == 0 || count > maxArea || closing < MinPocketObjectShare * (closing + touching)) continue;
                bool light = lightness >= (long)(backgroundLightness + PocketLightness) * count;
                if (dark < (light ? MinLightPocketOutlineShare : MinPocketOutlineShare) * closing) continue;

                pockets = pockets ?? new bool[n];
                for (int k = 0; k < count; k++) pockets[queue[k]] = true;

                void Look(int j)
                {
                    var p = pixels[j];
                    if (near[j])
                    {
                        if (seen[j]) return;
                        seen[j] = true;
                        queue[count++] = j;
                    }
                    else if (p.A < BackgroundDetector.TransparentAlpha) touching++;
                    else if (Luminance(p) < outline) dark++;
                    else other++;
                }
            }

            return pockets;
        }

        static int Luminance(Rgba32 p) => (p.R + p.G + p.B) / 3;

        /// <summary>The average color of the visible pixels that are marked.</summary>
        static Rgba32 AverageOf(Rgba32[] pixels, bool[] marked)
        {
            long r = 0, g = 0, b = 0;
            int count = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (!marked[i] || pixels[i].A < BackgroundDetector.TransparentAlpha) continue;
                r += pixels[i].R;
                g += pixels[i].G;
                b += pixels[i].B;
                count++;
            }

            return count == 0 ? default : new Rgba32((byte)(r / count), (byte)(g / count), (byte)(b / count));
        }

        /// <summary>
        /// Removes the background that shows through holes in one object: closed areas inside it whose colors are
        /// within <paramref name="tolerance"/> of the background colors and whose average color is the background's
        /// <paramref name="average"/>. Returns a new image, or <paramref name="part"/> itself when it has no holes.
        /// </summary>
        internal static RgbaImage ClearHoles(RgbaImage part, Rgba32[] colors, Rgba32 average, int tolerance)
        {
            var image = part.Clone();
            int w = image.Width, h = image.Height, n = w * h;
            var pixels = image.Pixels;

            double tolerance2 = (double)tolerance * tolerance;
            var candidate = new bool[n];
            for (int i = 0; i < n; i++)
                candidate[i] = pixels[i].A >= BackgroundDetector.TransparentAlpha && DistanceSquaredToBackground(pixels[i], colors) <= tolerance2;

            var hole = new bool[n];
            var visited = new bool[n];
            var queue = new int[n];
            var regionOf = new int[n];
            var depth = new int[n];
            var work = new int[n];
            for (int i = 0; i < n; i++) regionOf[i] = -1;

            int minArea = Math.Max(16, (int)(n * MinRequestedHoleShare));
            bool found = false;
            for (int start = 0; start < n; start++)
            {
                if (!candidate[start] || visited[start]) continue;

                int tail = 0;
                bool touchesBorder = false;
                long r = 0, g = 0, b = 0;
                visited[start] = true;
                queue[tail++] = start;
                for (int head = 0; head < tail; head++)
                {
                    int i = queue[head], x = i % w, y = i / w;
                    r += pixels[i].R;
                    g += pixels[i].G;
                    b += pixels[i].B;
                    if (x == 0 || x == w - 1 || y == 0 || y == h - 1) touchesBorder = true;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (i >= w) Visit(i - w);
                    if (i < n - w) Visit(i + w);
                }

                // An area that reaches the edge of the object is not closed in by it.
                if (touchesBorder || tail < minArea) continue;

                double dr = (double)r / tail - average.R, dg = (double)g / tail - average.G, db = (double)b / tail - average.B;
                if (dr * dr + dg * dg + db * db > MaxHoleAverageDistance * MaxHoleAverageDistance) continue;
                if (HalfWidth(queue, tail, start, regionOf, depth, work, w, h) < MinRequestedHoleHalfWidth) continue;

                for (int k = 0; k < tail; k++) hole[queue[k]] = true;
                found = true;

                void Visit(int j)
                {
                    if (!candidate[j] || visited[j]) return;
                    visited[j] = true;
                    queue[tail++] = j;
                }
            }

            if (!found) return part;

            // Pixels of a textured background that stray beyond the tolerance are left in the holes as specks.
            RemoveSpecks(pixels, colors, hole, queue, w, h, tolerance);

            RefineEdges(pixels, hole, queue, w, h, EdgeWidth);
            for (int i = 0; i < n; i++)
                if (hole[i]) pixels[i] = Rgba32.Transparent;
            AlphaCleanup.Apply(image);
            return image;
        }

        /// <summary>
        /// The tolerance that suits the background of <paramref name="image"/>: <see cref="DefaultTolerance"/> for plain
        /// colors and clean checkerboards, more for textured backgrounds like old paper, whose colors stray further from
        /// the main ones. It is one and a half times the distance from the background colors that 98% of the pixels near
        /// the border stay within, from <see cref="DefaultTolerance"/> up to <see cref="MaxAutoTolerance"/>.
        /// </summary>
        public static int AutoTolerance(RgbaImage image)
        {
            if (BackgroundDetector.Detect(image, out var colors) == BackgroundType.Transparent) return DefaultTolerance;

            var distances = BackgroundDetector.SampleRing(image)
                .Where(p => p.A >= BackgroundDetector.TransparentAlpha)
                .Select(p => Math.Sqrt(DistanceSquaredToBackground(p, colors)))
                .Where(d => d <= AutoIgnore)
                .OrderBy(d => d)
                .ToList();
            if (distances.Count == 0) return DefaultTolerance;

            double spread = distances[(int)(AutoShare * (distances.Count - 1))] * AutoMargin;
            return Math.Max(DefaultTolerance, Math.Min(MaxAutoTolerance, (int)Math.Ceiling(spread)));
        }

        static bool[] MatchColors(Rgba32[] pixels, Rgba32[] colors, double tolerance)
        {
            double tolerance2 = tolerance * tolerance;
            var matches = new bool[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
                matches[i] = pixels[i].A < BackgroundDetector.TransparentAlpha || DistanceSquaredToBackground(pixels[i], colors) <= tolerance2;
            return matches;
        }

        static void FloodFromBorder(bool[] matches, bool[] background, int[] queue, int w, int h)
        {
            int tail = 0;
            void Seed(int i)
            {
                if (!matches[i] || background[i]) return;
                background[i] = true;
                queue[tail++] = i;
            }

            for (int x = 0; x < w; x++)
            {
                Seed(x);
                Seed((h - 1) * w + x);
            }

            for (int y = 0; y < h; y++)
            {
                Seed(y * w);
                Seed(y * w + w - 1);
            }

            for (int head = 0; head < tail; head++)
            {
                int i = queue[head];
                int x = i % w;
                if (x > 0) Seed(i - 1);
                if (x < w - 1) Seed(i + 1);
                if (i >= w) Seed(i - w);
                if (i < (h - 1) * w) Seed(i + w);
            }
        }

        /// <summary>
        /// Marks enclosed regions of <paramref name="seedMatches"/> pixels as background, then grows each one up to
        /// <paramref name="growSteps"/> pixels into neighboring <paramref name="growMatches"/> pixels.
        /// </summary>
        static void FillHoles(Rgba32[] pixels, bool[] seedMatches, bool[] growMatches, bool[] background, int[] queue, int w, int h,
            Rgba32[] colors, int minArea, int minHalfWidth, int growSteps)
        {
            int n = w * h;
            var visited = new bool[n];
            var steps = new int[n];
            var regionOf = new int[n];
            var work = new int[n];
            for (int i = 0; i < n; i++) regionOf[i] = -1;

            for (int start = 0; start < n; start++)
            {
                if (!seedMatches[start] || background[start] || visited[start]) continue;

                int tail = 0;
                visited[start] = true;
                queue[tail++] = start;
                for (int head = 0; head < tail; head++)
                {
                    int i = queue[head];
                    int x = i % w;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (i >= w) Visit(i - w);
                    if (i < (h - 1) * w) Visit(i + w);
                }

                if (tail < minArea) continue;
                if (!CoversBothColors(pixels, queue, tail, colors)) continue;
                if (HalfWidth(queue, tail, start, regionOf, steps, work, w, h) < minHalfWidth) continue;

                for (int k = 0; k < tail; k++)
                {
                    background[queue[k]] = true;
                    steps[queue[k]] = 0;
                }

                for (int head = 0; head < tail; head++)
                {
                    int i = queue[head];
                    if (steps[i] >= growSteps) continue;
                    int x = i % w;
                    if (x > 0) Grow(i, i - 1);
                    if (x < w - 1) Grow(i, i + 1);
                    if (i >= w) Grow(i, i - w);
                    if (i < (h - 1) * w) Grow(i, i + w);
                }

                void Visit(int j)
                {
                    if (!seedMatches[j] || background[j] || visited[j]) return;
                    visited[j] = true;
                    queue[tail++] = j;
                }

                void Grow(int from, int to)
                {
                    if (!growMatches[to] || background[to]) return;
                    background[to] = true;
                    visited[to] = true;
                    steps[to] = steps[from] + 1;
                    queue[tail++] = to;
                }
            }
        }

        /// <summary>
        /// How far the deepest pixel of a region is from the region's edge, counting diagonal steps as one so that
        /// slanted shapes are not measured wider than they are: a ring 6 pixels wide gives 3.
        /// Uses <paramref name="depth"/> and <paramref name="work"/> as scratch space.
        /// </summary>
        static int HalfWidth(int[] region, int count, int id, int[] regionOf, int[] depth, int[] work, int w, int h)
        {
            for (int k = 0; k < count; k++) regionOf[region[k]] = id;

            // Start from the edge pixels of the region and walk inward.
            int tail = 0;
            for (int k = 0; k < count; k++)
            {
                int i = region[k];
                bool edge = false;
                ForEachNeighbor(i, j => edge |= j < 0 || regionOf[j] != id);
                depth[i] = edge ? 1 : 0;
                if (edge) work[tail++] = i;
            }

            int deepest = tail > 0 ? 1 : 0;
            for (int head = 0; head < tail; head++)
            {
                int i = work[head];
                ForEachNeighbor(i, j =>
                {
                    if (j < 0 || regionOf[j] != id || depth[j] != 0) return;
                    depth[j] = depth[i] + 1;
                    if (depth[j] > deepest) deepest = depth[j];
                    work[tail++] = j;
                });
            }

            return deepest;

            // Calls the action with each of the 8 neighbors of a pixel, or -1 for a neighbor outside the image.
            void ForEachNeighbor(int i, Action<int> action)
            {
                int x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    action(nx < 0 || nx >= w || ny < 0 || ny >= h ? -1 : ny * w + nx);
                }
            }
        }

        static bool CoversBothColors(Rgba32[] pixels, int[] region, int count, Rgba32[] colors)
        {
            int first = 0, second = 0;
            for (int k = 0; k < count; k++)
            {
                var p = pixels[region[k]];
                if (Rgba32.DistanceSquared(p, colors[0]) <= Rgba32.DistanceSquared(p, colors[1])) first++;
                else second++;
            }

            return first >= count * MinHoleColorShare && second >= count * MinHoleColorShare;
        }

        /// <summary>
        /// Edge pixels are a blend of content color F and background color B. For each pixel within
        /// <paramref name="band"/> of the background, take F from the nearest pixel just inside the band and B from
        /// the nearest background pixel, solve for the blend factor and store the un-blended color with that alpha.
        /// </summary>
        static void RefineEdges(Rgba32[] pixels, bool[] background, int[] queue, int w, int h, int band)
        {
            int n = w * h;
            var distance = new int[n];
            var backgroundSource = new int[n];
            int tail = 0;
            for (int i = 0; i < n; i++)
            {
                distance[i] = -1;
                if (!background[i]) continue;
                distance[i] = 0;
                backgroundSource[i] = i;
                queue[tail++] = i;
            }

            for (int head = 0; head < tail; head++)
            {
                int i = queue[head];
                if (distance[i] > band) continue;
                int x = i % w;
                if (x > 0) Spread(i, i - 1);
                if (x < w - 1) Spread(i, i + 1);
                if (i >= w) Spread(i, i - w);
                if (i < (h - 1) * w) Spread(i, i + w);
            }

            void Spread(int from, int to)
            {
                if (distance[to] >= 0) return;
                distance[to] = distance[from] + 1;
                backgroundSource[to] = backgroundSource[from];
                queue[tail++] = to;
            }

            // Carry the content color inward-out: from the first pixels past the band to the band pixels.
            var contentSource = new int[n];
            tail = 0;
            for (int i = 0; i < n; i++)
            {
                contentSource[i] = -1;
                if (distance[i] != band + 1) continue;
                contentSource[i] = i;
                queue[tail++] = i;
            }

            for (int head = 0; head < tail; head++)
            {
                int i = queue[head];
                int x = i % w;
                if (x > 0) Carry(i, i - 1);
                if (x < w - 1) Carry(i, i + 1);
                if (i >= w) Carry(i, i - w);
                if (i < (h - 1) * w) Carry(i, i + w);
            }

            void Carry(int from, int to)
            {
                if (contentSource[to] >= 0 || distance[to] < 1 || distance[to] > band) return;
                contentSource[to] = contentSource[from];
                queue[tail++] = to;
            }

            for (int i = 0; i < n; i++)
            {
                if (distance[i] < 1 || distance[i] > band || contentSource[i] < 0) continue;

                var p = pixels[i];
                var f = pixels[contentSource[i]];
                var b = pixels[backgroundSource[i]];
                if (b.A < BackgroundDetector.TransparentAlpha) continue;

                int fr = f.R - b.R, fg = f.G - b.G, fb = f.B - b.B;
                int contrast2 = fr * fr + fg * fg + fb * fb;
                if (contrast2 < MinUnblendContrast * MinUnblendContrast) continue;

                double t = ((p.R - b.R) * fr + (p.G - b.G) * fg + (p.B - b.B) * fb) / (double)contrast2;
                if (t >= 1.0) continue;
                if (t <= 0.02)
                {
                    background[i] = true;
                    continue;
                }

                pixels[i] = new Rgba32(
                    Unblend(p.R, b.R, t),
                    Unblend(p.G, b.G, t),
                    Unblend(p.B, b.B, t),
                    (byte)Math.Round(t * p.A));
            }
        }

        static byte Unblend(byte blended, byte background, double t)
        {
            double value = background + (blended - background) / t;
            return (byte)Math.Round(Math.Max(0.0, Math.Min(255.0, value)));
        }

        /// <summary>
        /// How far a pixel's color is from the background. On a checkerboard, the pixels between two squares are a
        /// mix of both colors, so the distance is to the nearest mix of the two colors, not just to each color.
        /// </summary>
        static double DistanceSquaredToBackground(Rgba32 p, Rgba32[] colors)
        {
            var a = colors[0];
            if (colors.Length == 1) return Rgba32.DistanceSquared(p, a);

            var b = colors[1];
            double abR = b.R - a.R, abG = b.G - a.G, abB = b.B - a.B;
            double length2 = abR * abR + abG * abG + abB * abB;
            double t = length2 == 0 ? 0 : ((p.R - a.R) * abR + (p.G - a.G) * abG + (p.B - a.B) * abB) / length2;
            t = Math.Max(0, Math.Min(1, t));

            double dr = p.R - (a.R + t * abR);
            double dg = p.G - (a.G + t * abG);
            double db = p.B - (a.B + t * abB);
            return dr * dr + dg * dg + db * db;
        }
    }
}
