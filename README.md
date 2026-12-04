# Sprite Tidy

[![openupm](https://img.shields.io/npm/v/com.ismailhakkikara.spritetidy?label=openupm&registry_uri=https://package.openupm.com)](https://openupm.com/packages/com.ismailhakkikara.spritetidy/)

A Unity editor tool that cleans up AI-generated sprites so they are ready to use.

Images from ChatGPT and other image generators rarely come out consistent:

- canvas sizes vary (1024×1024, 1536×1024, 1254×1254, …)
- margins differ from one image to the next, and the object is not centered
- the background is not transparent: a plain color, or a fake checkerboard painted into the image
- "transparent" images are not quite opaque either: most of their solid pixels have alpha 250–253, so sprites are a little see-through
- in sprite sheets, frames move around and change size from one frame to the next

Sprite Tidy fixes these inside the Unity Editor. Your original file is only changed if you choose to overwrite it.

> **Status:** v0.6.0. Images that Sprite Tidy handles badly are very welcome in the issues.

## Usage

Open **Window → Sprite Tidy**, or select one or more images in the Project window, right-click and choose
**Fix with Sprite Tidy**.

| Setting | What it does |
|---|---|
| **Images** | The pictures to fix. Drag them into the window, or press **+** to pick one. Click a picture to see its result. All of them are fixed with the same settings, except Tolerance, Haze and Split by, which each one has its own of. |
| **Tolerance** | How far a color may be from the background color and still be removed. Worked out for each image when it is added: 40 for plain colors and checkerboards, up to 50 for textured backgrounds like old paper. Raise it when bits of the background are left, lower it when edges of the objects disappear. **Auto** goes back to the worked-out value. |
| **Haze** | Pixels fainter than this are removed (alpha, from 1 to 127). Worked out for each image: 8, or just above the faint haze that some generators leave over a transparent background, which would make the objects bigger than they look, with more empty space around them. Raise it when a haze is left around the objects, lower it to keep more of a soft glow or shadow. **Auto** goes back to the worked-out value. |
| **Mode** | **Single**: the picture shows one object. **Multiple**: it shows several, like a sprite sheet. |
| **Split by** | Only for Multiple. **Objects**: each separate object is one sprite; good for icons. **Grid**: for sprite sheets whose frames sit in a grid of equal cells. Everything in a cell is one sprite, also pieces that don't touch the rest, like the shadow under a jumping character or the sparks of an explosion. The columns × rows of the grid are worked out from the gaps between the frames; change them when a frame is split in two or two frames are joined. **Auto** goes back to the worked-out grid. |
| **Output** | Only for Multiple. **Sheet**: one texture with the objects in a grid of equal cells, in the same rows as the source. Made for animations: the frames are lined up, so they don't move from one frame to the next. **Separate**: one file for each object; good for icons. To pack separate sprites into one texture for performance, add them to a Unity [Sprite Atlas](https://docs.unity3d.com/Manual/sprite/atlas/atlas-landing.html). |
| **Line up** | Only for Sheet, with Scale Same: which part of every frame stays in the same place. **Bottom**: the base, for things that stand on the ground. **Center**: the middle, for things that spin or grow from their middle. **Top**: the top, when effects appear below the object. |
| **Scale** | **Same**: one scale for all objects of an image, so they keep their sizes against each other, like a small coin and a big chest. The biggest object fills its sprite. **Fill**: each object fills its sprite on its own, up to the margin. For variants of one thing, like a label or a button in several colors, that were drawn a bit different in size: with Same, the smaller ones get more empty space around them. An object whose shape is a bit different from the sprite's is stretched by up to 10% to fill it; one whose shape is further off keeps it and is placed at the pivot. In a Sheet, Fill doesn't line up the frames. |
| **Size** | Width and height of each sprite, in pixels. 512 × 512 by default. Sprites don't have to be square: a line can be 512 × 36. **Fit** keeps the longer side and shrinks the other until only the margin is left around the objects. With several images, the size fits all of them. |
| **Margin** | Empty pixels between the object and the edges of its sprite. 8 by default. In a Sheet this also keeps neighboring sprites from bleeding into each other. |
| **Pivot** | Where the object sits inside its sprite; the sprite pivot is set to the same point. **Bottom** makes objects stand on the bottom edge, centered on their base. In a Sheet with Scale Same, the whole animation is placed this way. |

The result is shown to the right of the settings, or below the buttons when the window is tall and narrow,
with the pivot of each sprite marked in red.

Background that shows through a hole in an object, like the inside of a handle or the middle of a ring, is removed
when it is a checkerboard. On plain and textured backgrounds a closed area of the background color may be part of the
art, so it is kept. To remove it anyway, press **Clear holes** in the corner of the object in the result; it stays
pressed and reads **Holes cleared**. **Clear all holes**, above the result, does the same for all objects at once.
Closed areas inside the object that have the background's color are removed, and lighter or darker parts of the
object, like highlights, stay. Each image remembers which objects have their holes cleared, until a new tolerance or
grid finds other objects. Then save it with one of the two buttons:

- **Save as New** saves the result next to the image, with `_fixed` added to the name (`chest_fixed.png`, or
  `chest_fixed_01.png`, `chest_fixed_02.png`, … for Separate). The image itself doesn't change. Saving again
  overwrites the same files.
- **Overwrite** replaces the image itself with the result. Use it for an image that is already used in scenes, prefabs
  or animations: they keep working. The original can't be brought back, unless you use version control. It works with
  PNG images, and not with Separate, which makes several files from one image.

Either way the result is imported as sprites, and sprites that were there before keep their IDs, so whatever uses
them keeps working. (If the Mode changes from Single to Multiple or back, the old sprites are replaced by new ones.)

## What happens to the image

1. **The background is removed.** Sprite Tidy finds out whether the image is already transparent, has a plain
   background, or has a fake checkerboard (light or dark, even when its two colors are nearly the same). Holes that show
   the checkerboard, like the middle of a ring, are removed too, and soft edges are un-blended so no white or dark halo is left.
   So is the lighter background generators draw in narrow gaps of an object, like between a plume and a helmet, and
   specks of the background left just beyond the tolerance.
2. **Alpha is cleaned up.** Nearly opaque pixels become fully opaque; haze you can hardly see is removed.
3. **Objects are found.** Each separate object is found in reading order. Loose bits like sparkles join the object they
   belong to, faint glows go to the nearest object, and stray specks are dropped. In Single mode everything stays one object.
   With Split by Grid, everything in a cell of the grid is one frame, and the rows of the grid are kept.
4. **Objects are scaled and placed.** With Scale Same, all objects share one scale, so none grows or shrinks against
   the others; with Fill, each one fills its sprite on its own. In a Sheet with Same, the frames are first lined up
   (with Bottom, on the bottom of each frame, and sideways on its bulk, the columns where most of the body is, so a
   sword or a slash that reaches the ground doesn't move it); then the whole animation is scaled to fit and placed at
   the pivot. So a chest stays in place even when its lid opens or sparkles appear on one side. In Separate and
   Single, and with Fill, each object is placed at the pivot on its own.

## Installation

Requires Unity 2022.3 or newer.

### From OpenUPM

Installed this way, the Package Manager shows when there is a new version, and updates it with one click.

1. Open **Edit → Project Settings → Package Manager** and add a scoped registry:
   - **Name:** `OpenUPM`
   - **URL:** `https://package.openupm.com`
   - **Scope(s):** `com.ismailhakkikara`
2. In the Package Manager, open **My Registries**, select **Sprite Tidy** and press **Install**.

Or, with the [OpenUPM CLI](https://openupm.com/docs/getting-started-cli.html): `openupm add com.ismailhakkikara.spritetidy`

### From the git URL

In the Package Manager, choose **+ → Add package from git URL…** and enter:

```
https://github.com/ismailhakkikara/sprite-tidy.git?path=/Packages/com.ismailhakkikara.spritetidy#v0.6.0
```

The tag at the end (`#v0.6.0`) is the version. The Package Manager can't see new versions of a git package, so to
update, change the tag in `Packages/manifest.json` to the [latest release](https://github.com/ismailhakkikara/sprite-tidy/releases).

### From code

```csharp
using IsmailHakkiKara.SpriteTidy;
using IsmailHakkiKara.SpriteTidy.Core;

var settings = new FixSettings { Mode = ImageMode.Multiple, Output = OutputType.Sheet, Width = 256, Height = 256, Pivot = Pivot.Bottom };
var images = SpriteFixer.Fix(SpriteTidyIO.Load("Assets/Art/chest.png"), settings);
SpriteTidySaver.Save("Assets/Art/chest.png", images);
```

`Fix` and `SpriteFixer.Clean` choose the tolerance with `BackgroundRemover.AutoTolerance`. To set it yourself, clean
up first with `SpriteFixer.Clean(source, tolerance)` and lay out with `SpriteFixer.Arrange(clean, settings)`. To split
a sheet by a grid, put `SpriteFixer.SplitGrid(clean, columns, rows)` in between; `SpriteFixer.GuessGrid(clean)` works
out the columns and rows.

## Development

This repository is a Unity 6 (6000.0) project used to build and test the package, which lives in
[`Packages/com.ismailhakkikara.spritetidy`](Packages/com.ismailhakkikara.spritetidy). The package itself supports Unity 2022.3 and newer.

Run the tests from **Window → General → Test Runner → EditMode**. To try the window on your own images, put them in
`Assets/LocalSamples`, which git ignores. To fix a whole folder of images outside the project, run:

```
Unity -batchmode -quit -projectPath . -executeMethod SampleBatch.Run -sampleIn <folder> -sampleOut <folder> [-pivot Bottom]
```

For each image it writes the sheet and an "onion skin" of all frames on top of each other: frames that move around
show up as doubled edges.

## Contributing

Issues and pull requests are welcome. If you have AI-generated images that Sprite Tidy handles badly,
please attach them to an issue: real examples make the best test cases.

## License

[MIT](LICENSE)
