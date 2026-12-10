# Where things live

Folders map one-to-one onto namespaces (`Helpers/FileSystem/` is `GeoTagNinja.Helpers.FileSystem`),
as `.editorconfig` asks for with `dotnet_style_namespace_match_folder`. If you move a file, move its
namespace with it; the build will not warn you, but the next reader will suffer.

```
Program.cs                     entry point
SingleInstance_PipeServer.cs   named-pipe guard that forwards a second launch to the running instance

GeoTagNinja.Avalonia/        in-progress Avalonia rewrite (net10.0-windows, Windows 10 and 11); pre-release, replaces the WinForms app in early 2027. App, MainWindow (menu, address bar, file list, status bar), `ViewModels/` (MainViewModel, FileRowViewModel, MapViewModel, FolderTreeViewModel, FolderNodeViewModel), `Controls/` (WebView2Host = WebView2 inside Avalonia), `Services/` (MapWebViewSetup, AvaloniaUiHost = the IUiHost for Core, ThumbnailService = Core's thumbnail worker per folder, SkiaAvalonia = SkiaSharp to Avalonia bitmaps, UiThread, RelayAction), `Startup/` (the shared Core start-up plus logging), `Views/` (MessageBoxWindow), Fluent theme, and `Themes/` (the theme registry `ThemeService`, `ThemeDefinition`, and `Semantic.axaml` with the `Brush.*` semantic colours)

GeoTagNinja.Core/             UI-free library (net48 + net10 on master, net10 only on avalonia-port) shared by both apps. Same folders and namespaces as below: Model/ (most of it), Helpers/ (Data, Geo, FileSystem, API, Exif reading/writing helpers that need no UI) and Resources/Languages (Strings.resx and its translations). Rule: nothing here may reference WinForms, System.Drawing or FrmMainApp. Still to move: the files that show message boxes, touch images or read FrmMainApp (see development-notes.md)

Model/                         the domain: what a file's metadata is, independent of how it is shown
  DirectoryElement             one file, its attributes, and the pending edits to them
  DirectoryElementCollection   the folder being browsed; also drives the ExifTool read pass
  SourcesAndAttributes         which ExifTool tags feed which attribute, and with what type
  AttributeValueFormatter      the only place typed values become text - see architecture-values.md
  ExifTagSetParser             raw ExifTool tags -> typed values; the only reader, see architecture-values.md
  TagsToModelValueTransformations  per-attribute clean-up of raw ExifTool output
  ExifToolWrapper              the stay_open ExifTool process
  TagList / ExifStructTags     a multi-value tag (keywords, categories) as one immutable value; reader for the XMP structure ExifTool prints for the creator contact fields
  Favourite / GeoSetterFavourite / MapWebMessage / AppSettingContainer   plain data carriers (FavouriteKeywords turns a favourite's keyword list into its stored text and back)

View/
  Forms/      every Frm* dialog, plus EditFileFormLauncher. FrmEditFileData is split into partial files: .MetadataTabs (the
              Keywords, Source/Description and Contact tabs, built in code), .FieldMenus (the "..." menus and field history),
              .Templates (Load/Save template, Load from Image) and .LocationExtras (sexagesimal, direction, destination, altitude
              from web). FrmEditTemplateDialog is the picker behind the template buttons. FrmBatchRename is the code-only Batch Rename dialog. FrmMainApp is split into partial files:
              .Startup (start-up steps), .ViewMenu (the View menu, mode switching, thumbnail size) and .FolderTree (puts the folder tree and its favourite folders at the left; stored as `generic` settings `folderTreeVisible`, `folderTreeWidth`, `folderBookmarks`)
  Controls/   custom controls: ImagePreview, and the thumbnail view (ThumbnailView, its pure layout maths in
              ThumbnailLayout, FolderIcons) and FolderTreePanel (the folder tree view: it only displays and raises events)
  FileList/   the main file list view and its collaborators
  Dialogs/    reusable message-box style dialogs

Helpers/
  API/           GeoNames and GitHub HTTP calls and their response types
  Data/          SQLite settings (and MenuSettings, for settings changed from menus), custom rules, Edit Data templates and Batch Rename presets, the thumbnail
                 and preview caches (in memory, plus ThumbnailStore in SQLite) and the session's in-memory DataTables
  Exif/          reading, writing and track-file handling via ExifTool; thumbnail and preview extraction (PreviewLoader gives the preview as a SkiaSharp bitmap for the Avalonia app); ToponomyStaging stages the place names (and UTC offset) for a position on a file, UI-free; ExifToolInstaller unpacks the shipped/downloaded ExifTool zip into Roaming
  FileSystem/    enumeration, checksums, locking, cloud placeholders, supported extensions, whether long paths work (LongPathSupport); Batch Rename (BatchRenameModel the settings, BatchRenamePlanner the pure "what would each file be called and what clashes", BatchRenamePreflight the disk checks before it starts, BatchRenameExecutor the all-or-nothing file moves, BatchRenameChoices the drop-down lists both front ends share, BatchRenameSources the list-to-planner conversion, SingleRename F2 on one file or folder through the same planner and executor, FileDeletion Delete to the Recycle Bin or for good); the folder tree's UI-free half (FolderBookmarks the favourite-folder list, FolderTreeSource what the tree lists, the path chain to a folder and the natural folder order), shared with the Avalonia version
  Geo/           coordinate and field-of-view maths, and the favourites logic (which favourite a position falls in, tree grouping, auto-assign onto photos)
  Localisation/  languages, countries, time zones, resource lookup (BatchRenameText: the Batch Rename text, looked up in Strings.resx)
  Map/           the Leaflet layer list
  Startup/       first-run and per-launch setup
  Text/          string odds and ends
  UI/            control-tree walking, form placement, localised control text, and ThemeHelper
                 (the single entry point for dark mode - call it rather than styling controls by hand)
  Help/          HelpContent and help.md: the text of the in-app Help (F1), one Markdown file; View/Forms/FrmHelp shows it. See development-notes.md, "Keeping the Help current"
  Update/        AutoUpdater.NET callbacks, and the changelog shown before/after an update (ChangelogParser is pure and tested; ChangelogNotes fetches/reads it; the dialog is View/Forms/FrmChangelog)
  HelperVariables.cs   application-wide mutable state (see below)

GeoTagNinja.Tests/             NUnit tests for the value-handling logic; see its README.md
GeoTagNinja.Setup/             WiX v7 installer (.wixproj + Package.wxs + Files.wxs; not in the .sln, built by `msbuild.ps1 -Action Installer`; the .msi output is git-ignored)

```

## Rules of thumb

- **Name a folder after a subject, not a mechanism.**
- **A type goes where its subject lives, not where it is first used.**
- **Don't name a namespace after a framework type** (it shadows the framework type for everything beneath it).
- **Forms own layout and event wiring, nothing else.** Anything a form knows that another form might
  also need belongs in Helpers/ or Model/.

## Moving a form

Forms are the one case where the layout has a hidden constraint. A `.resx` is compiled to a manifest
resource named after the **namespace and class of the `.cs` file it is `DependentUpon`**, while
`ComponentResourceManager` looks it up by `typeof(TheForm).FullName`. Move the folder and the
namespace together and the two stay aligned; change one without the other and the form throws
`MissingManifestResourceException` at runtime, with a clean build. After moving a form, check with:

```powershell
$asm = [Reflection.Assembly]::LoadFrom("$env:LOCALAPPDATA\build\GeoTagNinja\GeoTagNinja\bin\Debug\GeoTagNinja.exe")
$asm.GetManifestResourceNames() | Where-Object { $_ -match 'Frm' }
```

Each name must equal `<type FullName>.resources`.
