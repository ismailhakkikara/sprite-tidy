# Changelog

All notable changes to this package are documented in this file.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.7.0] - 2026-12-04

### Added

- Haze: pixels fainter than this are removed. It used to be fixed at 8. Now it is worked out for each image when it
  is cleaned up: some generators that make the background transparent leave a faint haze over much of the picture,
  alpha up to about 20, that you can hardly see. Next to an object it counted as the object's glow and made its
  sprite up to 3% of the image bigger on every side, so the object had more empty space around it than the others,
  also with Scale Fill. When such a haze covers the picture away from the objects, it is removed now. It can be changed
  by hand; **Auto** goes back to the worked-out value.
- `AlphaCleanup.AutoHaze`, `SpriteFixer.Clean` with a haze, and `CleanImage.Haze`.

## [0.6.0] - 2026-12-04

### Added

- Scale: **Same** gives all objects of an image one scale, as before. **Fill** makes each object fill its sprite on
  its own, up to the margin. It is for variants of one thing that a generator drew a bit different in size, like a
  label in several colors: with one scale, the smaller ones got more empty space around them, so no setting gave them
  all the same margin. An object whose shape is a bit different from the sprite's is stretched by up to 10% to fill
  it; one whose shape is further off keeps it and is placed at the pivot. In a Sheet, Fill doesn't line up the frames.
- `FixSettings.Scale` and `Scaling`.

## [0.5.2] - 2026-12-02

### Fixed

- In a Sheet lined up at the Bottom or Top, a frame jumped sideways when something other than the feet reached its
  bottom rows, like a sword, a slash or a shadow: the middle of those rows was kept in place. Sideways, frames are now
  lined up on their bulk, the columns where most of the body is, starting from that middle.

## [0.5.1] - 2026-12-01

### Fixed

- A speck of a few pixels left from the background, like a crease in a fake checkerboard, joined a nearby object and
  showed as a dot in its sprite. Such specks are dropped now.

## [0.5.0] - 2026-12-01

### Added

- Tolerance: how far a color may be from the background color and still be removed. It used to be fixed at 40.
  Now it is worked out for each image when it is added, so textured backgrounds like old paper are removed too
  (up to 50), and it can be changed by hand. **Auto** goes back to the worked-out value.
- Clear holes: a button in the corner of each object in the result. Pressed, the background that shows through holes
  in the object, like the inside of a handle or the middle of a ring, is removed on any background; before, only holes
  that showed a checkerboard were removed. Only closed areas with nearly the background's average color go, so
  highlights stay, also on silver armor that is close to the color of the paper. Off by default. **Clear all holes**,
  above the result, presses it for all objects at once, and pressed again releases them all.
- Split by Grid, for sprite sheets whose frames sit in a grid of equal cells: everything in a cell becomes one frame,
  also pieces that don't touch the rest, like the shadow under a jumping character or the sparks of an explosion.
  Before, each of them became an object of its own, so the sheet had more frames and rows than the source. The columns
  and rows are worked out from the gaps between the frames, and can be changed; **Auto** goes back to them. When frames
  seem to be in pieces, the window suggests it. Split by Objects works as before.
- `BackgroundRemover.AutoTolerance`, `SpriteFixer.ClearHoles`, and `SpriteFixer.Clean` and `BackgroundRemover.Remove`
  with a tolerance. `CleanImage` now also has the background colors, their average and the tolerance.
- `SpriteFixer.SplitGrid`, `SpriteFixer.GuessGrid` and `ObjectFinder.FindFrames`.

### Fixed

- Bits of background were left in narrow gaps between parts of an object, like between a plume and a helmet or an arm
  and the body: generators draw the background there lighter, nearly white, beyond the tolerance. Such gaps, closed
  in by the object's outline, are removed now. So are small specks of the background left just beyond the tolerance,
  which joined the nearest object and made it look bigger.

### Changed

- `SpriteFixer.Fix`, `SpriteFixer.Clean` and `BackgroundRemover.Remove` use the tolerance `AutoTolerance` chooses
  instead of always 40. For plain colors and clean checkerboards it is still 40.
- Because `SpriteFixer.Clean` now has two overloads, `images.Select(SpriteFixer.Clean)` no longer compiles; write
  `images.Select(image => SpriteFixer.Clean(image))`.

## [0.4.1] - 2026-12-01

### Fixed

- On Macs with Apple silicon, Separate with several objects logged a DivideByZeroException over and over, and the
  results could fail to show.

## [0.4.0] - 2026-11-02

### Added

- Sprites don't have to be square: Size now has a width and a height, each from 2 to 4096 pixels. A line can be
  512 × 36 instead of having empty space above and below it.
- Fit: keeps the longer side and shrinks the other until only the margin is left around the objects. With several
  images, the size fits all of them.

### Changed

- `FixSettings.Size` is replaced by `FixSettings.Width` and `FixSettings.Height`. Code that sets `Size` must now set
  both.

## [0.3.0] - 2026-10-28

### Changed

- New name: the package is now `com.ismailhakkikara.spritetidy`, at https://github.com/ismailhakkikara/sprite-tidy,
  and its code is in the `IsmailHakkiKara.SpriteTidy` namespace. They were `com.melloblack.spritetidy` and
  `MelloBlack.SpriteTidy`. To update, replace the `com.melloblack.spritetidy` line in `Packages/manifest.json` with
  `"com.ismailhakkikara.spritetidy": "https://github.com/ismailhakkikara/sprite-tidy.git?path=/Packages/com.ismailhakkikara.spritetidy"`.

## [0.2.0] - 2026-10-28

### Added

- Overwrite: replaces the image itself with the result, so scenes, prefabs and animations that already use it keep
  working. The old Fix button is now Save as New.
- Several images at once: select them in the Project window and choose Fix with Sprite Tidy, or drag them into the
  window. Click an image to see its result; all of them are saved with the same settings.

### Changed

- Sprites cut some other way before, in the Sprite Editor for example, keep their names and IDs when the image is
  fixed again.

## [0.1.1] - 2026-10-28

### Added

- Margin: empty pixels between the object and the edges of its sprite, 8 by default. It used to be fixed at
  1/64 of the size, which is the same at the default size of 512. In a sheet it also keeps neighboring sprites
  from bleeding into each other.

## [0.1.0] - 2026-10-28

First release.

### Added

- Sprite Tidy window with Mode (Single or Multiple), Output (Sheet or Separate), Line up (Bottom, Center or Top,
  for sheets), Size and Pivot, and a preview of the result to the right of the settings or below them, whichever
  shows it bigger.
- Background removal for plain colors and fake checkerboards (also dark ones whose two colors are nearly the same),
  with removal of holes and un-blending of soft edges.
- Alpha cleanup: nearly opaque pixels become fully opaque and faint haze is removed.
- Object finding: each separate object in reading order, with loose bits and faint glows given to the nearest object.
- One shared scale for all objects. In a Sheet, frames are lined up and placed together at the pivot, so they keep
  the same size and position whatever pivot is chosen.
- Results are saved next to the original with a `_fixed` suffix and imported as sprites with High Quality compression,
  which keeps the smooth shading of generated art; saving again keeps the sprite IDs.
- `SpriteFixer` and `SpriteTidySaver` for doing the same from code.

[Unreleased]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.5.2...v0.6.0
[0.5.2]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.5.1...v0.5.2
[0.5.1]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.5.0...v0.5.1
[0.5.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/ismailhakkikara/sprite-tidy/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/ismailhakkikara/sprite-tidy/releases/tag/v0.1.0
