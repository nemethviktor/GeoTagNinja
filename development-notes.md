# Development notes

How-tos and known loose ends. For where files live, see [project-layout.md](project-layout.md).

## Adding a setting to the Application tab

A checkbox on `FrmSettings`' `gbx_AppSettings` needs four things, and the form never needs to be taught
about it in code:

1. The control in `FrmSettings.Designer.cs` and `FrmSettings.resx`, wired to `Any_ckb_CheckStateChanged`
   (that is what bolds it and queues it for saving).
2. A caption in `Resources/Languages/Strings.resx` under the control's name. The form's own `.resx`
   text is only a placeholder.
3. A `UserSetting...` static in `HelperVariables`, mapped to the control name in
   `AppStartup.AppStartupApplyDefaults` (`boolSettingsWithFalseDefaults` or `...TrueDefaults`).
   A checkbox that should default to ticked must also be listed in `_checkBoxesWithTrueDefaultValue`
   in `FrmSettings`.
4. Whatever reads the static.

`tpg_Application` has `AutoScroll` on, so when `gbx_AppSettings` outgrows the tab the page scrolls and
the form does not need to get bigger. Grow `gbx_AppSettings` by the height of the new row and shift the
controls below it down; keep the group box's bottom within the tab to avoid a scrollbar until it is
actually needed.

Note: `ckb_SyncGeoKeywords` ("Keep keywords in step with the location") is the exception to point 1: it is added in code by
`FrmSettings.AddSyncGeoKeywordsCheckBox` (under the last checkbox of the left column, growing the group box if needed) before the
form reads its controls by name, so it needs only points 2 to 4. Its logic is `Helpers/Geo/GeoKeywordSync`, called from
`WriteSaveToFile` just before the write queue is built.

## Video files (experimental: location and XMP)

`Settings` > `Show video files (experimental)` (`UserSettingEnableVideoFiles`, code-created checkbox like `ckb_SyncGeoKeywords`) decides whether the folder scan sees the extensions that `SupportedFileExtensions.IsVideoFile` recognises. Reading needs nothing special: `SourcesAndAttributes` lists `Composite:GPSLatitude` / `GPSLongitude` / `GPSAltitude` / `GPSAltitudeRef` after the EXIF and XMP tags, `QuickTime:CreateDate` (UTC) for `CreateDate` and `QuickTime:CreationDate` (local wall clock, from the `Keys` atom) for `TakenDate`. The app runs ExifTool with `-G`, so the group is the family-0 name (`QuickTime`, never `Keys`). Writing: only the location, by `VideoLocationArguments` (pure, unit-tested), called from `WriteSaveToFile` instead of the per-tag loop for a video. ExifTool drops `-GPS:` / `-exif:` tags on an MP4/MOV, so the generic loop would report success and change nothing a player reads. A staged latitude/longitude/altitude (a coordinate that is not staged is taken from the file; the altitude is converted from the display unit to metres; a deleted value is not resurrected from an older version) becomes `-Keys:GPSCoordinates=lat, lon[, alt]` and `-UserData:GPSCoordinates=...` together (Samsung writes only the `UserData` one and Samsung's Gallery / Google Photos read that; iPhone and our own read use `Keys`; one without the other leaves a stale second location). Removal sends `-gps*=`, `-xmp:gps*=` and both atoms emptied. Of the other staged attributes, those with an XMP out-tag (`IsXmpWritable`: title, caption, keywords, place names, rating, creator, copyright, contact...; not the location, which has its own writer, and not the dates) go through the usual per-tag loop restricted to their `XMP...` tags (`XmpTagsOnly`), since ExifTool silently drops the IPTC and EXIF tags the same attributes carry for an MP4/MOV; they read back through the ordinary `XMP:` in-tags. Anything else (dates, `GPSSpeed`, EXIF-only values) is not written and is reported with `mbx_Helper_WarningVideoNotWritable`; a video with nothing writable is skipped before any argument is built and keeps its edits staged. Verified with real ExifTool on a Samsung S25 clip and synthetic MP4/MOV/M4V/3GP clips (write, read back, remove, other tags kept, still decodes). XMP write/replace/delete, accented text through a BOM'd argument file and a keyword containing a comma were checked the same way. Not written: IPTC and EXIF (ExifTool cannot put them in a video), the QuickTime native title/description/keyword atoms (some players read those rather than XMP; not done), dates and time zones (Phase 3: `QuickTime:CreateDate` is UTC, `Keys:CreationDate` carries an offset, and the default `-geotime` fails on video: it needs `-geotime<QuickTime:CreateDate` with `-api QuickTimeUTC`). GPX import does not work for a video yet: `WriteTrackDataToSideCar` matches track points on `-geotime<${DateTimeOriginal#}+offset`, which a video does not have (Phase 3). Video descriptions in the extension list must not contain the words `raw` or `tiff`: the per-extension defaults key off them (`VideoTagTests` guards it). Pictures for video (thumbnail view, preview pane): `VideoFrameProvider` (Core) is called from `ThumbnailGenerator.Create` and `ReadGetImagePreviews.LoadPreviewInMemory`. It uses the ffmpeg in `UserSettingFfmpegPath` (code-created `tbx_FfmpegPath` row in `FrmSettings`; `ResolveFfmpegPath` takes a file or a folder, `IsValidFfmpeg` runs `-version` once per path and remembers it) for one frame (second 1, else the start; ffmpeg applies the rotation), else `PlatformFrameProvider`, which `Program.Main` sets to `ShellThumbnail.TryGet` (Windows' `IShellItemImageFactory`, thumbnail-only so a missing codec fails instead of returning the generic icon). If both give nothing, `ThumbnailView.DrawPlaceholder` draws a play symbol; the preview pane shows its usual 'could not retrieve' message. Nothing is cached for video previews. Checked by hand on a Samsung S25 HEVC clip (portrait, rotation -90): ffmpeg gives an upright 1080x1920 frame and Windows 144x256 here. Still open: dates and time zones, very large files, `-ee` on long GPS-track clips, and a failed video thumbnail being retried on every scroll.

## Adding a table to the settings database

A table that holds something the user made must be importable and exportable, or moving to another machine loses it. Four things:

1. The `CREATE TABLE IF NOT EXISTS` statement in `DatabaseSchema` and the name in `AllTableNames`.
2. A member in `SettingsImportExportOptions`, a row in `SettingsImportExportTables`, and a `ckb_ImportExport_<Member>` caption in `Strings.resx`. The import/export dialog lists the enum, so it needs nothing else.
3. `SettingsImportExportCoverageTests` fails if a table has no option, an option has no table or no caption. Only `appLayout` (window positions, specific to one machine) is exempt.
4. Import replaces a table with the one in the file and copies only the columns both have (`RecreateTableEmpty` uses the canonical `CREATE`), so a column added later needs to be in that statement too (see below).

## Batch Rename

`Helpers/FileSystem/BatchRename*.cs`, `View/Forms/FrmBatchRename.cs` (code-only; the rows swap their controls with the kind of piece), `View/FileList/FileListView.BatchRename.cs` (builds the sources from the selected rows, runs the plan, updates the list) and `Helpers/Data/BatchRenamePresets.cs` (presets: one row per name, the settings as JSON).

- **Text is translatable.** Every caption, message and reason a file can't be renamed is a `Strings.resx` entry, read with `Helpers/Localisation/BatchRenameText.Get(key, args...)` (not `ReturnControlText`: that returns nothing when no language is set, as in the tests, and changes the thread's UI culture). Languages that haven't translated a key fall back to English; a key missing altogether shows as itself. Keys: `frm_`/`gbx_`/`lbl_`/`btn_`/`rbt_`/`ckb_BatchRename_...` for controls, `mbx_BatchRename_...` for messages (`{0}`, `{1}` are filled in), `mbx_BatchRename_Problem_...` for the reasons. The drop-down captions are built from enum names (`lbl_BatchRename_Kind_<BatchRenameKind>`, `_Case_`, `_Part_`, `_DateSource_`, `_SubstituteSource_`, `_Digits_<n>`, `_Field_<attribute name>`), so a new enum member or metadata field needs its entry; `BatchRenameTextTests` fails if it is missing. Log lines stay English in code.
- **The planner is pure** (`BatchRenamePlanner.Plan`; the disk is reached only through a `pathExists` callback) and tested under every culture: sequence digits, dates (`FormatDate` is hand-written, Bridge's `YYYY YY MM DD hh mm ss`, so Thai years or Arabic digits can't reach a file name) and letter case (invariant, so a Turkish `i` stays an `I`) must not depend on the user's culture. A problem on any entry blocks the batch.
- **Problems are caught in two places.** `BatchRenamePlanner` finds what the names alone show; `BatchRenamePreflight` (run when Rename is clicked, before anything moves) finds what the disk shows: source gone, locked (opened with `FileShare.None`; cloud-only placeholders are not probed, as opening one downloads it), in use by the app's own save (`FileLocking`), an unwritable folder (a hidden probe file, one per folder) and too little free space (copies and cross-drive moves). Both just set `BatchRenameEntry.Problem`, and any problem blocks the start. These are estimates, so a step can still fail later.
- **The executor is all-or-nothing, and says who failed.** Every move is logged and undone in exact reverse on failure (undoing in another order can find a name still occupied). The failure comes back as `BatchRenameResult.FailedEntry`; `FileListView.ShowBatchRenameDialog` then asks whether to carry on without it. `BatchRenameExecutor.ExcludeWithDependents` marks it `Unchanged` along with every file that was to take a name it keeps (a chain a→b→c→d with d failing drops all three), and the batch is run again, so a retry is still all-or-nothing for what remains. Chains, swaps and case-only renames (Windows sees `a.jpg` and `A.jpg` as one file) go through temporary names (`*.gtn-rename`).
- **XMP sidecars** are `name.xmp` next to `name.ext`, the convention `DirectoryElementCollection` reads (ExifTool's own examples use the same). A sidecar can be shared: `x.nef` and `x.jpg` both use `x.xmp`. If a file that is not being renamed still uses it (`BatchRenameSource.SidecarShared`) it is copied, not moved, so nobody loses theirs.
- **Old file names that live inside XMP**, which Batch Rename does not touch (checked against ExifTool's tag tables and Adobe forum threads; the xmpMM structures `DerivedFrom` and `History` were *not* verified):
  - `XMP-xmpMM:PreservedFileName`: the name a file had before Bridge or a Lightroom export renamed it. This is what Bridge's `Preserve current filename in XMP Metadata` writes and its `Preserved Filename` piece reads; here it is read (`ElementAttribute.PreservedFileName`) but not yet written. Writing it should go through the normal staged-edit and write queue rather than a second ExifTool call.
  - `XMP-crs:RawFileName`: "the name of the raw file the settings apply to", in Camera Raw and Lightroom sidecars. A sidecar renamed with its raw file still names the old file inside; whether Adobe's tools mind is not known.
  - `XMP-photoshop:SidecarForExtension`: the extension of the file a sidecar belongs to (used when a sidecar must not attach to a same-named file of another type). Extensions are never changed by Batch Rename (only their case), so it stays right.

## Adding a column to a settings-database table

`DatabaseSchema` is the one place a table's shape is written, but `CREATE TABLE IF NOT EXISTS` leaves an existing table alone, so a
new column needs two things: the column in the `CREATE` statement (for new databases) and an `ALTER TABLE ... ADD COLUMN` for ones an
older build made. The Favourites table is the example: `DatabaseSchema.FavouritesAddedColumns` lists the later columns and
`EnsureFavouritesColumnsExist` adds the missing ones when the database is opened (a settings import recreates the table in its canonical shape and copies only the columns the file has). Give the column a `DEFAULT` (or allow NULL)
so existing rows stay valid, and read it tolerantly (`Favourites.ReadText` / `ReadInt` accept a missing column or NULL), because a
settings file exported by an older build has no such column either.
## Translations

`Strings.resx` (English, the neutral file) and `Strings.<code>.resx` live in `Resources/Languages/`, where Weblate expects them; `GeoTagNinja.Core.csproj` picks them up with a `Strings*.resx` wildcard, so **a new language is just a new file** (no csproj edit). Copy the header of an existing translation, keep the English key order, UTF-8 with BOM and CRLF.

**Who translates what**

- Every language that has a stub should be complete when it is among the roughly 30 most-spoken languages in the world (English, Mandarin, Hindi, Spanish, French, Arabic, Bengali, Portuguese, Russian, Urdu, Indonesian, German, Japanese, Marathi, Telugu, Turkish, Tamil, Vietnamese, Korean, Persian, Swahili, Italian, Punjabi and so on); don't spend effort on languages hardly anyone speaks. The maintainer may add others by name (Hungarian is one: it is theirs). Stubs currently exist, all complete, for: ar, bn, de, es, fa, fr, hi, hu, id, it, ja, ko, mr, pa, pl, pt (Brazilian), ru, sw, ta, te, tr, uk, ur, vi and zh-Hans. Not done, on purpose: Yue, Wu, Egyptian Arabic, Nigerian Pidgin, Hausa, Javanese and Tagalog (no .NET culture worth the effort, or very few users who would not simply use English). Arabic, Persian and Urdu are right-to-left, which the forms do not mirror.
- When an English string is added, or its meaning changes, the translations of it are written or redone for all of those languages in the same change. A mere typo fix in English needs no re-translation.
- **Fill gaps, never overwrite.** A translation that already exists stays as it is, whoever wrote it (a Weblate translator may have chosen to translate a brand name, say, and the English behind it has not changed). What a language that is behind gets is its *missing* (absent or empty) keys, written in the same change as the English; a language nobody has touched for long (Simplified Chinese was at 59%) is brought up to date the same way. The only reason to replace an existing translation is that the English meaning of that key changed. Find the gaps by comparing the key sets of `Strings.resx` and `Strings.<code>.resx`; `git log --grep="Translated using Weblate" -- Resources/Languages/Strings.<code>.resx` tells you who has been working on a language, which is a reason to be extra careful about its wording, not a reason to skip it.
- Keep placeholders (`{0}`, `{1}`), `&&` (a literal `&` in WinForms), line breaks, leading and trailing spaces, and code-like names (`AdminName1`, `GPSDateTime`, `fcode=PPL`, button captions of third-party sites such as ArcGIS) exactly as in English. New English text is British English (see the memory note); translations follow their own language's norms.
- Bulk translation is mechanical and token-hungry, so it is a good fit for a cheaper model: spawn an `Agent` with `model: "haiku"`, give it the key/English pairs (not the whole resx), the target language and the rules above, and have it return `key|translation` lines. Then generate the resx from those and validate it yourself; expect to proofread terminology (the first Hungarian draft was written by the main model, so judge Haiku's output against it before relying on it for languages nobody here can read).
- Check a new or changed file by parsing it as XML and comparing, key by key, the placeholders, line-break counts and `&&` against the English file. A language with no (or very few) entries is hidden from the language list, so a stub never shows up half-empty.

**When Weblate reports a merge conflict.** Weblate keeps its own copy of the repository and rebases its pending translations onto `master`; if a translator has touched the same lines we changed (typically a key we appended at the end of `Strings.<code>.resx` while they translated the same key), the rebase stops and the component shows the error. Weblate's FAQ ("How to fix merge conflicts in translations") describes the fix; the short form, with no `wlc` needed:

1. In Weblate, lock the component (or just don't translate meanwhile).
2. `git remote add weblate https://hosted.weblate.org/git/geotagninja/strings/` (anonymous, read-only), `git remote update weblate`.
3. On a throwaway branch from `master`: `git merge weblate/master`; resolve the conflict in the `.resx`, **keeping the translator's text** (our change is usually a machine-made fill-in); check the file still parses as XML with no duplicate keys, and keeps its BOM and CRLF.
4. Fast-forward `master` to the merge commit and push it with a normal merge commit (never squash: Weblate would stop recognising its own commit as upstream and need a reset). Weblate then sees its commit as already upstream; unlock the component and remove the temporary remote.

To avoid it: pull what Weblate has before a bulk translation change, and fill gaps by appending only keys the translators have not yet done.

**Which language a new user gets**

There is deliberately no default row for `cbx_Language` in the settings table. At start-up `AppStartup.AppStartupReadAppLanguage` reads it; if it is empty (a new user, who has never chosen), `LanguageManager.ResolveDefaultLanguage` walks the Windows display language and its parents (`hu-HU`, then `hu`) and takes the first one whose translation covers at least `MinimumCoverageForAutoSelect` (80%) of the English keys, otherwise English. The result is not stored, so a user who never touches the setting follows Windows and any later translation progress; as soon as they pick a language in `Settings` that choice is stored and wins. Installs made before this have `English` stored (it was written as a default) and keep it, as that can't be told apart from a choice. The setting stores a two-letter code (`hu`, `zh`), and `LanguageManager.CultureFor(code)` turns it into the culture to load: the plain culture when it has its own resource file, otherwise the specific culture of that language that does (so `zh` becomes `zh-Hans`, because .NET never looks from `zh` down to `zh-Hans`). Everything that sets the UI culture goes through it. For the default, the resource culture must also be the Windows language itself or one of its parents, so `zh-CN` / `zh-SG` (parent `zh-Hans`) get Simplified Chinese but `zh-TW` (`zh-Hant`) does not. A new language shipped under a regional name (say `pt-BR`) works the same way.

**A new language needs nothing extra in the installer**

The build picks up every `Strings.<code>.resx` by wildcard (`GeoTagNinja.Core.csproj`), and so does the WiX installer: `GeoTagNinja.Setup/Files.wxs` ships `**\GeoTagNinja.Core.resources.dll` (and AutoUpdater.NET's satellite DLLs) from the Release output, so a new language is installed with no installer edit. `InstallerLanguageCoverageTests` only guards that wildcard. (The old Visual Studio `.vdproj` listed every file by hand and a missed language meant an installed app with English only.) The installer's `UpgradeCode` must stay `BC5D781B-8C8A-448F-959D-1278E90D092E` for ever, including for a later Avalonia build, so every release replaces the previous one rather than sitting beside it. `Package.wxs` also carries an extra language-neutral `<Upgrade>` row: `MajorUpgrade` only matches products whose ProductLanguage is 1033, and the old `.vdproj` (LangId 0) was skipped, leaving two entries in Apps. Check the `Upgrade` table of a built MSI if you touch this.
**Required files** (issue 239: SQLite's native DLL was missing from the installer, more than once). `GeoTagNinja.Setup/RequiredFiles.txt` lists the files the installed app cannot work without. It is enforced in four places: an `AfterBuild` target in `GeoTagNinja.csproj` (fails the app build if the output folder lacks one, which catches the `e_sqlite3.dll` copy that depends on `$(NuGetPackageRoot)` and a pinned package version silently not happening), a `CheckRequiredFiles` target in the wixproj, a File-table check of the finished MSI in `.vscode/msbuild.ps1 -Action Installer`, and `InstallerRequiredFilesTests`. When a package starts needing another native DLL, add it to the list. (The `Installer` action needs a prior `-Action Restore`.)

## Keeping the Help current

The in-app Help (`F1`, `View/Forms/FrmHelp`) is one Markdown file, `GeoTagNinja.Core/Helpers/Help/help.md`, embedded in `GeoTagNinja.Core`: one `## Title {#id}` section per topic (`HelpContent` splits it; the heading text is the list entry, the id is the key code uses). It is English-only on purpose, like the update changelog, and is plain Markdown (no tables, no raw HTML).

- **Whenever you add or change a user-visible feature, menu item, setting or keyboard shortcut, update `help.md` in the same change.** The *Keyboard shortcuts* topic must match what the code does (`FrmMainApp.lvw_FileList_KeyDown`, `ThumbnailView.OnKeyDown`, menu `ShortcutKeys`).
- A new form that deserves its own page: add a `##` section, call `FrmHelp.Attach(form: this, topicId: "...")` after the form's controls exist, and add the id to `IdsUsedByCode` in `HelpContentTests` (the test fails if a renamed heading leaves a caller pointing at nothing).
- The main window gets `F1` from the `Help` menu item (`FrmMainApp.Help.cs`); the others from `FrmHelp.Attach` (WinForms raises `HelpRequested` on `F1`).

## Telling upgrading users about a change

`Helpers/Startup/UpgradeNotices.cs` shows a one-off message to users who upgrade from an older build. The app stores the build it last ran (just `Version.Build`, e.g. `9778`, as `generic` / `lastRunBuild` in the settings table) and compares it with `UpgradeNotices.Registry` at startup.

To announce something, add an entry to `Registry` with the build to compare against, and put its text in `Strings.resx` (key `mbx_UpgradeNotice_...`) with a `messageFactory: () => Strings.ResourceManager.GetString(name: ...)`, then translate it in every language like any other string (see Translations). A notice is shown in the app's language; the 'now available in your language' one is shown in the language being offered, followed by the English.

- `showIfLastRunBuildAtMost` is the last build released *without* the change, so it must be lower than the build that ships the notice. A user whose stored build is `<=` it sees the message.
- It shows once: right after the box is dismissed the stored build is raised to the current one. Several due notices share one box.
- New users never see one. A fresh install is recognised by an empty `settings` table, which is why `UpgradeNotices.EvaluateAtStartup` has to run before the default settings are written (`AppStartup.AppStartupWriteDefaultSettings`).
- Users from before the tracking existed have no stored build and count as `LastBuildBeforeTracking` (9778).
- A notice can be conditional: the `messageFactory` constructor takes a `Func<string>` that runs when the box is about to be shown and returns the text, or null for 'not for this user' (the box is skipped if every due notice returns null). The 'now available in your language' notice uses it (`NewLanguageNoticeText`): shown to an existing user (stored build <= 9807, the last release without translations) whose app is in English while `LanguageManager.ResolveDefaultLanguage` finds a translation for the Windows display language (so one translated to at least 80%); never to someone already in another language.
- The stored build is never lowered, so running an older build doesn't make a notice reappear.

`Helpers/Startup/LegacyWindowsNotice.cs` is a separate, build-independent one-off: a Windows 7 (6.1) warning that support ends in 2027, shown once and remembered as `generic` / `win7EndOfSupportNoticeShown`. Delete it when Windows 7 support is dropped.

## Showing the changelog (before and after an update)

`changelog.md` is shown to the user in two places, both through `Helpers/Update/ChangelogNotes.cs` and the code-only dialog `View/Forms/FrmChangelog.cs` (an HTML view in WebView2, scripts off, links opened in the browser; plain text if WebView2 can't start).

- **Before an update**: `AutoUpdaterCallbacks.OnCheckForUpdate` asks `ChangelogNotes.AskToUpdate`, which fetches `changelog.md` from the **release tag** (`https://raw.githubusercontent.com/nemethviktor/GeoTagNinja/b{build}/changelog.md`) and shows the entries newer than the running build, with Update now / Later. If the notes can't be had (offline, no such tag, nothing in range) the old plain Yes/No box is used. The tag is the guard against showing anything from an upcoming release: it is a snapshot taken at release time.
- **After an update**: `UpgradeNotices.ShowPendingNotices` calls `ChangelogNotes.ShowAfterUpdate` with the build last run and the current one, and shows the entries in between from the `changelog.md` installed next to the exe (tag fetch as a fallback). The dialog has a "don't show this after updates" tick, and `Settings` has the same switch (`UserSettingShowChangelogAfterUpdate` / `ckb_ShowChangelogAfterUpdate`, on by default). The stored build is only raised after this has run, so it is shown once. `FrmMainApp_Load` waits for the main window to be shown (plus a short pause for the map's WebView2) before calling it; `FrmChangelog` falls back to plain text if the page fails to load.
- **What counts as released** is decided in `ChangelogParser` purely by build number: an entry is shown only if its build is a real number, greater than the build the user has and no greater than the newest release. The upcoming entry's heading must therefore stay non-numeric (`**Build 9xxx [202xxxxx]**`); when you release, replace `9xxx` with the real build. A heading naming two builds counts as the higher one.
- **Pre-releases**: for a user with `Check for pre-releases` on (`UserSettingUpdatePreReleaseGTN`), the changelog at a pre-release's tag (and the one installed with a pre-release build) still has the unnumbered `9xxx` entry on top, and that entry *is* the pre-release. `ChangelogNotes.UpcomingAs` therefore passes the build being offered or run as `upcomingAsBuild`, and the entry is shown as `Build N (pre-release)`. Everyone else gets 0 and never sees it. (Known gap: the update check asks GitHub's `releases/latest`, which by definition never returns a pre-release, so that setting cannot currently *offer* one; the changelog follows the setting regardless.)
- **Trying the dialogs without a release**: there is no switch in the app for this. A throwaway harness that loads the built exe by reflection, feeds it the real `changelog.md` and takes a screenshot is easy to rebuild: run it under Windows PowerShell in STA (`powershell.exe -STA`), make it DPI-aware, and call `ChangelogParser.Between` and the `FrmChangelog` constructor (both internal) through reflection.
- Each entry is cut out of the file by its `**Build N [date]**` line (that is not a Markdown heading, so it can't be left to a parser) and its body is rendered with **Markdig** (CommonMark; `DisableHtml`, so raw HTML in the text is shown as text; links other than http(s) are neutralised). Markdig is a package reference, so it is there if something else in the app ever needs Markdown. The dialog captions are English in code, not `Strings.resx` (the settings tick's caption is in `Strings.resx` as usual).
- Checkboxes added to `FrmSettings` in code rather than in the designer (`AddCodeCreatedCheckBox`) are the shortcut for a new tick: `HelperVariables` static, the `AppStartup` true/false-default map, the caption in `Strings.resx`, and the name in `_checkBoxesWithTrueDefaultValue`.

## Adding a field to the Edit File form's metadata tabs

The Keywords/Categories, Source/Description and Contact tabs (and the extras on the Location tab) are built in code in
`View/Forms/FrmEditFileData.MetadataTabs.cs` / `.LocationExtras.cs`, not in the designer, so they do not show in the Visual
Studio designer. This was deliberate: thirty near-identical fields are easier to keep right as a table of calls than as a
generated `InitializeComponent`. To add a text field:

1. Add the attribute: an `ElementAttribute` value *below* the "items without OrderID" line (no file-list column), and its
   mapping in `Model/SourcesAndAttributes.cs` (in tags in order of preference, out tags to write). A string needs nothing
   else on the read or write side; a multi-value tag uses `typeof(TagList)`.
2. Add one `AddTextField(...)` (or `AddListField(...)`) call in `BuildMetadataTabs`. The control is named
   `<prefix>_<AttributeName>`, which is all the generic load/change handlers need.
3. Add the caption `lbl_<AttributeName>` to `Strings.resx` (the loader blanks a label that has no entry). A `Tag` of
   `FrmEditFileData.NoAttributeTag` keeps a control away from that loader.
4. To offer it in the `...` menus add it to `s_menuFields` in `.FieldMenus.cs`; for templates and "Load from Image" add a
   `TemplateGroup` in `Helpers/Exif/EditTemplateGroups.cs`.

Things that bite: ExifTool run with `-struct` prints the creator contact fields as one `XMP:CreatorContactInfo` structure,
not the flattened `XMP:CreatorCity` tags (`ExifStructTags` expands it); and a list tag must be written as repeated
`-Tag=item` (an empty `-Tag=` followed by `-Tag+=item` keeps the old items).

## The ExifTool distribution

- ExifTool 13.x ships as a folder of about 600 files (`exiftool(-k).exe` plus `exiftool_files`); the last single-file build is 12.87, which cannot open paths of 260 characters or more (13.x can; verified with 300-character paths, in `stay_open` mode too).
- The app ships the official zip (`Resources/exiftool-13.63_64.zip`, shipped by `GeoTagNinja.Setup` through its `Resources\**` wildcard) plus the old `Resources/exiftool.exe` as a fallback. `HelperVariables.GetExifToolExePathToUse` calls `ExifToolInstaller.EnsureBundledVersionInstalled` first: it unpacks the zip into `%APPDATA%\GeoTagNinja` when nothing is installed there or the installed version is older. The version comes from `exiftool_files\gtn_version.txt` (written on every unpack; an install without one, from an older GTN, is asked once with `-ver`). A newer ExifTool put there by the online update is never downgraded.
- To ship a newer ExifTool: replace the zip in `Resources` (the version is read from its file name, `exiftool-X.YY_64.zip`), then update the `.csproj` `Content` entry (the installer picks the zip up by wildcard).
- Which ExifTool process does what: the long-running `stay_open` one (`ExifToolWrapper`) does all reads and answers `-ver` (`GetVersion`). Writes (`WriteSaveToFile`) and the track-file calls still go through `ExifToolOperator.RunExifTool`, one `cmd /c exiftool` process per batch. They are not simply movable into the `stay_open` process: its `-common_args` (`-args -G -s -s` and the read tag list) are meant for reading, and the callers parse per-file progress and errors from the process's own stdout/stderr.
- The unpacked launcher is renamed to `exiftool.exe`: the `(-k)` in the shipped name makes ExifTool wait for a key press on exit.

## Still outstanding

- **`Helpers/HelperVariables.cs`** is the last loose file at the `Helpers/` root, and deliberately so:
  it is a bag of ~50 mutable statics mixing user settings, per-session scratch state and well-known
  paths, referenced from 49 files. Splitting it into settings / session state / paths is worthwhile
  but is a behavioural change, not a move, so it was left for its own pass.
- **`FrmMainApp` still doubles as a service locator, less than it did.** The shared logger and the `Null*`
  sentinels no longer live on it (each class has its own logger; the sentinels are `Model/NullEquivalents`).
  `.DirectoryElements`, `.Instance`, `.AppLanguage`, `.FolderName` and `.FlatMode` are still reached from `Model/` and
  `Helpers/`, so those layers carry a `using GeoTagNinja.View.Forms;`. They are real application state, not constants, so
  moving them means deciding where the folder collection and the UI-independent session state live. That is a design
  change rather than a move, and was left for its own pass.
- **Thumbnails and previews: how they fit together, and what is left.**
  - *View.* `View/Controls/ThumbnailView` is a purpose-built `ScrollableControl` that paints the items of the (hidden, still
    alive) `FileListView`. The list stays the owner of items, order (sorting, filtering) and selection, so the map, preview,
    shortcuts and edit flows are unchanged: the view writes the user's clicks and keys back as selection on the list and raises
    `UserSelectionChanged` / `ItemActivated`, which `FrmMainApp.ViewMenu.cs` routes to the existing handlers
    (`lvw_HandleSelectionChange`, `lvw_FileList_KeyDown`, `OpenListItem`). Geometry and key navigation are pure and tested
    (`ThumbnailLayout`). It follows the list by polling `FileListView.ItemsVersion` (shape: add/remove/sort) and
    `ContentVersion` (text/colour) on a 100 ms timer; anything indexing the list must use the live `Items.Count`, not its
    cached count, because a folder reload clears the list between two ticks (an exception escaping `OnPaint` makes WinForms
    paint a red cross over the control for good, so cell drawing is also wrapped).
  - *Pictures.* Nothing is held per file. `ThumbnailProvider.Ensure` makes the picture (`ThumbnailGenerator`: embedded
    thumbnail/preview first, scaled decode next, full decode last; aspect ratio kept, no letterbox) and puts it in
    `ThumbnailCache` as a small JPEG at one of two stored sizes (128 or 256, chosen from the on-screen size), so resizing doesn't
    regenerate; the view scales to fit. Tiers: in-memory (`FileKeyedCache`, path + mtime + length + size), then the persistent
    `ThumbnailStore`. The view paints from the in-memory tier only (never the database or disk) via a small LRU of decoded
    bitmaps, and asks its own `ThumbnailWorker` (visible cells first) for anything missing. `PreviewCache` (previews of slow
    formats) is in-memory only.
  - *Store.* `ThumbnailStore` is a SQLite file of its own (WAL, batched writes), closed by `PerformAppClosingProcedure`
    (and `ProcessExit` as a net). A `thumbnailcache.sqlite.running` marker exists while open: finding it at start means a dirty
    exit, so the file is integrity-checked and rebuilt if damaged (any open/check failure also rebuilds). SQLite was kept after
    considering loose files (slow on cloud-synced folders), a hand-rolled pack file (needs our own compaction/recovery) and an
    embedded key-value store (new dependency, no real gain).
  - *Metadata order.* `DirectoryElementCollection.PrioritiseHydration` (fed by `FrmMainApp.StartVisibleRowPrioritisation`)
    makes the ExifTool read serve the visible rows first; both it and the thumbnail worker use `PriorityWorkList`.
  - *Preview pane.* Decodes off the UI thread, cancels superseded requests, RAW via `RawPreview` (LibRaw; the embedded JPEG that
    best fits, `RawContext.RawData` read by reflection as it is protected), and falls back to the running ExifTool
    (`ExifTool.TryGetEmbeddedPreview`: `-json -b`, binary as base64 over the text pipe). The wrapper's common `Filter` (which
    flattens newlines in text values) deliberately skips values starting with the JPEG marker, because it otherwise rewrites
    0x0A/0x0D bytes inside the image and corrupts it.
  - *Interaction.* Sorting (`View > Sort By`, via `FileListView.SortBy`, the same sort the column headers drive), rename (`F2`
    opens an editor over the caption and calls `FileListView.TryRenameItem`, the code the details list's editor uses too), the
    right-click / Shift+F10 menu (`FileListView.ShowActionsMenu`, the list's standard actions without the per-column filter),
    and rubber-band selection (`ThumbnailLayout.IndexesIn`, pure and tested) are all on the view itself. When testing by
    keyboard, remember the view must have the focus (it takes it once the window is shown).
  - *Still to do.* Per-column filtering is Details only; the JPEG/PNG/TIFF preview is still a full-resolution decode (fine now it is off the UI thread, but a
    scaled decode would be quicker for very large files); the metadata read is still strictly sequential within the priority order.
- **`HelperControlAndMessageBoxHandling`** kept its name while moving to `Helpers/UI/`. Renaming it
  touches 253 references and is pure churn on top of an already large diff; worth doing on its own.
- Long paths: `LongPathSupport.MaxPathLength` is 259 unless ExifTool 13+ is the installed one *and* a probe (create and delete a 270-character folder in `%TEMP%`) succeeds, then 32000; Batch Rename passes it to `BatchRenamePlanner.Plan`. The probe depends on the manifest's `longPathAware` and Windows' `LongPathsEnabled`. Nothing else checks it yet: other places that build paths (the file list, previews, track files) are untested above 259 characters, and the unit tests can't cover it because the test host is not long-path aware.


## Moving a setting into a menu

The View menu is the first setting to leave the Settings dialog; more can follow the same way. A setting is a row in the
`settings` table whose id is the name of the control that edited it (`ckb_…` check box, `nud_…` number, `rbt_…` radio button, …)
under that control's tab page; import/export copies the whole table, `AppStartup.AppStartupApplyDefaults` maps each id to a
`HelperVariables` field, and `DataWriteSQLiteSettings` writes the row and refreshes the in-memory tables. So:

1. **Keep the id.** If it stays the same, the stored row keeps working and existing users keep their value: no migration.
   (Renaming an id *does* need a one-off migration of the stored row, run once, keyed on the build number that
   `UpgradeNotices` already remembers.)
2. Remove the control from `FrmSettings`: the designer lines, the `.resx` entries (and move the neighbours up to close the gap),
   any mention in the OK handler (restart warnings) and its tooltip handler. Leave the mapping in `AppStartup` and any default in
   `DatabaseAndStartup` alone; they are keyed by id, not by control. (The now-unused caption strings can stay: the language files
   are managed in Weblate.)
3. Add the menu entry in `FrmMainApp.ViewMenu.cs`: `NewMenuItem("tmi_…")` gives a localised, dark-mode-aware item (add its caption to
   `Strings.resx`, in British English); for a plain yes/no setting `AddSettingToggle(...)` does the tick, the store and the call to
   apply it; anything else stores with `MenuSettings.WriteBool/WriteInt/Write`. Mark the active item with `SetMenuMark`, not
   `Checked`: the stock check box is painted light blue in dark mode and as a tiny glyph in an oversized box on high-DPI
   displays, and an image larger than the text makes every row of that drop-down taller than the other menus' rows (hence the
   small, font-sized, unscaled tick). Menu items carry no colours of their own: after adding a menu, run
   `ThemeHelper.ApplyTo(mns_MenuStrip)` so it is themed exactly like the rest (colouring items by hand gave a different dark).
4. Write a setting only when the user changes it (the thumbnail size is the example: `_thumbnailSizeChangedByUser`). Don't seed
   a default row or write the current value back at start-up or on close: a user who never chose a value then simply gets the
   default and the app works the same, and a value chosen earlier is kept whichever mode the app is in.
5. Make it take effect at once (set the `HelperVariables` field and refresh whatever shows it), and re-apply it after the Settings
   dialog closes (`SyncViewFromSettings` is the example), since a settings import can change stored values behind the menu's back.

## Keeping the designer loadable

The WinForms designer does **not** instantiate the form you are designing. It instantiates that
form's *base class* — a plain `System.Windows.Forms.Form` — applies the designer surface to it, and
then constructs each child control for real. Two consequences follow, and both have bitten this
project:

1. **A control constructor runs inside Visual Studio.** Anything it touches must work with no
   application state: no settings database, no ExifTool, no main window.
2. **`Application.OpenForms["FrmMainApp"]` is populated while you design the form, but the entry is a
   plain `Form`.** A hard cast to `FrmMainApp` therefore throws `InvalidCastException`, and because
   it throws while the designer is building `lvw_FileList`, the designer then reports the control as
   "undeclared or never assigned" and the whole surface fails to load.

Use `FrmMainApp.Instance` (a null-safe `as` lookup) rather than casting, and null-check it in
anything reachable from a control constructor.

> **Do not click "Ignore and Continue" on a designer load error.** Once the designer has decided a
> control could not be created, saving the form can rewrite `*.Designer.cs` without it, silently
> deleting layout. Fix the load error first, then open the designer.

To check a control is design-time safe without opening Visual Studio, construct it in a process that
has a plain `Form` named `FrmMainApp` in `Application.OpenForms` — that is precisely the designer's
state.

## SQLite native library

`System.Data.SQLite` 2.x P/Invokes `e_sqlite3` but ships no native binary. `GeoTagNinja.csproj` references `SQLitePCLRaw.lib.e_sqlite3` with its build assets excluded (they reject AnyCPU and copy to a subfolder .NET Framework never probes) and copies the win-x64 DLL flat via a `Content` item. Bump the version in both places together. If the DLL is missing, startup now shows an error and exits (`FrmMainApp.AbortStartup`) instead of hanging.

## Moving code into GeoTagNinja.Core (Avalonia port, phase 2)

**Keep Core's version auto-incrementing.** `GeoTagNinja.Core.csproj` sets `AssemblyVersion` `1.19.*` with `Deterministic` false, like the exe. Windows Installer only replaces an installed DLL with a *higher* version, so a Core fixed at `1.0.0.0` was never updated by an upgrade and the new exe failed at runtime with "Could not load type ... from assembly 'GeoTagNinja.Core'" (it surfaced as the misleading "Resizing Columns failed" box, then a WebView error). `GenerateAssemblyFileVersionAttribute` is off so the file version follows the assembly version. After a Core change, `GeoTagNinja.Setup` shows the Core dependency's display name from the last time Visual Studio refreshed it; let VS refresh it (build the setup project in the IDE) rather than editing the `.vdproj` by hand.

`GeoTagNinja.Core` is SDK style. On master it multi-targets net48 and net10; **on `avalonia-port` it is net10 only** (see CLAUDE.md), the WinForms project is out of the solution, and two test fixtures that test WinForms-project code (`BatchRenameTextTests`, `ThumbnailLayoutTests`) are excluded in `GeoTagNinja.Tests.csproj` until their subjects move to Core. The text below describes the master workflow. Move a file with `git mv` (keep its folder, so its namespace stays), delete its `<Compile Include>` line from `GeoTagNinja.csproj` (the legacy project lists files explicitly, Core globs them), then build Core on both frameworks with `dotnet build GeoTagNinja.Core\GeoTagNinja.Core.csproj`. A file can move once it uses no WinForms, `System.Drawing`, `FrmMainApp`, `ThemeHelper` or message boxes.

Seams already cut for this: `FileListColumns` (was nested in `FileListView`), `HelperVariables.AppLanguage` (`FrmMainApp.AppLanguage` forwards to it), `ApplicationSettings.ReloadSettingTables` (a hook `Program.Main` fills in), `CoordinateParsing` (the pure part of `DataPointInteractions`), session state in `HelperVariables` (`FrmMainApp.FolderName`, `Favourites`, `FlatMode` and friends forward to it), the string-only text lookup (`ResourceManager`, `HelperControlAndMessageBoxHandling.ReturnControlText(controlName, fakeControlType)`; the Control-based halves are `ControlResourceManager` and `ControlTextApplier` in the WinForms project), and `UiServices` (`ShowMessageBox`, `ShowChangelogAfterUpdate`; the WinForms host is `WinFormsDialogs`, registered in `Program.Main`). Translations: `Strings*.resx` stay at `Resources/Languages/` in the repo root, so the Weblate file mask is unchanged; `GeoTagNinja.Core.csproj` links them in.

`UiServices` now also covers the wait-box stage, taskbar progress, UI message pumping, the status text, and the file list's scroll and colour reset (`IUiHost`, implemented by `WinFormsDialogs`). `HelperVariables.DirectoryElements` replaces `FrmMainApp.DirectoryElements` for moved code (the form forwards to it).

Pictures: Core uses SkiaSharp (and Magick.NET and LibRaw for the formats Skia can't read), never `System.Drawing`. `ImageOps` does scaling, EXIF orientation and JPEG encoding; `ThumbnailGenerator.CreateJpeg` returns JPEG bytes, which `ThumbnailCache` stores; the WinForms side turns bytes or `SKBitmap`s into images (`ThumbnailImages`, `SkiaBridge`). `ImageOpsTests` pins the orientation maths pixel by pixel. TIFF is the one common format Skia can't decode, so it goes through Magick.

The read pipeline is split too: the toponomy picker (`ToponomyPicker`) and the report box (`ReportBox`) live in the WinForms project behind `IUiHost`; `ReadExifData` and `ReadTrackFile` are in Core and find files through `HelperVariables.DirectoryElements`, not the `ListView`.

Start-up, favourites, the version checks and the changelog logic are in Core as well (`AppStartup`, `Favourites`, `APIVersionCheckers`, `ChangelogNotes`, `DataPointInteractions`); what they need from a window goes through `IUiHost` (`ExitApplication`, `ReloadFavouritesDropDown`, `ShowChangelog`). `AppStartup.AppSetupInitialiseStartupFolder` returns the folder instead of filling a text box, and `HelperVariables.ColumnOrderDefaults` holds the default column order that `FileListView` used to own.

What stays in the WinForms project is WinForms by nature: `Helpers/UI/*` (`ThemeHelper`, `ControlTraversal`, `FormPositioning`, `DarkDisabledText`, `ControlTextApplier`, `ControlResourceManager`, `WinFormsDialogs`, `ToponomyPicker`, `ReportBox`, `SkiaBridge`), `ThumbnailImages`, `ReadGetImagePreviews` (drives a `PictureBox`), `ImageExifRotation` (System.Drawing), `WebView2Check` (the Avalonia app brings its own WebView2 reference) and `AutoUpdaterCallbacks` (AutoUpdater.NET is a WinForms package; the Avalonia app will need another updater).

## Avalonia themes (avalonia-port branch)

Views in `GeoTagNinja.Avalonia` never use literal colours: they bind `{DynamicResource Brush.Surface}`, `Brush.SurfaceAlt`, `Brush.Text`, `Brush.TextDisabled`, `Brush.Border` and `Brush.Accent`, which `Themes/Semantic.axaml` defines per Light and Dark variant. `Themes/ThemeService.cs` holds the registry (`ThemeService.Themes`) and applies a theme: it sets `RequestedThemeVariant` and merges the theme's optional override dictionary after `Semantic.axaml`. To add a theme, add a dictionary that redefines some `Brush.*` keys under `ThemeDictionaries` for its base variant, and one `ThemeDefinition` line. The choice is stored by `IThemePreferenceStore` (a text file in `%APPDATA%\GeoTagNinja` for now; it moves to the SQLite settings once the Avalonia start-up opens that database). Theme names are English literals until the localisation phase.

The base theme is **FluentAvalonia** (`FluentAvaloniaUI` 3.1, MIT, built for Avalonia 12; community library, not Accelerate), declared in `App.axaml` instead of the stock `FluentTheme`. It gives the Windows 11 look (rounded controls, Segoe UI Variable, the user's Windows accent colour) and ships its own DataGrid styles, so the Avalonia DataGrid `StyleInclude` is gone. `MainWindow` asks for a Mica backdrop (`TransparencyLevelHint="Mica,AcrylicBlur,None"`, falling back to a plain surface on Windows 10); its background is transparent so the backdrop shows. Every dialog asks for the same backdrop and has a transparent background. Two more semantic brushes, `Brush.Hover` and `Brush.SelectedSubtle`, style thumbnail tiles (rounded, hover, translucent accent plus an accent border when selected). Icon buttons use `Segoe Fluent Icons` with `Segoe MDL2 Assets` as the Windows 10 fallback.

## Avalonia shell (avalonia-port branch)

`GeoTagNinja.Avalonia` reuses Core's start-up and folder reading unchanged. `App` registers `AvaloniaUiHost` as `UiServices.Host` (the Avalonia answer to every "tell the user / refresh the list" call in Core), shows `MainWindow`, and `Startup/AvaloniaStartup` then runs the same steps as `FrmMainApp` (database, settings, language, favourites, rules) and starts ExifTool. `MainViewModel.OpenFolderAsync` scans a folder through `DirectoryElementCollection` (rows appear as files are found), then `StartBackgroundMetadataRead` fills the metadata columns; `FileRowViewModel` just wraps a `DirectoryElement`. Things to know:

- The file list is Avalonia's `DataGrid` (MIT but deprecated upstream; its successor TreeDataGrid is an Accelerate component, which CLAUDE.md rules out). If it proves too limited, the options are a hand-built virtualised list or the free "Table" control Avalonia promised for v12 (not published yet).
- The Avalonia exe shares `%APPDATA%\GeoTagNinja` (settings database, ExifTool install) with the WinForms app but logs to `logfile-avalonia.txt`. It needs the same ExifTool files under `Resources` (copied by the csproj) and, because Core uses System.Data.SQLite 2.x, the `SQLitePCLRaw.*` packages listed in its csproj.
- Dialogs, the map, the thumbnail view, editing and localisation are not ported yet; `AvaloniaUiHost` logs and does nothing for those Core calls.
- Thumbnails and preview: `View > Thumbnails` swaps the grid for tiles (`ItemsRepeater`, the MIT `Avalonia.Controls.ItemsRepeater` package, which creates only the tiles on screen). `ThumbnailService` runs Core's `ThumbnailWorker` and `ThumbnailProvider` for the open folder (only while the tiles are showing); a tile decodes its picture from Core's `ThumbnailCache` when it appears and frees it when it scrolls away, so a big folder holds a few dozen bitmaps. Selecting one file loads its preview through `Core/Helpers/Exif/PreviewLoader` (a UI-free copy of the WinForms preview logic that returns a SkiaSharp bitmap; WinForms can move over to it later). Selection lives in `MainViewModel` (rows' `IsSelected`), shared by the grid and the tiles.
- Map: `Controls/WebView2Host` is a `NativeControlHost` (a real child window) with the WebView2 controller created inside it, since Avalonia's own WebView is an Accelerate component. Being a native window it is drawn above everything Avalonia draws: keep popups away from it. The page and its logic are UI-free and live in Core (`Helpers/Map`): `MapPage` builds `Resources/map.html` from its template, `MapScripts` makes the JavaScript that moves the markers without reloading the page, `MapState` reads the page's messages (click, drag, zoom, layer, visible area). `MapViewModel` joins them to the selection and the browser. Not ported yet: track overlays, field-of-view cones, destination lines and writing a picked position to files (WinForms builds those in `FrmMainApp`); WebView2 runtime installation (the pane just says the map needs the runtime). The window layout deliberately mirrors WinForms (list over preview on the left, map on the right); movable panels would need a docking library (for example Dock.Avalonia, MIT) and are left for later.
- Folder tree: `FolderTreeViewModel` and `FolderNodeViewModel` over Core's `FolderTreeSource` (drives, sub-folders, the path down to a folder) and `FolderBookmarks` (favourites). A node reads its sub-folders off the UI thread when first expanded; `SelectFolderAsync` expands the tree to a folder and selects it without that counting as the user choosing it (which would navigate). It stores shown/hidden, width and favourites in the same settings rows as the WinForms tree (`folderTreeVisible`, `folderTreeWidth`, `folderBookmarks`), through `MenuSettings`, which moved to Core for this. The "unsaved edits, change folder anyway?" question is asked inside `MainViewModel.OpenFolderAsync` (so tree, address bar, Up and F5 all go through it) and on window closing.
- Editing (first slice): `MainViewModel.ApplyPositionToSelectionAsync` stages latitude, longitude and the Coordinates composite at `Stage3ReadyToWrite` on the selected files, and with the user's yes also the place names via Core's `ToponomyStaging.StageFromPosition` (web lookup off the UI thread; files with no result can then have their old place names blanked). `SaveAsync(selectedOnly)` waits for `FileLocking`, runs `WriteSaveToFile.ExifWriteExifToFile` and redraws the rows. Rows show pending edits through `FileRowViewModel.IsDirty`. Not ported yet: the Edit File Data dialog, the drag-end prompt, the remember-my-choice box on the place-name question.
- Wait box and icons: `PleaseWaitWindow` is shown modally by `MainWindow.OnScanningChanged` while `MainViewModel.IsScanning` (only after 400 ms, so small folders don't flash it). Cancel stops only the scan (its own linked token), and the files found so far are still read, as in WinForms. Core's `SetWaitStage` reaches it through `AvaloniaUiHost` (`IsParsing`). Texts are WinForms' localised ones, with `&&` turned into `&`. `ShellIcons` fetches the shell's small icon once per extension (via `System.Drawing.Common`, Windows-only) for the Name column.
- Sorting and big folders: `Core/Model/DirectoryElementComparer` is the one ordering (groups: `..`, drives, folders, files, which never flip with the direction; within a group the typed value of the newest version, so unwritten edits sort as shown; empty first), tested in `DirectoryElementComparerTests`. `MainViewModel.SortBy` toggles the column; the grid's own text sort is bypassed (`DataGrid.Sorting` handled) and the header shows an arrow. Rows are swapped in with one Reset (`BulkObservableCollection.ReplaceAll`). Found files and finished metadata reads are batched about every 100 ms (`QueueNewRow`, `QueueRefresh`) instead of one UI post each; rows are sorted once after the scan and again after the metadata read, as WinForms does. Test folder: 8,000 copies of a small JPEG.
- Edit file data (first slice): `Core/Helpers/Exif/EditSession` is the UI-free state (stages typed text as Stage 1, shows Stage 1 > Stage 3 > Original, `Commit` moves Stage 1 to the write queue and refreshes the Coordinates composite, `Cancel` drops it; no Stage 2 baseline any more: a change is a text that differs from what the field shows). `EditFormLayout` is the table of tabs and fields; `EditFileViewModel`/`EditFieldViewModel` and `EditFileDataWindow` build the dialog from it, so a new field is one line in the table. Numbers and dates are validated before staging (red border). **Control types follow WinForms** (the maintainer's rule): text fields are TextBoxes, latitude/longitude/altitude/direction are NumericUpDowns (`EditFieldDefinition.Decimals`; numbers stay invariant, so the box is told `NumberFormatInfo.InvariantInfo`), country and country code are editable ComboBoxes kept in step through `LanguageTZ`, the time zone is a ComboBox plus a "use DST" CheckBox plus the read-only offset (`EditFieldKind.Offset`), and the dialog has the framed file list and the picture preview on the left like the WinForms form. **Date/time tab:** `Core/Helpers/Exif/EditDates` holds the rules (the date shown is Stage 1 > Stage 3 > Original; a time shift is the *file's own* date plus the shift, never the date already shown; the four shift numbers are staged too so they come back when you return to the file), `EditDateGroupViewModel` is one group (Avalonia has no single DateTimePicker, so a CalendarDatePicker plus a TimePicker with seconds, four NumericUpDowns with the WinForms limits, two RadioButtons, Insert and "Use TakenDate" buttons). Insert gives a file without a date one (now); shift mode is only offered when the file has a date to shift. Switching back to "fixed date" drops the shift and returns to the original date, as in WinForms, but, unlike there, zeroing the shift boxes does not flip the radio buttons. `Services/Mnemonics.Strip` removes WinForms access-key markers (`&File`) but keeps a plain `&` before a space ("Date & Time"). **Location tab extras:** `Core/Helpers/Exif/EditLocation` (compass points, clipboard "lat, lon" pair parsing in the user's and the invariant culture, altitude from GeoNames in the user's unit, Remove geodata through `DataPointInteractions`), the degrees-minutes-seconds box beside each coordinate (`Sexagesimal`, committed on losing focus or Enter), the compass ComboBox beside the image direction, "Get from Web" for the altitude, the toponomy buttons for this file and for all files, Remove GPS and Location data on every file selected in the (multi-select) list, and Ctrl+V of a coordinate pair anywhere in the dialog. **Double-click** on any file (grid or tile) opens the dialog; a file whose metadata is still being read is moved to the front of the read and the dialog opens when it is done (`DirectoryElement.IsMetadataReadDone`: a file with no metadata at all never becomes `IsHydrated`, so it needs this flag; WinForms refused such files, the port does not). **Main icon strip** (above the folder path, `Assets/Toolbar/*.png` are the WinForms icons extracted from `FrmMainApp.resx`, tooltips from the same `tsb_*` keys via `MainViewModel.LoadToolbarCaptions`): Save, Refresh, Edit, Get toponomy for all, Remove location data, Feedback, Bug report and Donate are in; add each remaining icon (Import GPX, Export GPX, which sit after Remove location data, before the first separator) in `MainWindow.axaml` when its feature is ported. The bitmaps are dark blues and reds, so each button sits on `Brush.IconChip` (a light chip on the dark theme, none on light; `Brush.IconChipHover` on hover), defined per theme in `Semantic.axaml`. Body text is 12 px (`ControlContentThemeFontSize` in `App.axaml`), like Visual Studio, and the grid, tree, buttons and boxes have a 22-24 px minimum height (styles at the end of `App.axaml`) instead of the theme's 32. **Keywords, Source and Contact tabs:** the keyword-style fields (`EditFieldKind.List`) are an editable ComboBox entry (Enter adds, `EditFieldViewModel.AddEntry`) over a multi-select ListBox (Delete removes, `RemoveItems`); the staged text is the items one per line, as `TagList` writes them. Single-line free-text fields are editable ComboBoxes that offer `FieldHistory`; the Location tab's State, City and Sublocation stay text boxes. Every free-text field has the "..." menu (Insert from, Copy to, Copy Selection to Categories/Keywords, Most Recently Used, Forget), built in `EditFileDataWindow.axaml.cs` over `EditFileViewModel.MenuFields/ValueOf/SetFieldValue`. `EditSession.RememberHistory` stores the entered values on OK. **Geo-keyword sync:** `Core/Helpers/Exif/EditKeywordSync` (over `GeoKeywordSync`, honouring the "sync geo keywords" setting) re-matches the place-name keywords when a location field is left (`OnTabLostFocus`, not per keystroke), after Get from web, Remove location data and a pasted position, and for every edited file on OK; saving still covers files not edited in the dialog. **Templates and Load from Image:** the three buttons under the tabs open `EditTemplateWindow` (view model `EditTemplateViewModel`, mode None/Save/Load: an optional name over a ticked list of groups). The logic is Core's existing `EditTemplates` and `EditTemplateGroups`, plus `ReadFromImage` (the app's ExifTool and `ExifTagSetParser`, so another image reads as if it were in the list), `StageOnFile` and `Chosen`; loaded values are ordinary pending edits and the keyword sync runs after them. **Paste What:** the button "Set current values for all images selected for editing..." (enabled with several files) opens `PasteWhatWindow` (view model `PasteWhatViewModel`: Location, GPS and Dates groups with All/None, the two dates as actual date or time shift, "latest settings"). The logic is Core's `EditPaste` (the groups, which items start ticked, and `Apply`, which hands typed values through `CopyPasteTags.ApplyCopiedValue` and pastes dates through `EditDates`); the other files get ordinary pending edits. The main window's own Paste What (its copy pool, Ctrl+C and Ctrl+V) is not ported yet. The Edit form is otherwise complete.
- Columns: `Core/Helpers/Data/FileListColumnCatalogue` lists every column (the name column plus each attribute with an order ID), their captions, the cell texts (`CellText`, folders blank) and the saved layout. The layout is read from and written to the same `applayout` rows as WinForms (`lvw_FileList_clh_<Key>_index`/`_width`, width 0 = hidden), so a user's choice carries over. `MainWindow.BuildColumns` creates the DataGrid columns in code after start-up (cells bind to `FileRowViewModel[key]`); the layout is saved on closing and after `ColumnSelectionWindow` (View, Columns...). Not yet: saving after a plain drag or resize without closing normally, and a header right-click menu.

## Metadata read speed

`DirectoryElementCollection.RunHydrationInternal` reads the folder with a small pool of ExifTool processes: the collection's own plus up to five more (at most half the CPU cores, one extra per 150 files), started for the read and disposed after it. Measured: ExifTool costs about 15 ms of CPU per file whether files come one per request or in a batch of 400, but separate processes scale almost linearly (four read 1,200 files in 4.6 s). The `onUpdated` and `onProgress` callbacks are still called one at a time (under a lock), so the WinForms and Avalonia handlers need no changes. Workers share the priority work list, so visible files still come first.

## Modern .NET on avalonia-port

With net48 gone from this branch, shared code adopts modern .NET where it pays: `TimedWeb` (a shared `HttpClient`) replaces the obsolete `WebClient` subclass, and `ExifTool` uses `ProcessStartInfo.StandardInputEncoding` instead of wrapping the stdin stream. Further candidates: `System.Text.Json` for `Newtonsoft.Json`, async file and HTTP APIs, a dedicated `Lock` instead of `lock (this)`. Do these when touching the code, not as a sweep.
