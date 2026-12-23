# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

GeoTagNinja 2.0 is a Windows photo geotagger on **Avalonia and .NET 10** (`net10.0-windows10.0.17763.0`, Windows 10 version 1809 and newer, x64, `LangVersion` preview). It reads and writes metadata through a long-running ExifTool process. This is the `avalonia-port` branch. The WinForms app (1.x, .NET Framework 4.8, Windows 7+) lives on `master`, which gets one last release (1.20) and is then frozen; its code is gone from this branch (it stays in git history and on `master`). Do not propose bringing WinForms back or a .NET Framework build here. Do not use Avalonia Accelerate components (WebView, TreeDataGrid and so on): the free Community licence does not include them.

Bugs found here in shared logic (Core) that master still has are backfilled to master **by hand** (never merge master into this branch, never the other way round).

## Build and test

Three SDK-style projects are in `GeoTagNinja.sln`: `GeoTagNinja` (the app; its exe is `GeoTagNinja.exe`), `GeoTagNinja.Core` (UI-free library) and `GeoTagNinja.Tests` (NUnit). `GeoTagNinja.Setup` (WiX) is built separately.

```powershell
powershell -File .vscode\msbuild.ps1 -Action Restore
powershell -File .vscode\msbuild.ps1 -Action Build        # Debug x64
powershell -File .vscode\msbuild.ps1 -Action Test
powershell -File .vscode\msbuild.ps1 -Action Run
powershell -File .vscode\msbuild.ps1 -Action Installer    # Release build + tests + the MSI

dotnet test GeoTagNinja.Tests\GeoTagNinja.Tests.csproj --filter "FullyQualifiedName~DateValueTests"   # one fixture (after a build)
```

- Plain `dotnet build` / `dotnet test` work as well; `msbuild.ps1` finds Visual Studio's MSBuild through `vswhere` and is what the VS Code tasks use.
- Build output goes to `%LOCALAPPDATA%\build\GeoTagNinja\<project>\bin|obj\` (see `Directory.Build.props`), not the repo, because the repo lives on Google Drive. The exe is at `%LOCALAPPDATA%\build\GeoTagNinja\GeoTagNinja\bin\Debug\net10.0-windows10.0.17763.0\win-x64\GeoTagNinja.exe`.
- A Release build of the test project runs the tests (`RunTestsOnRelease`).
- There is no CI and no lint step. A green Debug and Release build, passing tests, and a launch check are the regression signal.
- The installer is framework-dependent: it checks for the .NET 10 runtime and does not bundle it.

## Architecture

Folders map one-to-one onto namespaces inside each project. Moving a file means changing its namespace too. `project-layout.md` has the full map, and `development-notes.md` has how-tos and known loose ends.

- **`GeoTagNinja.Core/Model/`** is the domain, independent of display. `DirectoryElement` is one file with its attributes and pending edits. `DirectoryElementCollection` is the browsed folder and drives the ExifTool read pass. `SourcesAndAttributes` maps ExifTool tags to attributes and their CLR types. `ExifToolWrapper` is the `stay_open` ExifTool process.
- **`GeoTagNinja.Core/Helpers/`** is organised by subject: `Exif/` (read, write, track files), `Data/` (SQLite settings and in-memory DataTables), `Geo/`, `Map/`, `Update/`, `Startup/`, `UI/` (`UiServices`/`IUiHost`: what Core asks of a window) and others.
- **`GeoTagNinja/`** is the application: windows (`Views/`, `MainWindow`), view models, `Services/UiHost` (the `IUiHost` implementation), themes. Windows own layout and event wiring only. Logic that another window might need belongs in Core or a view model, where it can be tested.

### Value pipeline (read `architecture-values.md` before touching value code)

ExifTool raw tag strings go through `ExifTagSetParser`, then `TagsToModelValueTransformations`, then `AttributeValueFormatter.TryParse`, and become typed CLR values (DateTime, double, int, string) held in the model. They only become text again at the edges, through `AttributeValueFormatter.Format(value, ValueFormatContext)`. The contexts are `Display`, `RoundTrip` (invariant, for text this app re-parses) and `ExifTool`.

- Photos and GPX-track sidecars both use `ExifTagSetParser`. Do not add a second reader.
- Never re-parse a value you rendered as text. Pass the typed value through. A per-culture allow-list is always the wrong fix.
- Numbers are deliberately invariant in all contexts, including `Display`.
- `DirectoryElement` keeps up to four versions per attribute (`Original`, `Stage1…`, `Stage2…`, `Stage3ReadyToWrite`). The newest-first ordering lives only in `DirectoryElement.VersionsNewestFirst`.
- `GPSAltitude` is held in the user's display unit. `T2M_Altitude` converts on read and `WriteSaveToFile` converts back on write.
- The blank sentinel for strings is `"-"` (`NullEquivalents.StringGeneric` in `Model/`). `WriteSaveToFile` maps it to empty so it is never written to a file.

### Known structural debt

- `HelperVariables` holds about 50 mutable statics for settings, session state and paths (and `DirectoryElements`, `AppLanguage`, `FolderName`, `FlatMode` are reached through it from Model and Helpers).
- The in-app Help (`help.md`) and the release notes are English only; interface text is localised.

## Conventions

- **Every argument is passed by name** (`value:`, `path1:`), literals included. `GeoTagNinja.sln.DotSettings` enforces this, not the compiler.
- Source files (`.cs`, `.axaml`, `.resx`) are **UTF-8 with BOM and CRLF** (Markdown and `.csproj` are LF). `sed -i` and most heredocs write LF, so re-encode after editing that way.
- Adding a checkbox to `Settings` touches four places: the control in `SettingsWindow.axaml` and its `SettingsViewModel` property, a caption in `Resources/Languages/Strings.resx`, a `UserSetting…` static plus its mapping in `AppStartup.AppStartupApplyDefaults`, and the code that reads it. See `development-notes.md`.
- Every change also updates `changelog.md` (except a fix for a bug that never shipped in a release), the relevant root-level docs (`*.md`), and the code comments. A user-visible feature, menu, setting or shortcut change also updates the in-app Help text, `GeoTagNinja.Core/Helpers/Help/help.md` (see `development-notes.md`, "Keeping the Help current"). Skim `readme.md` and fix or flag anything badly stale. On this branch `changelog.md` lists only what is new or different compared with the last WinForms release (1.20, on `master`), not what both have.
- **Translations follow the English strings.** **All user-visible text is localised: no hard-coded English in windows** (use a `Strings.resx` key with an English fallback; the release notes and `help.md` are the exceptions). Any language that has a `Strings.<code>.resx` stub must be complete if it is among the roughly 30 most-spoken languages (don't spend effort on languages almost nobody uses; the maintainer can name exceptions, Hungarian being one). When a string in `Strings.resx` is added or its English meaning changes, translate or re-translate it in every such language. **Never overwrite a translation that already exists** (including one from a Weblate translator, e.g. Polish rendering the brand "BuyMeACoffee" literally) unless the English behind it changed: a language that is behind or untouched for long (Chinese was at 59%) still gets its *missing* strings filled in, but its existing strings stay as they are. To save tokens, bulk translation can be handed to a Haiku subagent (`Agent` with `model: "haiku"`), with the missing English keys and the placeholder rules in the brief; validate its output as described in `development-notes.md`, "Translations".
- **`.vscode/` is part of the build contract.** `tasks.json`, `launch.json` and `.vscode/msbuild.ps1` hard-code the MSBuild lookup, the `%LOCALAPPDATA%\build\...` exe path, the x64 platform and the test command. Any change to the build setup (output paths in `Directory.Build.props` or the csproj, platforms or configurations, restore or test commands, target framework, new projects) must update them in the same change. Verify by running the scripts: `powershell -File .vscode\msbuild.ps1 -Action Restore`, then `Build`, then `Test`. Also keep the `readme.md` "Building the app in VS Code" task list in step. `GeoTagNinja.Setup/` is a WiX v7 installer (`.wixproj`, `Package.wxs`, `Files.wxs`) deliberately **not** in `GeoTagNinja.sln` (Visual Studio cannot open a `.wixproj` without the HeatWave extension); `msbuild.ps1 -Action Installer` does the Release solution build and tests, then builds the MSI. **Its `UpgradeCode` in `Package.wxs` (`BC5D781B-8C8A-448F-959D-1278E90D092E`) must never change**, or upgrading users end up with two copies. Files ship by wildcard, so new DLLs and translations need no installer edit, but a file the app cannot run without goes into `GeoTagNinja.Setup/RequiredFiles.txt`.

## Traps that build cleanly and fail at runtime

- **UI Automation `Invoke` on a menu item that opens a modal window blocks the caller until the window closes**: in UI tests prefer expanding the menu and waiting on events.
- **`ApplicationSettings.ReloadSettingTables`** is a hook the host must set (`StartupRunner.RunAsync` does); without it settings written from a dialog reach the database but not the table the app reads.
- **A running instance locks the build output** (`MSB3021`). Stop your own test instance (by process id) before building.

## Tests

Tests cover pure logic only, with no ExifTool, SQLite or UI (a few read repository files, such as the installer's). Every value fixture runs once per locale via `[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]`. The locales in `Cultures.cs` are chosen to break assumptions about date order, decimal separator and digit grouping. When touching value parsing or formatting, add the case to the culture matrix first. The maintainer develops in a dot-decimal, month-first locale, so locale bugs are invisible to them. See `GeoTagNinja.Tests/README.md`.
