# Where things live

Folders map one-to-one onto namespaces inside each project (`GeoTagNinja.Core/Helpers/FileSystem/` is
`GeoTagNinja.Helpers.FileSystem`; `GeoTagNinja/Views/` is `GeoTagNinja.Views`), as `.editorconfig` asks for
with `dotnet_style_namespace_match_folder`. If you move a file, move its namespace with it; the build will not warn you, but
the next reader will suffer.

```
GeoTagNinja.sln                the three SDK projects below (the installer is built separately)
Resources/                     shared files linked into the projects: Languages/ (Strings.resx and every Strings.<code>.resx, where Weblate
                               expects them), the bundled ExifTool, map.html, the licence, the icon
Directory.Build.props          sends every project's bin/ and obj/ to %LOCALAPPDATA%\build\GeoTagNinja\<project>\ (the repo is on Google Drive)

GeoTagNinja/          the application: net10.0-windows (Windows 10 version 1809 and newer, x64), builds GeoTagNinja.exe
  App.axaml(.cs), Program.cs   start-up: splash, theme, shared Core start-up behind it, single-instance guard
  MainWindow.axaml(.cs)        the main window (menus, toolbar, folder tree, file list, map strip, Exif tab, status bar)
  ViewModels/                  MainViewModel (+ partials), Settings, EditField, Gpx, Map, Exif, FolderTree ... : state and commands
  Views/                       every other window: Settings, Edit file data, Batch Rename, Manage Favourites, Import/Export GPX, Help, About,
                               Changelog, update download, message box, splash, wait box (some are code-only .cs)
  Controls/                    MarkdownBlock (Markdig to Avalonia controls), WebView2Host (the map, a native child window), thumbnail tiles
  Services/                    UiHost (implements Core's IUiHost), UpdateService, UiThread, ShellIcons, thumbnail service
  Themes/                      ThemeService, TextSizeService, Semantic.axaml (the brushes every view binds to)
  Assets/                      toolbar icons, splash, About logo, Revolut QR (AvaloniaResource, loaded as avares://GeoTagNinja/Assets/...)

GeoTagNinja.Core/              UI-free library (net10): everything that is not a window
  Model/                       the domain: what a file's metadata is, independent of how it is shown
    DirectoryElement             one file, its attributes, and the pending edits to them
    DirectoryElementCollection   the folder being browsed; also drives the ExifTool read pass
    SourcesAndAttributes         which ExifTool tags feed which attribute, and with what type (checked in tag-audit.md)
    AttributeValueFormatter      the only place typed values become text - see architecture-values.md
    ExifTagSetParser             raw ExifTool tags -> typed values; the only reader, see architecture-values.md
    TagsToModelValueTransformations  per-attribute clean-up of raw ExifTool output
    ExifToolWrapper              the stay_open ExifTool process
    TagList / ExifStructTags     a multi-value tag (keywords, categories) as one immutable value; reader for the XMP structure ExifTool prints for the creator contact fields
    Favourite / GeoSetterFavourite / MapWebMessage / AppSettingContainer   plain data carriers
  Helpers/
    API/           GeoNames and GitHub HTTP calls and their response types; APIVersionCheckers (the online version check)
    Data/          SQLite settings (and MenuSettings), custom rules, Edit Data templates and Batch Rename presets, the thumbnail and preview caches
                   (in memory, plus ThumbnailStore in SQLite) and the session's in-memory DataTables
    Exif/          reading, writing and track-file handling via ExifTool; thumbnail and preview extraction (PreviewLoader gives the preview as a SkiaSharp bitmap);
                   ToponomyStaging stages the place names (and UTC offset) for a position; EditSession is the Edit file data state
    FileSystem/    enumeration, checksums, locking, cloud placeholders, supported extensions, whether long paths work (LongPathSupport); Batch Rename logic
    Geo/           coordinate and field-of-view maths, the favourites logic, ToponomyRules
    Localisation/  languages, countries, time zones, resource lookup
    Map/           the Leaflet layer list and the page's scripts
    Startup/       first-run and per-launch setup (AppStartup, UpgradeNotices, LegacyWindowsNotice, AppShutdown)
    Text/          string odds and ends
    UI/            UiServices and IUiHost (what Core asks of a window), localised text lookup, text-size arithmetic
    Help/          HelpContent and help.md: the text of the in-app Help (F1), one Markdown file. See development-notes.md, "Keeping the Help current"
    Update/        the changelog shown before/after an update (ChangelogParser is pure and tested; ChangelogNotes fetches/reads it) and AppUpdater (manifest, download, installer)
    HelperVariables.cs   application-wide mutable state (see below)

GeoTagNinja.Tests/             NUnit tests for the logic in Core; see its README.md
GeoTagNinja.Setup/             WiX v7 installer (.wixproj + Package.wxs + Files.wxs; not in the .sln, built by `msbuild.ps1 -Action Installer`; the .msi output is git-ignored)
```

## Rules of thumb

- **Name a folder after a subject, not a mechanism.**
- **A type goes where its subject lives, not where it is first used.**
- **Don't name a namespace after a framework type** (it shadows the framework type for everything beneath it).
- **Windows own layout and event wiring, nothing else.** Anything a window knows that another might also need belongs in Core
  (`Helpers/`, `Model/`) or a view model, where it can be tested.
