# GeoTagNinja.Tests

Pure-logic tests. No image files, no ExifTool process, no SQLite, no UI — they run in about 150 ms
and touch nothing on your machine.

## Running them

In Visual Studio: Test Explorer, as normal.

From a shell, from the repo root:

```powershell
dotnet test GeoTagNinja.Tests\GeoTagNinja.Tests.csproj
```

or, as the VS Code task does, build with `powershell -File .vscode\msbuild.ps1 -Action Build` and then
`-Action Test` (`dotnet test --no-build --no-restore` against that build). All three projects are SDK style, so
plain `dotnet build` and `dotnet test` work too. A Release build of the test project runs the tests as part of
the build (`RunTestsOnRelease`), which is how the installer build gets its "tests must pass" gate.

## What they cover, and why

Every value-handling fixture is a `[TestFixtureSource]` over the seven cultures in `Cultures.cs` — `en-US`, `en-GB`,
`es-AR`, `fi-FI`, `ja-JP`, `ar-SA`, `th-TH` — so each test runs once per locale. They are chosen to break every assumption
the code has historically made: month-first vs day-first vs year-first dates, dot vs comma decimals, non-breaking-space
grouping, Arabic digits and the Buddhist year. (There used to be thirteen; the extra six never caught anything the seven
did not.) Logic that cannot depend on the locale does not use the matrix.

| Fixture | Guards against |
| --- | --- |
| `DateValueTests` | A timestamp meaning something different depending on where the user lives. Covers both ExifTool date layouts, so parsing no longer depends on `.ExifTool_config` having been found. |
| `NumericValueTests` | A decimal being misread. See below. |
| `MetadataRoundTripTests` | The two reported field bugs, expressed end-to-end through `DirectoryElement`: an inserted create-date, and a typed coordinate/altitude, reaching ExifTool unchanged. |
| `TagTransformationTests` | The per-tag clean-up of raw ExifTool output — rationals, units, the "35 mm equivalent" phrasing. |
| `FavouriteMatcherTests` (and `FavouriteGroupingTests`) | Deciding which favourite a photo is in: distance, the south/west sign convention, nearest-wins, and a favourite's text position being read the same under every locale. Wrong here means photos relabelled (or, with Snap, moved) to the wrong place. |
| `ReadPipelineParityTests` | The track-file reader drifting away from the file reader again. They were separate implementations of the same transformations until they were merged; these assert both entry points give the same typed values for the same tags. |
| `VideoTagTests` | Video clips: the location and dates read from the QuickTime tags ExifTool reports (Samsung and iPhone-style clips, a zero create date, photo tags still winning), the video extension helper, and that the folder scan only sees video when the setting is on. |
| `VideoFrameProviderTests` | Which ffmpeg the Settings path points at (a file, a folder, quoted, missing, junk characters), that a file that is not ffmpeg is not taken for one, and the fallback order (invalid ffmpeg to the platform thumbnail to nothing). No ffmpeg is run. |
| `VideoLocationArgumentsTests` | The ExifTool arguments for a video's location: the `lat, lon[, alt]` text is invariant in every locale, both QuickTime atoms are written, a coordinate not staged is kept from the file, imperial altitude goes in as metres, a removed value is not resurrected, removal clears everything, which attributes can go into a video's XMP (and that only their XMP tags are kept), and dates and EXIF-only values are flagged instead of written. |
| `InstallerLanguageCoverageTests` | The WiX installer's `Files.wxs` losing the `**\GeoTagNinja.Core.resources.dll` wildcard that ships every translation (without it the installed app offers English only). Reads `Files.wxs` as text (one of the few tests that touch a source file). |
| `InstallerRequiredFilesTests` | A file the app cannot run without (`GeoTagNinja.Setup/RequiredFiles.txt`: `GeoTagNinja.runtimeconfig.json`, SQLite's native DLLs, Skia, Magick, LibRaw, WebView2 loader, `map.html`) missing from the build output, or `Files.wxs` no longer shipping root DLLs by wildcard. The build-output check is skipped when the app has not been built for the running configuration. |

## The bug these found on day one

`NumberStyles.Any` includes `AllowThousands`, and the invariant group separator is a comma. So

```csharp
double.Parse("5,4", NumberStyles.Any, CultureInfo.InvariantCulture)  // == 54
```

.NET does not validate group sizes, so `-33,8688` was accepted as `-338688`. A user whose decimal
separator is a comma — Hungary, Argentina, most of continental Europe — typing a latitude got it out
by four orders of magnitude, silently, with the photo landing in the wrong hemisphere.

The fix is `AttributeValueFormatter.MachineNumberStyles`, which is `NumberStyles.Float` precisely so
that grouping is *not* accepted: `5,4` now fails the invariant parse and falls through to being read
in the user's own culture, which is what they meant. ExifTool never emits digit grouping, so nothing
legitimate is lost.

## Adding to these

Put new value-handling tests in a `[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]`
fixture rather than a plain one. The cost is nil and it is the single highest-value axis for this
application.

Internals are visible here via `InternalsVisibleTo` in `Properties/AssemblyInfo.cs`, so `internal`
helper classes can be tested directly without being made public.
