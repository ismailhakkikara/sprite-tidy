using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IsmailHakkiKara.SpriteTidy.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace IsmailHakkiKara.SpriteTidy
{
    public sealed class SpriteTidyWindow : EditorWindow
    {
        const float PanelWidth = 300f;
        const float Gap = 8f;
        const float Thumbnail = 56f;
        const float ThumbnailGap = 4f;
        const int PickerId = 0x5717;
        const int MinSize = 2;
        const int MaxSize = 4096;
        const int MaxTolerance = 150;
        const int MaxGridCells = 256;
        const string DontAskBeforeOverwrite = "IsmailHakkiKara.SpriteTidy.DontAskBeforeOverwrite";
        static readonly Color PivotColor = new Color(1f, 0.25f, 0.25f);
        static readonly Color CellColor = new Color(1f, 1f, 1f, 0.35f);
        static readonly Color ShownColor = new Color(0.25f, 0.6f, 1f);

        [SerializeField] List<Texture2D> images = new List<Texture2D>();

        // What is set for each image on its own, in the same order as the images.
        [SerializeField] List<ImageOptions> options = new List<ImageOptions>();

        [SerializeField] int shown;
        [SerializeField] FixSettings settings = new FixSettings();

        // The slow clean-up step, done once for each image, tolerance and haze, with the grid its frames seem to sit in.
        readonly Dictionary<Texture2D, (int tolerance, int haze, CleanImage clean, (int columns, int rows) grid)> cleaned =
            new Dictionary<Texture2D, (int tolerance, int haze, CleanImage clean, (int columns, int rows) grid)>();

        // The cleaned-up images split by a grid, for the images that are.
        readonly Dictionary<Texture2D, (int columns, int rows, CleanImage frames)> framed = new Dictionary<Texture2D, (int columns, int rows, CleanImage frames)>();

        // The image whose result is shown.
        CleanImage clean;
        string error;
        IReadOnlyList<OutputImage> result;
        readonly List<Texture2D> previews = new List<Texture2D>();
        string message;

        Texture2D checker;
        GUIStyle removeStyle;
        GUIStyle hintStyle;
        GUIStyle holesStyle;

        // The result is shown to the right of the settings, or below them when that shows it bigger.
        bool resultBelow;

        // Height of the settings, measured on the last repaint.
        float settingsHeight = 260f;

        /// <summary>The settings each image has on its own.</summary>
        [Serializable]
        sealed class ImageOptions
        {
            // The background tolerance, or -1 until it is worked out, when the image is first cleaned up.
            public int Tolerance = -1;

            // The haze cleared, or 0 to work it out each time the image is cleaned up.
            public int Haze;

            // Split by a grid instead of by objects, and its columns and rows, 0 until they are worked out.
            public bool Grid;
            public int Columns;
            public int Rows;

            // The objects whose holes are cleared, and which objects there were when they were chosen.
            public List<int> Holes = new List<int>();
            public string HolesFor;
        }

        [MenuItem("Window/Sprite Tidy")]
        public static SpriteTidyWindow Open()
        {
            var window = GetWindow<SpriteTidyWindow>();
            window.titleContent = new GUIContent("Sprite Tidy");
            window.minSize = new Vector2(320, 360);
            return window;
        }

        [MenuItem("Assets/Fix with Sprite Tidy", false, 1100)]
        static void OpenWithSelection() => Open().SetImages(Selection.objects.Select(TextureOf));

        [MenuItem("Assets/Fix with Sprite Tidy", true)]
        static bool CanOpenWithSelection() => Selection.objects.Any(o => TextureOf(o) != null);

        /// <summary>The image file an asset is in: the texture itself, or the texture a sprite is cut from.</summary>
        static Texture2D TextureOf(Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadMainAssetAtPath(path) as Texture2D;
        }

        /// <summary>Shows these images in the window, in place of the ones there before.</summary>
        public void SetImages(IEnumerable<Texture2D> textures)
        {
            images.Clear();
            options.Clear();
            AddImages(textures);
        }

        /// <summary>Adds the images that are not in the window yet, and shows the result of the first one.</summary>
        public void AddImages(IEnumerable<Texture2D> textures)
        {
            var added = textures.Where(t => t != null && !images.Contains(t)).Distinct().ToList();
            if (added.Count > 0) shown = images.Count;
            images.AddRange(added);
            options.AddRange(added.Select(_ => new ImageOptions()));
            Refresh();
        }

        void RemoveImage(int index)
        {
            images.RemoveAt(index);
            options.RemoveAt(index);
            if (shown > index) shown--;
            Refresh();
        }

        void OnEnable()
        {
            // A window saved by an older version may still have the removed Atlas output selected.
            if (!Enum.IsDefined(typeof(OutputType), settings.Output)) settings.Output = OutputType.Sheet;
            Refresh();
        }

        void OnDisable()
        {
            ClearPreviews();
            if (checker != null) DestroyImmediate(checker);
        }

        void OnProjectChange()
        {
            // An image may have been deleted.
            if (images.Any(i => i == null)) Refresh();
            else Repaint();
        }

        void OnGUI()
        {
            // Decide once per frame, in the Layout event, so all events of the frame use the same layout.
            if (Event.current.type == EventType.Layout) resultBelow = ResultFitsBetterBelow();

            if (resultBelow)
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    DrawSettings(position.width);
                    DrawResult();
                }
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(PanelWidth))) DrawSettings(PanelWidth);
                    DrawResult();
                }
            }

            AcceptDroppedImages();
            AcceptPickedImage();
        }

        /// <summary>Whether the result shows bigger below the settings than to their right.</summary>
        bool ResultFitsBetterBelow()
        {
            var texture = previews.Count == 1 ? previews[0] : null;
            float aspect = texture != null ? (float)texture.width / texture.height : 1f;
            float right = ShownHeight(aspect, position.width - PanelWidth - Gap, position.height - Gap);
            float below = ShownHeight(aspect, position.width - Gap, position.height - settingsHeight - Gap);
            return below > right;
        }

        /// <summary>How tall an image of this aspect is shown in a space of this size, under its label.</summary>
        static float ShownHeight(float aspect, float width, float height)
        {
            height -= 18f;
            return width <= 0 || height <= 0 ? 0 : Mathf.Min(width / aspect, height);
        }

        void DrawSettings(float width)
        {
            EditorGUILayout.Space();
            DrawImages(width);
            if (DrawTolerance()) Refresh();
            if (DrawHaze()) Refresh();

            EditorGUI.BeginChangeCheck();
            settings.Mode = (ImageMode)Choice("Mode",
                "Single: the picture shows one object.\nMultiple: it shows several objects, like a sprite sheet.",
                (int)settings.Mode, "Single", "Multiple");

            bool split = false;
            if (settings.Mode == ImageMode.Multiple)
            {
                split = DrawSplit();
                settings.Output = (OutputType)Choice("Output",
                    "Sheet: one texture, objects in a grid of equal cells. For animations: frames are lined up, so they don't move.\n" +
                    "Separate: one file for each object. To pack them for performance, add them to a Unity Sprite Atlas.",
                    (int)settings.Output, "Sheet", "Separate");

                if (settings.Output == OutputType.Sheet)
                {
                    using (new EditorGUI.DisabledScope(settings.Scale == Scaling.Fill))
                    {
                        settings.LineUp = (LineUp)Choice("Line up",
                            "Which part of every frame stays in the same place.\n" +
                            "Bottom: the base, for things that stand on the ground.\n" +
                            "Center: the middle, for things that spin or grow from their middle.\n" +
                            "Top: the top, when effects appear below the object.\n" +
                            "With Scale Fill, frames are not lined up: each one fills its own sprite.",
                            (int)settings.LineUp, "Bottom", "Center", "Top");
                    }
                }
            }

            settings.Scale = (Scaling)Choice("Scale",
                "Same: one scale for all objects of an image, so they keep their sizes against each other, like a small " +
                "coin and a big chest.\n" +
                "Fill: each object fills its sprite on its own, up to the margin. For variants of one thing, like a label " +
                "in several colors, that were drawn a bit different in size. A shape a bit different from the sprite's " +
                "is stretched by up to 10% to fill it; one further off keeps its shape.",
                (int)settings.Scale, "Same", "Fill");

            bool fit = DrawSize();
            settings.Margin = Mathf.Clamp(EditorGUILayout.DelayedIntField(
                new GUIContent("Margin", "Empty pixels between the object and the edges of its sprite."), settings.Margin),
                0, Mathf.Min(settings.Width, settings.Height) / 2 - 1);
            settings.Pivot = PivotGrid(settings.Pivot);
            bool changed = EditorGUI.EndChangeCheck();
            if (fit) FitSize();
            else if (split) Refresh();
            else if (changed) Arrange();

            EditorGUILayout.Space();
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.None);

            bool canSave = CanSave();
            string noOverwrite = WhyNoOverwrite();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!canSave))
                {
                    if (GUILayout.Button(new GUIContent("Save as New", SaveAsNewTooltip()), GUILayout.Height(32))) Save(false);
                }

                using (new EditorGUI.DisabledScope(!canSave || noOverwrite != null))
                {
                    if (GUILayout.Button(new GUIContent("Overwrite", noOverwrite ?? OverwriteTooltip()), GUILayout.Height(32))) Save(true);
                }
            }

            if (Event.current.type == EventType.Repaint) settingsHeight = GUILayoutUtility.GetLastRect().yMax;
        }

        /// <summary>Draws the background tolerance of the shown image. Returns true when it was changed.</summary>
        bool DrawTolerance()
        {
            bool canChange = clean != null && clean.Background != BackgroundType.Transparent;
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(!canChange))
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Tolerance",
                    "How far a color may be from the background color and still be removed. Worked out for each image " +
                    "when it is added: higher for textured backgrounds like old paper. Raise it when bits of the " +
                    "background are left, lower it when edges of the objects disappear.\n" +
                    "With several images, each one has its own; this is the one of the image whose result is shown."));
                int current = canChange ? options[shown].Tolerance : BackgroundRemover.DefaultTolerance;
                int typed = Mathf.Clamp(EditorGUILayout.DelayedIntField(current, GUILayout.MinWidth(38)), 0, MaxTolerance);
                bool auto = GUILayout.Button(new GUIContent("Auto", "Back to the tolerance worked out for this image."),
                    EditorStyles.miniButton, GUILayout.Width(40));
                if (!canChange) return false;

                if (auto)
                {
                    // A field that is being edited would keep showing its old number.
                    GUI.FocusControl(null);
                    options[shown].Tolerance = -1;
                    return true;
                }

                if (typed == current) return false;
                options[shown].Tolerance = typed;
                return true;
            }
        }

        /// <summary>Draws the haze cleared from the shown image. Returns true when it was changed.</summary>
        bool DrawHaze()
        {
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(clean == null))
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Haze",
                    "Pixels fainter than this are removed (alpha, from 1 to 127). Worked out for each image: 8, or just " +
                    "above the faint haze some generators leave over a transparent background, which would make the " +
                    "objects bigger than they look. Raise it when a haze is left around the objects, lower it to keep " +
                    "more of a soft glow or shadow.\n" +
                    "With several images, each one has its own; this is the one of the image whose result is shown."));
                int current = clean != null ? clean.Haze : AlphaCleanup.DefaultHaze;
                int typed = Mathf.Clamp(EditorGUILayout.DelayedIntField(current, GUILayout.MinWidth(38)), 1, AlphaCleanup.MaxHaze);
                bool auto = GUILayout.Button(new GUIContent("Auto", "Back to the haze worked out for this image."),
                    EditorStyles.miniButton, GUILayout.Width(40));
                if (clean == null) return false;

                if (auto)
                {
                    // A field that is being edited would keep showing its old number.
                    GUI.FocusControl(null);
                    if (options[shown].Haze == 0) return false;
                    options[shown].Haze = 0;
                    return true;
                }

                if (typed == current) return false;
                options[shown].Haze = typed;
                return true;
            }
        }

        /// <summary>
        /// Draws how the shown image is split into sprites: by objects, or by a grid and its columns and rows.
        /// Returns true when it was changed.
        /// </summary>
        bool DrawSplit()
        {
            var imageOptions = clean != null ? options[shown] : null;
            using (new EditorGUI.DisabledScope(imageOptions == null))
            {
                bool grid = Choice("Split by",
                    "How the picture is split into sprites.\n" +
                    "Objects: each separate object is one sprite. For icons and other things that stand apart.\n" +
                    "Grid: the picture is split into equal cells, and everything in a cell is one sprite, also a shadow " +
                    "or sparks that don't touch the rest. For sprite sheets whose frames sit in a grid.\n" +
                    "With several images, each one has its own; this is the one of the image whose result is shown.",
                    imageOptions != null && imageOptions.Grid ? 1 : 0, "Objects", "Grid") == 1;
                if (imageOptions == null) return false;
                if (grid != imageOptions.Grid)
                {
                    imageOptions.Grid = grid;
                    return true;
                }

                if (!grid) return false;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent("Grid",
                        "Columns × rows of the grid the frames sit in. Worked out from the gaps between the frames. " +
                        "Change it when a frame is split in two, or two frames are joined."));
                    int columns = Mathf.Clamp(EditorGUILayout.DelayedIntField(imageOptions.Columns, GUILayout.MinWidth(38)), 1, MaxGridCells);
                    GUILayout.Label("×", GUILayout.ExpandWidth(false));
                    int rows = Mathf.Clamp(EditorGUILayout.DelayedIntField(imageOptions.Rows, GUILayout.MinWidth(38)), 1, MaxGridCells);
                    if (GUILayout.Button(new GUIContent("Auto", "Back to the grid worked out for this image."), EditorStyles.miniButton, GUILayout.Width(40)))
                    {
                        // A field that is being edited would keep showing its old number.
                        GUI.FocusControl(null);
                        imageOptions.Columns = imageOptions.Rows = 0;
                        return true;
                    }

                    if (columns == imageOptions.Columns && rows == imageOptions.Rows) return false;
                    imageOptions.Columns = columns;
                    imageOptions.Rows = rows;
                    return true;
                }
            }
        }

        /// <summary>Draws the width and height of the sprites. Returns true when Fit was pressed.</summary>
        bool DrawSize()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Size", "Width and height of each sprite, in pixels."));
                settings.Width = Mathf.Clamp(EditorGUILayout.DelayedIntField(settings.Width, GUILayout.MinWidth(38)), MinSize, MaxSize);
                GUILayout.Label("×", GUILayout.ExpandWidth(false));
                settings.Height = Mathf.Clamp(EditorGUILayout.DelayedIntField(settings.Height, GUILayout.MinWidth(38)), MinSize, MaxSize);

                using (new EditorGUI.DisabledScope(images.Count == 0))
                {
                    return GUILayout.Button(new GUIContent("Fit",
                        "Keeps the longer side and shrinks the other until only the margin is left around the objects. " +
                        "With several images, the size fits all of them."), EditorStyles.miniButton, GUILayout.Width(32));
                }
            }
        }

        /// <summary>The images to fix, as thumbnails: click one to see its result.</summary>
        void DrawImages(float width)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent(images.Count > 1 ? $"Images ({images.Count})" : "Images",
                    "The pictures to fix. Drag them into this window from the Project window, or select them there and " +
                    "choose Fix with Sprite Tidy from the right-click menu.\nClick a picture to see its result."));
                if (images.Count > 1 && GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.Width(48)))
                    SetImages(Array.Empty<Texture2D>());
            }

            // The last cell is the button that adds an image.
            int columns = Mathf.Max(1, Mathf.FloorToInt((width - ThumbnailGap) / (Thumbnail + ThumbnailGap)));
            int rows = images.Count / columns + 1;
            var box = GUILayoutUtility.GetRect(0, rows * (Thumbnail + ThumbnailGap) + ThumbnailGap, GUILayout.ExpandWidth(true));
            GUI.Box(box, GUIContent.none, EditorStyles.helpBox);

            for (int i = 0; i <= images.Count; i++)
            {
                var cell = new Rect(
                    box.x + ThumbnailGap + i % columns * (Thumbnail + ThumbnailGap),
                    box.y + ThumbnailGap + i / columns * (Thumbnail + ThumbnailGap),
                    Thumbnail, Thumbnail);

                if (i == images.Count) DrawAddButton(cell, box);
                else if (DrawThumbnail(cell, i)) break;
            }

            EditorGUILayout.Space();
        }

        /// <summary>Draws one image of the list. Returns true when it was removed.</summary>
        bool DrawThumbnail(Rect cell, int index)
        {
            var image = images[index];
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawTextureTransparent(cell, image, ScaleMode.ScaleToFit);
                if (index == shown && images.Count > 1) DrawOutline(cell, ShownColor, 2f);
            }

            removeStyle = removeStyle ?? new GUIStyle(EditorStyles.miniButton)
            {
                padding = new RectOffset(), margin = new RectOffset(), fixedHeight = 16f, alignment = TextAnchor.MiddleCenter,
            };
            if (GUI.Button(new Rect(cell.xMax - 16f, cell.y, 16f, 16f), new GUIContent("×", "Remove from the list"), removeStyle))
            {
                RemoveImage(index);
                return true;
            }

            if (GUI.Button(cell, new GUIContent("", FileName(image)), GUIStyle.none) && index != shown)
            {
                shown = index;
                Refresh();
            }

            return false;
        }

        void DrawAddButton(Rect cell, Rect box)
        {
            if (GUI.Button(cell, new GUIContent("+", "Pick an image")))
                EditorGUIUtility.ShowObjectPicker<Texture2D>(null, false, "", PickerId);

            if (images.Count > 0) return;
            hintStyle = hintStyle ?? new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.MiddleLeft };
            GUI.Label(new Rect(cell.xMax + Gap, cell.y, box.xMax - cell.xMax - 2 * Gap, cell.height),
                "Drag images here, or press + to pick one.", hintStyle);
        }

        /// <summary>Images dropped anywhere on the window are added to the list.</summary>
        void AcceptDroppedImages()
        {
            var e = Event.current;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;

            var dropped = DragAndDrop.objectReferences.Select(TextureOf).Where(t => t != null).ToList();
            if (dropped.Count == 0) return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                AddImages(dropped);
            }

            e.Use();
        }

        void AcceptPickedImage()
        {
            var e = Event.current;
            if (e.commandName != "ObjectSelectorClosed" || EditorGUIUtility.GetObjectPickerControlID() != PickerId) return;

            if (EditorGUIUtility.GetObjectPickerObject() is Texture2D picked) AddImages(new[] { picked });
            e.Use();
        }

        static int Choice(string label, string tooltip, int selected, params string[] options)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(label, tooltip));
                return GUILayout.Toolbar(selected, options);
            }
        }

        static Pivot PivotGrid(Pivot current)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Pivot",
                    "Where the object sits inside its sprite. The sprite pivot is set to the same point.\n" +
                    "Bottom: objects stand on the bottom edge, centered on their base.\n" +
                    "In a Sheet, the whole animation is placed this way."));

                using (new EditorGUILayout.VerticalScope(GUILayout.Width(84)))
                {
                    for (int row = 0; row < 3; row++)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            for (int column = 0; column < 3; column++)
                            {
                                var pivot = (Pivot)(row * 3 + column);
                                var content = new GUIContent("", ObjectNames.NicifyVariableName(pivot.ToString()));
                                if (GUILayout.Toggle(pivot == current, content, "Button", GUILayout.Width(26), GUILayout.Height(20)))
                                    current = pivot;
                            }
                        }
                    }
                }

                EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(current.ToString()), EditorStyles.miniLabel);
            }

            return current;
        }

        void DrawResult()
        {
            var area = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (images.Count == 0)
            {
                GUI.Label(area, "Drag images into this window to start.", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            area = new Rect(area.x + Gap / 2f, area.y + Gap / 2f, area.width - Gap, area.height - Gap);
            string label = images.Count > 1 ? "Result: " + FileName(ShownImage) : "Result";
            DrawAllHolesButton(new Rect(area.x, area.y, area.width, 16f));
            if (previews.Count == 1) DrawImage(area, label, previews[0], result[0].Sprites);
            else if (previews.Count > 1) DrawGrid(area, label);
        }

        /// <summary>
        /// The button above the result that clears the holes of all objects at once; it stays pressed while they all
        /// are, and pressed again keeps them all. Only with several objects: with one, its own button does the same.
        /// </summary>
        void DrawAllHolesButton(Rect header)
        {
            if (clean == null || clean.Background == BackgroundType.Transparent || clean.Parts.Count < 2 || settings.Mode == ImageMode.Single) return;

            var holes = options[shown].Holes;
            bool all = holes.Count == clean.Parts.Count;
            var content = new GUIContent(all ? "All holes cleared" : "Clear all holes", all
                ? "The background that showed through holes in the objects is removed in all of them. Press again to keep it in all of them."
                : "Remove the background that shows through holes in all objects, like the inside of a handle or the middle of a ring.");
            float width = HolesStyle.CalcSize(content).x;
            if (GUI.Toggle(new Rect(header.xMax - width, header.y, width, 16f), all, content, HolesStyle) == all) return;

            holes.Clear();
            if (!all) holes.AddRange(Enumerable.Range(0, clean.Parts.Count));

            // The previews are made again, so the rest of this frame can't draw them.
            Refresh();
            GUIUtility.ExitGUI();
        }

        GUIStyle HolesStyle => holesStyle = holesStyle ?? new GUIStyle(EditorStyles.miniButton)
        {
            padding = new RectOffset(5, 5, 0, 0), margin = new RectOffset(), fixedHeight = 16f, alignment = TextAnchor.MiddleCenter,
        };

        /// <summary>Several separate files: one small preview each.</summary>
        void DrawGrid(Rect area, string label)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 16f), label, EditorStyles.miniLabel);
            area.yMin += 18f;

            // In the Layout event the area is a 1 × 1 stand-in, so it is negative here. The square root of a negative
            // number is NaN, which becomes 0 columns on Apple silicon (and a huge negative number on Intel), and the
            // grid below then divides by zero. Nothing is drawn in Layout anyway.
            if (area.width < 1f || area.height < 1f) return;
            int columns = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(previews.Count * area.width / area.height)), 1, previews.Count);
            int rows = Mathf.CeilToInt((float)previews.Count / columns);
            float cell = Mathf.Min(area.width / columns, area.height / rows);
            for (int i = 0; i < previews.Count; i++)
            {
                var rect = new Rect(area.x + i % columns * cell, area.y + i / columns * cell, cell - 4f, cell - 4f);
                DrawFitted(rect, previews[i], result[i].Sprites, i);
            }
        }

        void DrawImage(Rect area, string label, Texture texture, IReadOnlyList<SpriteArea> sprites)
        {
            GUI.Label(new Rect(area.x, area.y, area.width, 16f), label, EditorStyles.miniLabel);
            area.yMin += 18f;
            DrawFitted(area, texture, sprites, 0);
        }

        /// <summary>
        /// Draws a texture over a checkerboard, with the sprite outlines and pivots marked and a Clear holes button on
        /// each sprite. The sprites show the objects from <paramref name="firstPart"/> on.
        /// </summary>
        void DrawFitted(Rect area, Texture texture, IReadOnlyList<SpriteArea> sprites, int firstPart)
        {
            float scale = Mathf.Min(area.width / texture.width, area.height / texture.height);
            var rect = new Rect(0, 0, texture.width * scale, texture.height * scale) { center = area.center };
            GUI.DrawTextureWithTexCoords(rect, Checker(), new Rect(0, 0, rect.width / 16f, rect.height / 16f));
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
            if (sprites == null) return;

            for (int i = 0; i < sprites.Count; i++)
            {
                // Texture y counts from the bottom; GUI y counts from the top.
                var sprite = sprites[i];
                var r = sprite.Rect;
                var outline = new Rect(rect.x + r.X * scale, rect.yMax - r.YMax * scale, r.Width * scale, r.Height * scale);
                if (sprites.Count > 1) DrawOutline(outline, CellColor);
                var pivot = new Vector2(outline.x + sprite.PivotX * outline.width, outline.yMax - sprite.PivotY * outline.height);
                EditorGUI.DrawRect(new Rect(pivot.x - 2f, pivot.y - 2f, 5f, 5f), PivotColor);
                DrawHolesButton(outline, firstPart + i);
            }
        }

        /// <summary>
        /// The button in the corner of an object's sprite that clears its holes; it stays pressed while they are
        /// cleared. In Single mode there is one sprite for all objects, so its button is for all of them.
        /// </summary>
        void DrawHolesButton(Rect sprite, int part)
        {
            // Without a background there is nothing to clear.
            if (clean == null || clean.Background == BackgroundType.Transparent || clean.Parts.Count == 0) return;

            var holes = options[shown].Holes;
            bool single = settings.Mode == ImageMode.Single;
            bool ticked = single ? holes.Count == clean.Parts.Count : holes.Contains(part);

            var content = new GUIContent(ticked ? "Holes cleared" : "Clear holes", ticked
                ? "The background that showed through holes in this object, like the inside of a handle, is removed. Press again to keep it."
                : "Remove the background that shows through holes in this object, like the inside of a handle or the middle of a ring.");

            // In a small cell, a shorter label; the pressed look still shows whether it is on.
            if (HolesStyle.CalcSize(content).x > sprite.width - 6f) content.text = "Holes";
            var button = new Rect(sprite.x + 3f, sprite.y + 3f, HolesStyle.CalcSize(content).x, 16f);
            if (GUI.Toggle(button, ticked, content, HolesStyle) == ticked) return;

            if (single)
            {
                holes.Clear();
                if (!ticked) holes.AddRange(Enumerable.Range(0, clean.Parts.Count));
            }
            else if (ticked)
            {
                holes.Remove(part);
            }
            else
            {
                holes.Add(part);
            }

            // The previews are made again, so the rest of this frame can't draw them.
            Refresh();
            GUIUtility.ExitGUI();
        }

        static void DrawOutline(Rect r, Color color, float width = 1f)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, width), color);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - width, r.width, width), color);
            EditorGUI.DrawRect(new Rect(r.x, r.y, width, r.height), color);
            EditorGUI.DrawRect(new Rect(r.xMax - width, r.y, width, r.height), color);
        }

        Texture2D ShownImage => shown < images.Count ? images[shown] : null;

        static string FileName(Object asset) => Path.GetFileName(AssetDatabase.GetAssetPath(asset));

        static bool InAssets(Object asset) => AssetDatabase.GetAssetPath(asset).StartsWith("Assets/", StringComparison.Ordinal);

        /// <summary>
        /// The image cleaned up, split by a grid if it is, with the holes of the ticked objects cleared. The slow part
        /// is done once for each image, tolerance and haze; the first time, it works out the image's tolerance, and the
        /// first time it is split by a grid, its columns and rows. Throws when the image can't be read.
        /// </summary>
        CleanImage CleanOf(int index)
        {
            var image = images[index];
            var imageOptions = options[index];
            if (!cleaned.TryGetValue(image, out var found) || found.tolerance != imageOptions.Tolerance || found.haze != imageOptions.Haze)
            {
                var source = SpriteTidyIO.Load(AssetDatabase.GetAssetPath(image));
                if (imageOptions.Tolerance < 0) imageOptions.Tolerance = BackgroundRemover.AutoTolerance(source);
                var objects = imageOptions.Haze > 0
                    ? SpriteFixer.Clean(source, imageOptions.Tolerance, imageOptions.Haze)
                    : SpriteFixer.Clean(source, imageOptions.Tolerance);
                found = (imageOptions.Tolerance, imageOptions.Haze, objects, SpriteFixer.GuessGrid(objects));
                cleaned[image] = found;
                framed.Remove(image);
            }

            var parts = found.clean;
            string holesFor = $"{parts.Parts.Count} objects";
            if (imageOptions.Grid)
            {
                if (imageOptions.Columns < 1 || imageOptions.Rows < 1) (imageOptions.Columns, imageOptions.Rows) = found.grid;
                if (!framed.TryGetValue(image, out var frames) || frames.columns != imageOptions.Columns || frames.rows != imageOptions.Rows)
                {
                    frames = (imageOptions.Columns, imageOptions.Rows, SpriteFixer.SplitGrid(found.clean, imageOptions.Columns, imageOptions.Rows));
                    framed[image] = frames;
                }

                parts = frames.frames;
                holesFor = $"{parts.Parts.Count} frames in {imageOptions.Columns} × {imageOptions.Rows}";
            }

            // Clear holes is kept by object number, so it no longer fits when other objects are found.
            if (imageOptions.HolesFor != holesFor)
            {
                imageOptions.Holes.Clear();
                imageOptions.HolesFor = holesFor;
            }

            return SpriteFixer.ClearHoles(parts, imageOptions.Holes);
        }

        /// <summary>Cleans up the shown image if that wasn't done yet, then lays out its result.</summary>
        void Refresh()
        {
            // A window saved by an older version has no options yet.
            while (options.Count < images.Count) options.Add(new ImageOptions());
            if (options.Count > images.Count) options.RemoveRange(images.Count, options.Count - images.Count);

            // Images may have been deleted.
            for (int i = images.Count - 1; i >= 0; i--)
            {
                if (images[i] != null) continue;
                images.RemoveAt(i);
                options.RemoveAt(i);
            }

            foreach (var gone in cleaned.Keys.Where(k => !images.Contains(k)).ToList())
            {
                cleaned.Remove(gone);
                framed.Remove(gone);
            }
            shown = Mathf.Clamp(shown, 0, Mathf.Max(0, images.Count - 1));

            clean = null;
            error = null;
            if (ShownImage != null)
            {
                try
                {
                    clean = CleanOf(shown);
                }
                catch (Exception e)
                {
                    error = e.Message;
                }
            }

            Arrange();
        }

        /// <summary>The fast step: scales and places the objects of the shown image with the current settings.</summary>
        void Arrange()
        {
            ClearPreviews();
            result = clean != null ? SpriteFixer.Arrange(clean, settings) : null;
            if (result != null)
                foreach (var output in result) previews.Add(SpriteTidyIO.ToTexture(output.Image));
            message = Describe();
            Repaint();
        }

        /// <summary>Shrinks the size to the objects of all images. Images that can't be read are left out, as when saving.</summary>
        void FitSize()
        {
            var readable = new List<CleanImage>();
            try
            {
                for (int i = 0; i < images.Count; i++)
                {
                    if (images.Count > 1) EditorUtility.DisplayProgressBar("Sprite Tidy", FileName(images[i]), (float)i / images.Count);
                    try
                    {
                        readable.Add(CleanOf(i));
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"Sprite Tidy skipped {FileName(images[i])}: it could not be read: {e.Message}");
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            (settings.Width, settings.Height) = SpriteFixer.FitSize(readable, settings);

            // A field that is being edited would keep showing its old number.
            GUI.FocusControl(null);
            Arrange();
            GUIUtility.ExitGUI();
        }

        string Describe()
        {
            var image = ShownImage;
            if (image == null) return null;

            // With several images, the message is about the one whose result is shown.
            string name = images.Count > 1 ? FileName(image) : null;
            if (clean == null) return $"{name ?? "This image"} could not be read: {error}";

            int count = clean.Parts.Count;
            if (count == 0) return name == null ? "No objects found in this image." : $"No objects found in {name}.";

            var imageOptions = options[shown];
            string background = clean.Background == BackgroundType.Solid ? "a plain"
                : clean.Background == BackgroundType.Checkerboard ? "a checkerboard"
                : "a transparent";
            string thing = imageOptions.Grid ? "frame" : "object";
            string found = name == null
                ? $"Found {Count(count, thing)} on {background} background."
                : $"Found {Count(count, thing)} in {name}, on {background} background.";

            string size = $"{settings.Width} × {settings.Height}";
            string makes;
            if (settings.Mode == ImageMode.Single)
                makes = $"Makes one sprite of {size}.";
            else if (settings.Output == OutputType.Separate)
                makes = $"Makes {Count(count, "file")} of {size}.";
            else
                makes = $"Makes {Count(count, "sprite")} of {size} in a {result[0].Image.Width / settings.Width} × {result[0].Image.Height / settings.Height} grid.";

            var lines = new List<string> { found };
            if (imageOptions.Haze == 0 && clean.Haze > AlphaCleanup.DefaultHaze)
                lines.Add($"A faint haze around the objects was removed: Haze is {clean.Haze}.");
            lines.Add(makes);
            if (settings.Mode == ImageMode.Multiple && cleaned.TryGetValue(image, out var objects))
            {
                var (columns, rows) = objects.grid;
                if (imageOptions.Grid && columns * rows == 1 && imageOptions.Columns * imageOptions.Rows == 1)
                    lines.Add("No grid of equal cells was found in this image. Set its columns and rows, or split it by Objects.");
                else if (!imageOptions.Grid && columns > 1 && objects.clean.Parts.Count > columns * rows)
                    lines.Add("Some frames seem to be in pieces, like a character and its shadow. To keep every frame whole, choose Split by Grid.");
            }

            if (clean.Background != BackgroundType.Transparent && imageOptions.Holes.Count == 0)
                lines.Add(settings.Mode == ImageMode.Multiple && count > 1
                    ? "To clear holes, like the inside of a handle, press Clear holes on the object, or Clear all holes above the result."
                    : "To clear holes, like the inside of a handle, press Clear holes on the object.");
            if (!InAssets(image)) lines.Add("The image must be in the Assets folder to save next to it.");
            else if (WhyNoOverwrite() is string noOverwrite) lines.Add(noOverwrite);
            return string.Join("\n", lines);
        }

        static string Count(int count, string thing) => count == 1 ? $"1 {thing}" : $"{count} {thing}s";

        string SaveAsNewTooltip()
        {
            if (images.Count > 1)
                return "Saves the results next to the images, with _fixed added to their names. The images themselves don't change.";
            if (result == null || result.Count == 0)
                return "Saves the result next to the image, with _fixed added to its name. The image itself doesn't change.";

            var files = SpriteTidySaver.OutputPaths(AssetDatabase.GetAssetPath(images[0]), result.Count).Select(Path.GetFileName).ToList();
            string names = files.Count == 1 ? files[0] : $"{files[0]} to {files[files.Count - 1]}";
            return $"Saves {names} next to the image. The image itself doesn't change.";
        }

        string OverwriteTooltip() => images.Count > 1
            ? "Replaces the images with their results. Their sprites keep their IDs, so scenes, prefabs and animations that use them keep working."
            : "Replaces the image with the result. Its sprites keep their IDs, so scenes, prefabs and animations that use them keep working.";

        /// <summary>Why the images can't be overwritten, or null when they can.</summary>
        string WhyNoOverwrite()
        {
            if (settings.Mode == ImageMode.Multiple && settings.Output == OutputType.Separate)
                return "Overwrite doesn't work with Separate, which makes several files from one image.";

            var other = images.FirstOrDefault(i => !SpriteTidySaver.CanOverwrite(AssetDatabase.GetAssetPath(i)));
            if (other == null) return null;
            return images.Count == 1
                ? "Overwrite only works with PNG images."
                : $"Overwrite only works with PNG images, and {FileName(other)} is not one.";
        }

        /// <summary>
        /// With one image, whether it can be saved. With several, each one is checked when saving,
        /// and the ones that can't be saved are skipped.
        /// </summary>
        bool CanSave() => images.Count > 1 || (images.Count == 1 && result != null && result.Count > 0 && InAssets(images[0]));

        /// <summary>Asks before overwriting, unless the user chose not to be asked again.</summary>
        bool ConfirmOverwrite()
        {
            if (EditorPrefs.GetBool(DontAskBeforeOverwrite)) return true;

            int answer = EditorUtility.DisplayDialogComplex(
                images.Count == 1 ? $"Overwrite {FileName(images[0])}?" : $"Overwrite {images.Count} images?",
                (images.Count == 1 ? "The image is replaced with the result. " : "The images are replaced with their results. ") +
                "The original can't be brought back, unless you use version control.",
                "Overwrite", "Cancel", "Don't Ask Again");

            // Don't Ask Again overwrites too.
            if (answer == 2) EditorPrefs.SetBool(DontAskBeforeOverwrite, true);
            return answer != 1;
        }

        void Save(bool overwrite)
        {
            if (overwrite && !ConfirmOverwrite()) return;

            var written = new List<string>();
            var skipped = new List<string>();
            try
            {
                for (int i = 0; i < images.Count; i++)
                {
                    if (images.Count > 1) EditorUtility.DisplayProgressBar("Sprite Tidy", FileName(images[i]), (float)i / images.Count);
                    string problem = SaveImage(i, overwrite, written);
                    if (problem != null) skipped.Add($"{FileName(images[i])}: {problem}.");
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            foreach (string line in skipped) Debug.LogWarning("Sprite Tidy skipped " + line);
            if (written.Count > 0) EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(written[0]));

            string done = (overwrite ? "Overwrote " : "Saved ") + (written.Count == 1 ? Path.GetFileName(written[0]) : $"{written.Count} files");
            if (skipped.Count > 0) done += $"\nSkipped {Count(skipped.Count, "image")}, see the Console";
            ShowNotification(new GUIContent(done));

            if (overwrite) Refresh();
            GUIUtility.ExitGUI();
        }

        /// <summary>Fixes one image and saves it. Returns why it was skipped, or null when it was saved.</summary>
        string SaveImage(int index, bool overwrite, List<string> written)
        {
            var image = images[index];
            if (!InAssets(image)) return "it is not in the Assets folder";

            CleanImage cleanImage;
            try
            {
                cleanImage = CleanOf(index);
            }
            catch (Exception e)
            {
                return "it could not be read: " + e.Message.TrimEnd('.');
            }

            var outputs = SpriteFixer.Arrange(cleanImage, settings);
            if (outputs.Count == 0) return "no objects were found in it";

            string path = AssetDatabase.GetAssetPath(image);
            if (overwrite)
            {
                SpriteTidySaver.Overwrite(path, outputs[0]);

                // The image has no background now: its tolerance is worked out again, and it has no holes to clear.
                // A sheet is still split by a grid, but its cells are new.
                cleaned.Remove(image);
                framed.Remove(image);
                options[index] = new ImageOptions { Grid = options[index].Grid };
                written.Add(path);
            }
            else
            {
                written.AddRange(SpriteTidySaver.Save(path, outputs));
            }

            return null;
        }

        void ClearPreviews()
        {
            foreach (var texture in previews)
                if (texture != null) DestroyImmediate(texture);
            previews.Clear();
        }

        Texture2D Checker()
        {
            if (checker != null) return checker;
            checker = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
            };
            var light = new Color32(204, 204, 204, 255);
            var dark = new Color32(160, 160, 160, 255);
            checker.SetPixels32(new[] { light, dark, dark, light });
            checker.Apply(false);
            return checker;
        }
    }
}
