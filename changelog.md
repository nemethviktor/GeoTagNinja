# GeoTagNinja Changelog

**Build 9854 [20261224]**
- NEW & UPDATED:
	- **GeoTagNinja 1.20, the last WinForms release, and the last version for Windows 7, 8, 8.1 and Windows 10 before version 1809.** GeoTagNinja 2.0 (a rewrite on Avalonia and .NET 10) needs Windows 10 version 1809 or newer, so on an older Windows this version no longer checks for updates, of itself or of ExifTool (`Check for updates` in `Settings` is unticked and greyed out, and `Check for pre-releases` is greyed out too), and a one-off message says this is the last version for your Windows. It keeps working as before and stays available on GitHub, so those machines stay on it rather than being offered 2.0. The ExifTool that comes with the app keeps working; to update it yourself, replace `exiftool.exe` and `exiftool_files` in `%APPDATA%\GeoTagNinja`.
	- JPEG XL (`.jxl`) photos now show in the preview pane (#242). The decoder is built into the app, so no Windows extension is needed.
	- The preview pane also shows AVIF, HIF, JPEG 2000, Photoshop (PSD/PSB), INSP, THM and MPO files, and RAW files with no embedded preview (some DNG, Canon CRW, Kodak DCR, Hasselblad FFF, Phase One IIQ, Mamiya MEF, Minolta MRW).
	- Thumbnails now appear for RAW files whose embedded preview only ExifTool can find (cameras newer than the RAW library, Sigma X3F).
	- Internal: the WinForms app now builds into `%LOCALAPPDATA%\build\GeoTagNinja-master\` (the Avalonia branch keeps `...\GeoTagNinja\`), so building both on one PC no longer leaves stale binaries behind, and `msbuild.ps1 -Action Test` builds before it tests and stops on a compile error.
	- Reading the metadata of a folder is several times faster: it now uses a few ExifTool processes side by side instead of one (8,000 photos took 187 s, now about 33 s; 2,310 large RAW files about 21 s). Small folders still use one process. Your photos and what is shown are unchanged.
	- The map zooms in further (#241). OpenStreetMap and both Esri layers now go to level 19 and Carto to level 20 with real tiles, and every layer lets you keep zooming to level 21 (the last tiles are stretched). The Esri layers were also drawn from 256px tiles stretched to 512px, which made them blurry; they now use the tiles at their true size, so they look sharper at the same zoom level.
	- A GPX/track import no longer tags the photos straight away (#240). Once the track has been matched, a box says `N positions have been found.` with `Cancel`, `Review` and `Apply`. `Apply` tags the photos and returns to the main window, `Review` lists, per file, the old and new coordinates (plus ExifTool's output) with `Apply` and `Cancel`, and `Cancel` leaves everything as it was (the track is not overlaid on the map either). This replaces the old "Do you want to see the report?" question that came after the tags had been applied.
	- Changing the language in `Settings` no longer needs a restart: the main window (menus, buttons, labels, tooltips and the file list column headers) switches as soon as you click `OK`, and windows opened afterwards use the new language. (Dark mode, imperial/metric and settings import still ask for a restart.) The folder tree captions and the "No image to show" text switch too.
	- The map's place search now asks for results in the app's language (GeoNames, Nominatim, and Photon where it supports that language), so place names come back in, say, Hungarian. Ranking is unchanged.
	- New setting `Check for updates (once a week)` in `Settings` (on by default, as before). Switched off, GeoTagNinja never goes online to look for a newer version of itself or of ExifTool. On Windows 7, 8, 8.1 and older Windows 10 builds the checks are now off for good and the setting is greyed out (see below).
- FIXED:
	- Non-ASCII IPTC text (place names, names, captions) was written to the file damaged: "Zürich" was stored as "ZÃ¼rich" and without the character set that IPTC needs, so other programs showed it wrong (the XMP copy was fine, which hid it). It is now written as UTF-8 with `CodedCharacterSet` set, which also repairs text this app wrote before. IPTC fields are also cut to the size the standard allows (City 32 bytes, Category 3, Caption 2000, and so on; the longer XMP copy is untouched): they used to be written over-long. See `tag-audit.md` for the check of every tag.
	- The time zone offset was written to `OffsetTime` (the offset of the modification date) and not to `OffsetTimeDigitized` (the offset of `Create Date`). The image direction box no longer accepts 360 (EXIF allows 0 to 359.99).
	- Altitude below sea level. A file's `GPSAltitude` is always a positive number and `GPSAltitudeRef` says above or below, but the sign was only looked at when writing, never when reading: a photo with 12 m below sea level showed as +12 m and was written back as above sea level the next time you saved the altitude, and a GPX track point with a negative elevation came in positive. The reference is now read (also for the `.xmp` sidecar of a track import) and applied, and written as the specification wants it: the positive altitude plus `GPSAltitudeRef` (`Below Sea Level` where it applies), for the `XMP` tag as well (it used to get a negative number and no reference, and a deleted XMP altitude left its reference behind). The altitude box in the Edit dialog also accepted nothing below 0 (a below-sea-level altitude was shown as 0); it now takes down to -65536.
	- The `Question` box that asks whether to look up place names, and the other boxes that name a kind of message as their title, had an empty title (the translated titles were never looked up).
	- Exporting a track from photos that have no position in the file itself (RAW photos whose position is only in the `.xmp` sidecar, for instance) wrote an empty track file and still said `GPX File Export Completed`. It now warns that the track holds no points.
	- Text that was English only is now translated: the `What's new` / update window (title, `Update now`, `Later`, the tick box and the lines above the notes), the plain update question, the About box labels, the Help window title and the new Windows-7 message.
	- A new ExifTool downloaded by the weekly check is now saved under a temporary name until it is complete, and one that will not unpack is dropped. Before, closing GeoTagNinja while it was downloading left a cut-off zip that failed to unpack on every later start, so ExifTool never updated.
	- `Import favourites from GeoSetter` was repaired: names with accents or non-Latin letters came in garbled, altitudes with decimals were read as 0 and an altitude of exactly 0 was marked "below sea level", an entry without a readable position was put at 0, 0 (in the Gulf of Guinea) instead of being skipped, and importing over a favourite of the same name wiped its keywords. A crafted zip can no longer write files outside the import folder (only `favorites.xml` is taken out of it).
	- Favourite names are now matched without regard to letter case ("paris" and "Paris" are one favourite). `Save Photo` with a folder, or a photo that has no position, selected now says so instead of saving a favourite at nothing, and choosing a favourite that no longer exists no longer crashes the main window.
	- Custom rules (`Settings` > `Custom Rules`) now match upper and lower case the same way on every PC. On a Turkish or Azeri Windows, `I` and `i` were not treated as the same letter, so a rule such as "Contains Istanbul" could miss "istanbul", and the comparison also depended on the PC's language settings.
	- With `Include predetermined countries` ticked, a country whose city comes from a fixed GeoNames level (say Germany, where the city is `AdminName2`) lost that city whenever none of your rules matched: the city, state and sublocation were reset as if the country had no fixed level. They now keep the normal result when no rule applies.
	- `Remove cached data` (the file list's right-click menu) said data had been removed whenever the session had any cached places at all; it now says so only when it found something for the selected photos.
	- `Open coordinates in ...` on a photo with no position opened a web page with empty coordinates; it now says there are no coordinates.
	- `Select None` (right-click menu) left selected folders selected; it now clears everything.
	- `Batch Rename` fixes: a name that begins with a Windows device name followed by an extension (`CON.txt`, `lpt1.backup`) is now refused like `CON` itself; a folder that has the new name now counts as a clash in the preview instead of failing halfway; changing only the extension of a photo that has an XMP sidecar no longer tries to move the sidecar onto itself; a folder made for a move or copy that then fails (or is cancelled at the pre-check) is removed again; saving a preset under a name that differs only in letter case replaces the existing preset instead of making a second one.
	- Paste (`Ctrl+Shift+V`) with `Paste What`: when both the Taken and the Create date were pasted as time shifts, only the Taken date was written (the Create date was skipped). A photo with no date of its own got "now" plus the shift as its date; it is left without one now. Selected folders are no longer pasted onto.
	- A negative altitude (below sea level) was saved as a positive one, and an altitude of exactly 0 was marked as below sea level. The sign is kept now and 0 is "above".
	- After you removed a tag (say the GPS position) and saved, the file list kept showing the old value until the folder was read again. It now clears at once.
	- Internal: the build now fails when a file the app cannot run without (SQLite's native DLLs among them) is missing from the output folder, the installer refuses to build without one, and the finished MSI is checked for each of them (the list is `GeoTagNinja.Setup/RequiredFiles.txt`), after a report (issue 239) of the app not starting with a SQLite DLL error. The published build 9823 installer does contain the SQLite DLLs, so the cause of that report is still being investigated.
	- Installing over a copy made by the old (Visual Studio) installer left two "GeoTagNinja" entries in Windows' installed apps. The new installer only recognised older installs marked as English; the old one was language-neutral. It now removes those too. If you already have two entries, uninstall the older one (the one without the long version number) once.
	- The "what's new" notes shown after an update could come up blank. They are now shown once the main window is on screen (not from inside its start-up), and fall back to plain text if the page doesn't load.

**Build 9823 [20261123]**
- NEW & UPDATED:
	- Internal: the installer (now `GeoTagNinja.Setup`, still producing `GeoTagNinja_Setup.msi`, which the in-app updater downloads by that name) is now built with WiX v7 instead of the Visual Studio Installer Projects `.vdproj`, so it builds from the command line (and no longer needs Visual Studio). It keeps the same upgrade code, name and install folder, so installing it replaces an older GeoTagNinja rather than adding a second copy (it still asks "Just me" or "Everyone"). Files and translations are now picked up by wildcard, so a new language needs no installer edit, and AutoUpdater.NET's own translated dialogs are now installed too.
	- **Video files (experimental).** A new setting, `Show video files (experimental)` (off by default; it warns you when you tick it, and takes effect when you next open a folder), lists `MP4`, `MOV`, `M4V`, `3GP`, `3G2`, `LRV` and `360` files and shows the location and dates they carry (read from ExifTool's QuickTime location, `Create Date` and the phone's local `Creation Date` where there is one). Their location can be saved: it is written where players read it, as the QuickTime `Keys` and `UserData` `GPSCoordinates` (both, so a phone, Google Photos and Windows all agree; `Remove all location data` clears both). The descriptive details can be saved too, as XMP (the one metadata block a video can hold besides its location): title, caption, headline, keywords, place names (city, state, country, country code, sub-location), rating, creator, copyright, source, credit, contact details and the like. Dates can't be saved to a video yet, nor can the values that only exist as EXIF or IPTC (ExifTool silently drops those for a video, so they are skipped with a message rather than reported as saved); the rest of the selection is written as usual. A video that shares a photo's name (an iPhone Live Photo's `.MOV`) never takes over that photo's XMP sidecar. Not done yet: video dates and time zones, and the QuickTime title/description/keyword atoms some players show (the XMP is not read by every player).
`Settings` also has an optional `Path to ffmpeg` (a file, or the folder holding it; shown in red when it points at nothing). Video files then get a real picture in the thumbnail view and the preview pane: a frame decoded by that ffmpeg when the path is valid (every codec, and a phone clip held upright comes out upright), otherwise the picture Windows Explorer would show (H.264 everywhere; HEVC/H.265, which many phones record, needs Windows' codec), and when neither can make one, a play symbol on the placeholder tile.
	- Five more file types can be opened and geotagged, all of which ExifTool can write: `AVIF`, `CRW` (older Canon RAW), `CRM` (Canon Cinema RAW Light), and Photoshop `PSD` / `PSB`. `CRW` and `CRM` take an XMP sidecar, like the other RAW formats.
	- New users now get the app in their Windows display language if it has been translated well enough (at least 80% of the text), and in English otherwise. Until now everyone started in English. Nothing is stored until you pick a language in `Settings`, so the app keeps following Windows. Existing installs keep the language they have. Simplified Chinese is recognised too: the language setting stores `zh` but the translation file is `zh-Hans`, which the app never found (it now maps one to the other); Traditional Chinese is not given the Simplified one.
	- Existing users whose app is in English but whose Windows is set to a language the app now has (translated at least 80%) get a one-off message at start-up saying so and where to switch (Settings, Language).
	- Hungarian translation (a first full draft, to be refined on Weblate). German, Spanish, French, Polish, Russian, Ukrainian, Tamil and Simplified Chinese are now complete too: the strings they were missing (the newer features such as Batch Rename, Favourites, the folder tree and the Edit File tabs) were machine-translated as a first draft. Existing translations were left as they were (apart from Spanish, see next), please correct the new ones on Weblate.
	- New translations (first drafts, machine-made, to be corrected on Weblate): Hindi, Arabic, Bengali, Portuguese (Brazilian wording), Urdu, Indonesian, Japanese, Marathi, Telugu, Turkish, Vietnamese, Korean, Persian, Swahili, Italian and Punjabi. They appear in the language list straight away, and a new user whose Windows is set to one of them gets the app in it. Arabic, Persian and Urdu are right-to-left languages: the text is translated but the windows are not mirrored.
	- Spanish: about 75 existing strings that were wrong or garbled were corrected (for example `Exif` was translated as "Salir", `Make` as "Crear", `Rating` as "Proporción", and several messages did not read as Spanish), and `Sublocation` no longer has a typo.
	- The single `Import/Export GPX/JSON Track Files` toolbar button is now two: `Import` and `Export`, each opening the existing dialog straight on the matching tab. The new button captions are translated for the existing languages.
	- A `Folder tree` at the left of the main window, as in GeoSetter: drives and folders, expanded as you open them, kept on the folder the list is showing (also when you type a path, press `Backspace` or use the up-folder button). Click a folder to go there (you are asked about unsaved edits first, as when typing a path). Hide or show it with `View` > `Folder tree`, `Ctrl+B` or its close button; the width and whether it is shown are remembered. The star menu in its header keeps your favourite folders (`Add current folder to favourites`, `Remove...`, and a list to jump to); right-clicking a folder adds or removes it too. Favourite folders are part of the application settings, so they follow `Import` / `Export`. Not to be confused with the favourite locations.
	- Internal: about 50 UI-free files (the value pipeline, settings, favourites, Batch Rename logic, `Strings.resx` and its translations) moved into a new `GeoTagNinja.Core` library that the Avalonia pre-release will share. Thumbnails are now made with SkiaSharp instead of GDI+ (same sizes and orientation handling, stored as slightly smaller JPEGs), so the shared code no longer depends on `System.Drawing`. Start-up, favourites, the version checks and the changelog logic moved there too. No other change in behaviour; the folders and namespaces are the same.
	- `Batch Rename...` (`File` menu, the file list's right-click menu, `Ctrl+Shift+R`), modelled on Adobe Bridge's: build the new name from pieces (`Text`, `New Extension`, `Current Filename`, `Preserved Filename`, `Sequence Number`, `Sequence Letter`, `Date Time`, `Metadata`, `Folder Name`, `String Substitution`, with `-` / `+` to remove or add one), choose `Rename In Same Folder`, `Move to Other Folder` or `Copy to Other Folder`, save the setup as a preset, and see the first file's new name live (`Preview` lists every file). Files are numbered in the order they are listed. `Compatibility` always applies the Windows rules (illegal characters become `_`); `Mac` and `Unix` also drop a leading full stop. The batch can't be started while any file has a problem. Name problems show as you type (a name already taken, two files getting the same name, a missing date, a path over 259 characters, unless long paths are available: see the ExifTool entry below); when you click `Rename`, what only the disk can tell is checked too, before anything moves: a file that is gone, in use by another program or being saved by GeoTagNinja, a folder that can't be written to, and (for copies and moves to another drive) too little free space. If a move still fails mid-run, everything already done is put back and you are asked whether to carry on without that file (and any file that was going to take its name) or stop with every file as it was. Names that swap or only change case work. XMP sidecars (`name.xmp`) follow their photo; a sidecar shared by a RAW and its JPEG stays with the one left behind and is copied for the renamed one. All of its text is in `Strings.resx`, so it is translated like the rest. Not done yet: `Preserve current filename in XMP Metadata` (the `Preserved Filename` piece does read `XMP-xmpMM:PreservedFileName` from files that already have it).
	- `Import` / `Export` of settings now also covers `Favourites`, `Edit Data templates`, `Edit Data field history` and `Batch Rename presets` (previously only the application settings and the two rule sets). Window layout is deliberately left out: it belongs to one machine.
	- ExifTool is now shipped as a zip of the current ExifTool 13.x (13.63) instead of the old single-file 12.87, and unpacked into `%APPDATA%\GeoTagNinja` on first start (and whenever the shipped zip is newer than what is installed there; a newer one fetched by the automatic update is never replaced). ExifTool 13 can read and write files whose full path is 260 characters or longer, which 12.x could not. The old `Resources\exiftool.exe` stays as a fallback in case the unpacking fails. The installer ships the zip too.
	- Paths of 260 characters or more now work end to end where Windows allows them (the `LongPathsEnabled` setting): the app is now marked long-path aware (it was not, although a line in the manifest suggested it), and the first time `Batch Rename...` needs to know, it tests for real whether a 270-character folder can be created. When that works and ExifTool 13 is installed, `Batch Rename...` accepts paths up to about 32,000 characters instead of stopping at 259. A file whose path is longer than the app can handle (for example with the fallback ExifTool 12) is now skipped in the metadata read with a clear line in the log, instead of a silent "File not found".
	- The ExifTool version check at start-up no longer starts a second ExifTool (through `cmd.exe`): the version is asked of the ExifTool that is already running. The "Killing exifTool failed" error that every extra ExifTool call logged is gone too (the kill could never work: the process had already exited and been closed).
	- The strip under the map is tidied into three rows: the coordinates (`Latitude` / `Longitude`), what to do with them, and `Favourites`. The six icon-only buttons now carry captions (`Show on Map`, `Save to File(s)`, `Save to Destination`, `Save Photo`, `Apply to Photos`, `Manage...`) and keep their tooltips.
	- Manage Favourites has been rebuilt (modelled on GeoSetter's Edit Location Favorites): a tree of all favourites on the left, grouped by Country, State/Province and City by default (Group By also offers Country Code and Coordinates, or No Groupings), and the selected favourite's details on the right. Duplicate and Delete act on the selected favourite and Add from selected photo makes a new one from the photo selected in the main window. The dialog now opens even when you have no favourites yet.
	- Edits are staged: Accept / Discard apply to the favourite you are on (and you are asked if you move off it with edits pending); nothing is saved until OK, and Cancel throws the lot away.
	- Favourites gained Radius [m], Auto Assign, Snap Images to Favourite Position, Altitude, Time Zone and Keywords. The radius, auto-assign, snap and time zone are now also kept when you import favourites from GeoSetter (they used to be dropped). Existing favourites keep working unchanged: the new columns are added to your settings database on first start.
	- Auto Assign works: when a photo that has coordinates is read and lies inside the radius of an auto-assign favourite (the nearest one wins), that favourite's country, state, city and sublocation are staged on the photo, and with Snap its coordinates and altitude too. They are staged like any other edit, so you review and save them as usual; photos that already have pending edits are left alone.
	- Get from Web fills a favourite's country, state, city, sublocation and time zone from GeoNames for its position, using the same lookup and custom rules as the Edit file(s) form.
	- Time Zone and Keywords are stored with the favourite only for now; loading a favourite onto photos does not apply them.
	- `Edit File(s)` has three new tabs ported from the old GeoSetter-style Edit Data dialog: `Categories/Keywords` (category, supplemental categories, keywords as add/remove lists), `Source/Description` (artist, caption writer, source, credit, URL, copyright, object name, headline, caption, special instructions) and `Contact` (byline, byline title, address, city, postal code, state/province, country, phone, e-mail, URL). The new tags are read from, and written to, both the IPTC and the XMP block where both exist.
	- The `...` button beside the text fields offers `Insert from` and `Copy to` any other field (greyed out where the source is empty), `Copy Selection to Categories` / `Keywords`, and `Most Recently Used Items` (the last 20 values typed into that field, also offered in the field's drop-down; kept in `database.sqlite`) and `Forget a Remembered Item`, which removes a typo or test entry from that list. The tab headers are as wide as the longest caption in dark mode, so `Categories/Keywords` no longer wraps. The Country, State, City and Sublocation fields on the `Location` tab have the same button.
	- `Load from Template...`, `Save as Template...` and `Load from Image...` under the tabs: save a chosen set of the current photo's values as a named template, put a template's values onto the current photo, or copy chosen values from another image. Everything loaded is staged like a hand edit, so you review and save as usual. Dates and the time zone start unticked in the picker.
	- The `Location` tab shows the coordinates also as degrees-minutes-seconds (type into either box), and gained `Image Direction` (with a compass drop-down), `Dest. Latitude` / `Dest. Longitude` (previously read-only) and a `Get from Web` button for the altitude (GeoNames' elevation model for the position above it). Image direction and destination are now written to the file, with their references.
	- New setting `Keep keywords in step with the location` (on by default). When a photo's location is changed or removed (including `Remove all location data`) and you save, the keywords that exactly equal the photo's *previous* country, country code, state, city or sublocation, and its `geo:lat=` / `geo:lon=` keywords, are replaced by ones for the new location (`Remove all location data` just removes them). Every other keyword is left alone, and nothing happens if you edited that photo's keywords yourself in the same go. With the setting off, `Remove all location data` now tells you that the keywords stay as they were (only when the files have keywords).
	- In `Edit File(s)` the keyword list now follows the location fields as you go: leave a location field (or load a template, or save) and the old place names swap for the new ones in the list, where you can still correct them before saving. Hand edits to the keywords in between are kept. An old country is also recognised by its other spellings (two- and three-letter code, English name), so `GBR` goes when `United Kingdom` does.
	- Keywords are now a real list: each keyword is written as its own entry (a keyword containing a comma used to be written back as one, glued, keyword), keywords are edited in `IPTC:Keywords` and `XMP-dc:Subject` together, and `Subject` keeps its own read-only column. The file list still shows them comma-separated.
	- The update prompt now shows what the new version brings: the changelog entries newer than your version, rendered in a window, with `Update now` / `Later`. Only released entries are ever shown (it reads the changelog as it was at the release, not the in-progress one). If the notes can't be fetched you get the plain question as before.
	- Users who take pre-releases (`Check for pre-releases`) are shown the in-progress entry as that pre-release (`Build N (pre-release)`); everyone else never sees an unreleased entry.
	- After an update, the first start shows what changed since the version you used last (once). There is a new setting, `After an update, show what has changed` (on by default), and the window has a tick to switch it off.
	- New in-app Help: press `F1` (or `Help` > `Help`) for a window with a topic list and the text on the right: getting started, the main window, tagging photos, `Edit File(s)`, favourites, GPX/KML import and export, `Batch Rename`, keyboard shortcuts, settings and troubleshooting. `F1` inside `Edit File(s)`, `Manage Favourites`, `Batch Rename`, `Import/Export GPX` and `Settings` opens it at the matching topic. The text is English-only for now.
	- Windows 7 users are told, once, that support for Windows 7 ends in 2027 (the planned move to Avalonia needs .NET 8 or newer). Nobody on a newer Windows sees it.
- BUGS & FIXES:
	- `Edit File(s)` > `Get Toponomy data` > `For This Image` threw `ArgumentOutOfRangeException` ("Value of '56' is not valid for 'index'") when the time zone it returned matched no entry in the time zone list; the search ran one item past the end of the list (#238).
	- Custom Rules: `Stop processing rules after first Country+Target match` now works for `State` and `City` rules too. Until now it only took effect for `Sublocation` rules, so with it ticked a later `State` or `City` rule could still overwrite an earlier match.
	- Saving several files in a cloud-backed folder (Proton Drive, #237) no longer saves only one file per click with "File not found" pop-ups for the rest. Files ExifTool reports as not found are now retried quietly, a second apart, for as long as each pass saves more of them; whatever still fails after that is reported as before (a few seconds later).
	- The first tag of every save was never written. Since April 2025 the command sent to ExifTool had a stray `-api` line (left behind when the warning filter was moved into the app), and ExifTool takes the line after it as that option's name and throws it away. For a photo this was hidden, because the first line was a GPS latitude that is written a second time under another name; any other first tag would have been lost. The stray line is gone.
	- On the `Import/Export GPX` dialog, the `<-- Click there set the Import Source File` (and `...Source Folder`) hint was replaced by an empty box whenever no default had been saved. It stays until you pick a path, and a saved default no longer stores the hint itself as if it were a path.
	- Applying a time shift through `Set current values for all images selected for editing` no longer swaps day and month on some files (#235). The shifted date was turned into text in one culture and read back in another; the date is now passed through as a date. Only dates where the swap would also be a valid date (day 12 or less) were visibly affected.
	- In `Edit File(s)`, a pasted time shift on a photo is now applied to that photo's own original date, and the `Create Date` picker uses the `Create Date` shift (it used the `Taken Date` shift, and the shift was added to a blank date rather than the photo's date).
	- Sorting by `Taken Date` (or any other metadata column) no longer leaves part of the list out of order (#234). Rows were only ordered when a header was clicked, so values still being read in the background were missed. The list now sorts again when the read finishes (in a big folder that can take minutes, so the status bar now says "Reading metadata: 800 of 2400" until then instead of "Ready"), and the sort uses the same (newest, including not-yet-saved) value that the cell shows.
	- The changelog link in the update information pointed at `changeLog.md`, which doesn't exist on GitHub (paths are case-sensitive); it is `changelog.md`.
	- In Dark Mode the text of disabled labels, check boxes, radio buttons, buttons and group box captions was near-black on near-black and unreadable; it is now drawn in a muted grey (`DarkDisabledText`, applied by `ThemeHelper.ApplyTo`, so it covers every themed form).
	- Saving a photo's location over an existing favourite no longer stores the app's "no value" marker (-) in empty location fields.
	- The taskbar progress indicator no longer gets stuck part-way (for example at half, "1 of 2") after a quick metadata read of a small folder. The final "finished" report used to overtake the queued progress reports.
	
**Build 9807 [20261107]**
- NEW & UPDATED:
	- `Export` track as `KML` as well as GPX: in the `Import/Export GPX` form's `Export` tab the save dialog now offers `GPX` and `KML`, and the extension you choose picks the format. The KML is a Google `gx:Track` (timestamps plus coordinates, as read by Google Earth, GPSBabel and ExifTool), based on ExifTool's `kml_track.fmt`, so it can be imported straight back with `Import` (and `Import` already read `.kml`). The timestamp-type choice applies as for GPX. `Include altitude` writes absolute altitudes (otherwise altitude is written as 0 with `clampToGround`, because ExifTool's KML reader insists on three numbers per point); photos missing a coordinate, timestamp or (with that option) altitude are left out of the track.
	- `Thumbnail View` has moved from `Settings` to a new `View` menu (`View` > `Details` / `Thumbnails`) and can be switched at any time without restarting. The `Show Thumbnails` tick in `Settings` is gone; your previous choice carries over because it is stored under the same setting.
	- The thumbnail size can be changed on the fly, as in other image browsers: `Ctrl` + mouse wheel over the thumbnails, the slider at the bottom right of the file list, or `View` > `Thumbnail Size` (four presets, plus `Ctrl` `-` / `Ctrl` `+`). The size is remembered.
	- The thumbnail view is now a purpose-built control instead of the list's icon mode. It draws only the pictures on screen, so memory no longer grows with the number of files, folders of any size scroll smoothly, and thumbnails keep their proportions (no more black bars). You can sort it from `View` > `Sort By`, rename a file with `F2`, select several pictures by dragging a rectangle over empty space, and right-click (or `Shift`+`F10`) for the same actions menu as the list; filtering by column is still `Details` only.
	- The metadata (coordinates, dates, ...) of the rows you can see is now read first, then the next screenful, then the rest of the folder, instead of strictly top to bottom.
	- Thumbnails are remembered between sessions: an in-memory cache (512 MB cap) backed by a small database, `thumbnailcache.sqlite`, in the app's data folder (256 MB cap, entries unused for 90 days are dropped). Reopening a folder you have browsed before shows its thumbnails almost immediately. It is safe to delete that file at any time. It is flushed and closed when the app exits; if the app was killed or crashed, the next start checks it and rebuilds it from scratch if it was damaged.
	- Much faster icon-view thumbnails. They are now built in memory by `ThumbnailGenerator` instead of via temporary JPEG files: the JPEG already inside the file (EXIF thumbnail, or the RAW's embedded preview) is used where there is one, otherwise the image is decoded at reduced size, and a full decode is the last resort. They are also generated on a few background threads (`ThumbnailWorker`), so they no longer hold up the metadata read of the next file.
	- Much faster preview pane. The preview is now produced off the UI thread, so the window no longer freezes while a large JPEG is decoded, and a newer selection cancels an older one instead of queueing behind it. RAW previews are read in-process (a right-sized JPEG embedded in the file, via LibRaw: about 1600 px for the preview pane, about 600 px for thumbnails, instead of decoding the 36-megapixel one), HEIC/WebP via Magick, and recently shown ones are cached in memory (256 MB cap). ExifTool is only asked as a last resort, and then through the ExifTool process that is already running, rather than starting `cmd.exe` and a new `exiftool.exe` for every preview as before.
	- Icon-view thumbnails are generated for the rows you can see first (then the next screenful below and above), and they now start as soon as files are found instead of waiting for each file's metadata to be read, so a big folder shows its visible thumbnails straight away and re-prioritises as you scroll.
	- ExifTool requests now take turns on the shared process (a lock), so a preview request can't interleave with the metadata read.
	- Internal: the shared logger and the "no value" sentinels no longer live on the main form (each class has its own logger, like the model classes; the sentinels are in `Model/NullEquivalents`), so the helpers and model reach into the form a little less.
- BUGS & FIXES:
	- Going up a folder (Backspace, `..`, or the up button) lands on the folder you just left, selected and scrolled into view, again; it used to land at the top of the parent unless you had entered the folder by double-click from that same parent view.
	- Opening a folder of RAW files no longer sits behind the parsing box for many seconds: every file was being read in full to checksum it before the list could continue. New files are no longer checksummed on the way in (they are read by ExifTool anyway); the checksums are filled in afterwards on background threads for the next rescan. The per-file element and sidecar lookups, which scaled with the square of the folder size, are now hash lookups.
	- The window froze for a second or two just as it appeared: the check for new ExifTool and GeoTagNinja versions made its web requests on the UI thread. They now run in the background. (In a Release build the check only runs about once a week; a Debug build does it every time.)
	- Loading a folder was slower than it needed to be because every file asked the shell for its list icon by touching the file; the icon is now looked up once per file type.
	- Opening a big folder (thousands of files) is much faster and no longer freezes the window: the list used to re-sort after every added row (3,000 files took about 20 s, now about 3 s), and each metadata update and the "files / with geodata" count scanned the whole list.
	- The window is no longer shown until the saved panel sizes have been applied and the grid has been drawn with the first folder, so the panels no longer jump into place and the grid no longer shows as an empty dark gap while it fills in.
	- When saving, an ExifTool argument was dropped if an earlier one merely contained it as text: `-IPTC:City=Foo` was lost if `-IPTC:City=Foobar` had been added before it, and a file path if a longer path containing it had. Only an exactly identical argument line is skipped now.
	- Starting the app in `Thumbnail View` left the keyboard focus on the menu bar, so the arrow keys did nothing until you clicked a picture. The thumbnails now take the focus once the window shows.
	- RAW previews and thumbnails could show portrait shots sideways: embedded RAW previews usually carry no orientation of their own, so the file's orientation is now applied.
	- Icon-view thumbnails of RAW files that needed a full decode showed the top-left corner of the picture instead of the whole picture.
	- Icon-view thumbnails were cached on disk by file name only, so two folders containing a file with the same name could show each other's thumbnail. They are now cached by full path, size and modified date, so an edited file gets a fresh thumbnail and same-named files in different folders can't clash.

**Build 9794 [20261025]**
- NEW & UPDATED:
	- Version bump to `1.19`. The installer project (`GeoTagNinja_Setup.vdproj`) was brought in line: its product version is `1.19.9794` and it has new product and package codes (same upgrade code, so it still replaces older installs).
	- Added Chinese translations via weblate
	- The GeoNames username in `Settings` is now masked like a password, with a `Show Username` checkbox to reveal it. (GeoNames only looks at the username.)
	- New users now start in dark or light mode to match Windows's "app mode" setting and, if dark, use the pale dark map (`Settings` > `Application` > `Use Dark Mode` and the map colour mode can still be changed afterwards). Existing users keep whatever they had.
	- Users upgrading from build 9778 or older get a one-time message about the map search change. The app now remembers the last build it ran (`Version.Build`) so future changes can be announced the same way; new users never see these. See `development-notes.md`.
	- The map's search box no longer needs an ArcGIS API key. It now tries GeoNames first (reusing your GeoNames username), then Photon (suggestions as you type), then Nominatim (on Enter only). The ArcGIS controls are hidden in `Settings` (not deleted, in case it returns) and a previously saved key is kept but unused.
	- Added a `Settings` > `Application` option, `Do Not Change File's Modified Date When Saving` (off by default), so adding a location to a photo no longer makes File Explorer show the date of the save instead of the date the photo was taken. It uses ExifTool's `-P`. It does not apply to a file type that has `Reset Image File DateTime to CreateDate` ticked, as that is an explicit request for a particular date.
	- The `Application` settings tab scrolls rather than the form growing when more options are added.
	- Updated `WinFormsDarkThemerNinja.Official` to 1.0.3. The package is now unsigned, so the setup project's assembly reference was updated to match (version and public key token). Nothing in the app needed changing: the `Themer` calls we use (`ApplyThemeToControl`, `ShowMessageBox`, `ShowMessageBoxWithResult`, `ThemeStyle`) are unchanged.
	- Docs: the contributor docs and the readme now cover the ThemeHelper, the test project and Release-build test gate, and the readme's feature list now covers features added since the original release.
- BUGS & FIXES:
	- Anything logged while the app was starting up (settings database, defaults, ...) was thrown away because logging was only configured afterwards, so startup problems left no trace in `logfile.txt`. Logging is now set up first.
	- A brand-new install failed at startup with SQLite `no such column: ...` (a country code such as `ZWE`) while seeding the default city-allocation rules: the values were spliced into the SQL as double-quoted literals, which newer SQLite builds treat as column names. They are now bound as parameters. Startup failures creating the database or writing the defaults are also logged now.
	- Closing the app with unsaved changes now asks Yes/No/Cancel *before* anything is shut down, and `Cancel` really keeps the app open. Previously the close handler was `async void`, so the window closed while the question or the save was still running, and `Cancel` did not stop it. The handler was also subscribed twice (designer and startup code); the duplicate is gone.
	- The VS Code `tasks.json` was stale: its Run task still looked in the old `bin\x64\Debug`, it had no Test task and it didn't use `.vscode/msbuild.ps1`. All four tasks (restore, build, run, test) now go through the script.
	- The installer project (`GeoTagNinja_Setup.vdproj`) now lives in the repo under `GeoTagNinja_Setup/` and is referenced from `GeoTagNinja.sln`, so it is version-controlled. Only the project file is tracked; the built `.msi` is git-ignored.
	- The repo no longer carries its own copy of `WebView2Loader.dll` (it was an old 1.0.3124 build). The loader now comes only from the `Microsoft.Web.WebView2` NuGet package, and a build step copies it next to the exe, so it follows package updates and the installer needs no manual refresh. The WebView2 *runtime* was never bundled: the app has always used the newest one installed on the machine.
	- The VS Code tasks and launch configuration were stale: F5 looked for the exe in the old in-repo `bin\x64\Debug`. They now use the `%LOCALAPPDATA%` build output, find MSBuild through `vswhere` (so VS 18 Insiders works) via `.vscode/msbuild.ps1`, restore with full-framework MSBuild, and gained a `Test GeoTagNinja` task.
	- The `x64` build configurations now write to the same `bin\Debug` / `bin\Release` folders as `Any CPU` (previously `bin\x64\...`), and the setup project's source paths were updated to match, so the installer packages the current build whichever platform is selected.
	- The one-off custom-rules rename in the settings database now binds its values as SQL parameters instead of double-quoted literals, which newer SQLite builds may reject.
	- Updating to `System.Data.SQLite` 2.x broke startup with `Unable to load DLL 'e_sqlite3'`: that version no longer bundles its native library. `SQLitePCLRaw.lib.e_sqlite3` is now referenced and its x64 `e_sqlite3.dll` copied next to the exe.
	- A failure during startup (e.g. SQLite failing to load) used to be swallowed, leaving an invisible, unkillable process. The app now shows an error message, logs it and exits.
	- With `Do Not Download Altitude` ticked, pulling toponomy data in a comma-decimal locale (e.g. `de-DE`) multiplied the existing altitude by 100 (`135,41` became `13541`). The fallback altitude was rendered with the current culture and then read back invariantly; it is now invariant end to end, and the Edit dialog passes the numeric control's value instead of its culture-formatted text.
	- A string attribute that was blanked could be written into the file as a literal `-` instead of deleting the tag; the save now treats the display placeholder as a blank.
	- Build output (`bin\` and `obj\`) now goes to `%LOCALAPPDATA%\build\GeoTagNinja\<project>\` via a new `Directory.Build.props`, so rebuilding no longer churns the synced repository folder. The setup project's two hardcoded native-DLL paths were updated to match.
	- Docs: moved `docs/` to the repository root, and split the non-layout notes out of `project-layout.md` into `development-notes.md`.

**Build 9778 [20261009]**
- NEW & UPDATED:
	- Added option ref #220 to disable downloading of Altitude data from the API. The default is to download Altitude data.
	- Unleased Claude on the code. Cost me $100. I await bug reports.
	- Added some Tests
- BUGS & FIXES:
	- Fix #215 `GPSDOP`/`GPSHPositioningError` not being processed.
	- Fix #221 OneDrive/Google Drive folders and files not being properly processed at all.
	- Fix #222 OneDrive/Google Drive folders and files not being properly processed when set to online-only.
	- Fixed an issue whereby importing data would fail due to nonexisting database
	- Fix #217 Multimonitor right-click crashing the app
	- Fix #224 `Retain Zoom` setting not respected + Fix map redrawing/reloading fully on every click even when the newly selected point is already in view
	- Fixed untranslated strings showing up at startup
	- Fixed Destination path arrows missing on the in-app map (WebView2 couldn't resolve the relative script path for the polyline decorator plugin)
	- Fixed another ExifTool-update-related issue. Apparently the actual download source has been moved to SourceForge.

**Build 9654 [20260607]**
- NEW & UPDATED:
	- Add column filtering #205
	- _Finally_ got around to bringing in the streaing data logic. No more lengthy "please wait" box! (It's still there, but for a lot less time.)
	- As a direct outcome of the above now we have rename (`F2`) and delete (`del`) capabilities #206
	- Version bump to `1.18` - well overdue.
	- Merged PR #211 - opt-in to keep map visible without refreshing.
	- Also ref #212 rewrote the ExifTool wrapper/parser to only care about the tags we need. This speeds up parsing tremendously.
- BUGS & FIXES:
	- Patch fractional text values not working in GPX import (#207)
	- `Remove All Geodata` should remove `GPSDOP` and `GPSHPositioningError`
	- Fix #212 image rotation not being respected for jpgs

**Build 9600 [20260414]**
- NEW & UPDATED:
 	- Add option for user to set whether to remember map zoom level within a session ref #199
- BUGS & FIXES:
 	- Fix #197 column name mismatches in internal datatables
	- Removed the ability to restart the app from within the app as it was causing continued headaches.
	- Hopefully fix issues with OSM Referrers. #200, #201, #202

**Build 9519 [20260123] // Build 9520 [20260124]**
- NEW & UPDATED:
	- Added `Use Last Used Folder` (for startup purposes) #191
	- Added `Carto` as map layer option ref #192 partial solution for "always English" map
	- Added a TOC to the readme. (via [this tool](https://www.docstomarkdown.pro/markdown-table-of-contents-generator-free/))
	- There's now also a Spanish translation stub via Weblate but it's empty.
- BUGS & FIXES:
	- Revamped theming internally
	- Fixed GeoNames API warnings not being relayed to the user
	- Build 9520 fixes a theming error introduced in Build 9519 - Ref #196

**Build 9458 [20251123]**
- NEW & UPDATED:
	- Added some context menus, `Select All/None/Invert`, `CopyPaste` etc
	- Added a `Donate` dropdown in case anybody feels like...
	- Added a `Save Selected` item to the `File` menu
- BUGS & FIXES:
	- Fixed Auto-Updater possibly misbehaving

**Build 9456 [20251121]**
- NEW & UPDATED:
	- Slightly changed `Dark Mode` colours to match the real ones.
	- Added German translations (via Weblate).
	- There's now also a Ukranian translation stub on Weblate but it's empty.
	- Added a new layer to the map (`Streets ESRI`) - I've had problems with OSM lately; possibly a Leaflet issue but this is a reasonable fallback.
	- My free Resharper licence has run out and they are no longer renewing small projects like mine so I have switched to Visual Studio 2026 and applied auto-reformatting of files. Rather in one go than bit-by-bit but I think it's for the better.
	- Added GPS Dilution Of Precision (`GPSDOP`) and GPS Horizontal Positioning Error calc (`GPSHPositioningError`) as new columns #187
- BUGS & FIXES:
	- Fixed #186 Favourites being saved with wrong Latitude info.
	- Fixed map attribution not showing.
	- Fixed packages.config being totally wrong. No clue what had happened there. 

**Build 9387 [20250912]** 
- NEW & UPDATED:
	- Capability to save certain defaults on the Import GPX Form #174
	- App version Bump 1.17 - should have done that w/ the last public release.
	- Added Polish Translations (via Weblate).
	- Added some basic feedback to the completion of the GPX Export. (aka `Files exported successfully`)
	- Added a Splash Screen. Bit of a gimmick but on slower computers it may be of some use.
- BUGS & FIXES:
	- Fixed app restart not working...hopefully (ref #175)
	- Fixed that the Installer forgot to add a relevant DLL file and so Magick wasn't working.
	- Fixed GPX Export not working properly when the desination path contained spaces. #179

**Build 9300 [20250618]** 
- NEW & UPDATED:
	- Added optional Satellite view layer to the map
	- Thumbnail view #164. Rudimentary and needs testing. Enable/Disable within `Settings` (requires app restart).
	- There is now a Russian translation stub (via Weblate) but it's empty. I've changed the code not to show empty languages. 
- BUGS & FIXES:
	- Added some logic to ignore certain particular warnings cropping up when saving files #159
	- Fix Custom Rules not working properly with the `TargetPointName` attribute
	- Fix API language selection not respected

**Build 9196 [20250306]** 
- NEW & UPDATED:
	- Added a `CancellationToken` to the Parsing of `DirectoryElements` (aka you can now cancel loading a folder.) #120
- BUGS & FIXES:
	- Changed the Translation/resources logic into a single file. I realised that having 10 different files would yield 20+ PRs if anyone does an update and it's annoying.
	- Fixed half of the translations not actually working because...not even sure why. My bad nonetheless.
	- Fixed the time element of the `TakenDate`/`CreateDate` not being read properly after modify #147
	- Fixed HEIC previews misbehaving #152
	- Fixed the `No access to API` error cropping up multiple times #153
	- Fixed Import (settings) not working due to localisation issues
	- Fixed DateTime copypaste not working and  not being handled properly on some Cultures [eg en-AU] #155

**Build 9102 [20241202]** 
- NEW & UPDATED:
	- I've moved the whole logic of languages being held in CSV files to RESx files.
	- Added ExifTool version number to the info within the `About` Form/Box.
	- Added the `GPSDOP` tag's handling into the GPX Import logic. This requires ExifTool 13.04 or newer. Ref ticket #121.
	- Added a Flat Mode ref Ticket #123 - this is a little experimental atm but should work.
	- Added the build number to the `Text` of `FrmMain`. I know this is a bit gimmicky but I like it.
	- App version Bump 1.16
- BUGS & FIXES:
	- I've moved the startup methods to be async/awaited. Hopefully this will hide random occurrences of stuff like `tmi_Help`. 
	- Also revamped how column orders are handled internally.
	- _Hopefully_ fixed the f....ing SQL Interop issues that occasionally crop up post-installation. It's a bug in VS Installer/Project config and is mighty annoying because it doesn't come up much in debug.
	- Updated the icon naming on the Desktop. For some obscure reason I had it coded with an extraneous space.

**Build 9054 [20241015]** 
- NEW & UPDATED:
	- Rewrote the SQL handling logic to use DataTables and Transactions rather than write ~~everyone~~ everything [_I swear guv I was sober..._] on a one-by-one basis. Jolly achievement for someone that claims to be a SQL dev rather than a C# dev but alas. 
	- When using copy-paste the Coordinates will now be default-enabled for paste. It's logical that people would want to paste this piece of data if available.
- BUGS & FIXES:
	- Application should no longer crash when encountering an invalid piece of Exif data #118
	- Added some logic to enable returning to `C:\` if the user enters a 'fake' folder name.
	- `Restart Now` (within Settings) should hopefully work as expected #119
	- Kinda fixed the `Do you want to save the write-Q?` box cropping up twice upon app-close.

**Build 8973 [20240726]** 
- NEW & UPDATED:
	- Added an option to Overlay GPX Coordinate Tracks onto the map. This can be found within the Import GPX Tracks Form, at the bottom. Experimental. #107
	- Panel sizes on the `FrmMainApp` should should now be stored/restored across sessions. #109
	- Added GPX Track Export functionality #114
	- Added the parsing of `GPSDateTime` tags as a read-only item.
	- Updated the ExifTool-update process to handle the new multi-file package. A mighty annoying move tbh but alas. Anyone experiencing an extra 3 sec delay upon exit, don't complain to me, script now has to extract and move 500 files instead of one.
	- Added some logic to check if a file had already been process within the session (ie you are reloading a folder or navigating back into a folder you've already visited). If so then the file won't be processed again unless changed.
		- This somewhat reintroduces the logic eliminated in `build 8391` but less awkwardly. The tradeoff with this is that the app needs to take a checksum of each and every file each time the user does a refresh. This is computer/performance dependent but I tested on 3GB data of 170 files and...
			- 1st time "enter folder" took around 9 seconds
			- Consecutive "enter same folder/refresh" took around 3 seconds. 
			- That on a Ryzen 7 5850 + PCIE3 SSD
	- App Version Bump: 1.15

- BUGS & FIXES:
	- Changed the way auto-updater works. It was taking `PublishedDate` as a basis for Build number, which wasn't entirely correct. #110

**Build 8897 [20240511]** 
- NEW & UPDATED:
	- Dark Mode should now apply to GPX Import Report
	- Custom MessageBoxes should now respect hotkeys in certain cases
	- Added PNG and WEBP file support
	- Added an auto-updater. It's a bit tricky to test but I think it works. Report bugs pls.
	- Updated some of the underlying packages; removed x86 references to SQLite 

- BUGS & FIXES:
	- Patched GPX Import Report re #105

**Build 8834 [20240309]**
- NEW & UPDATED:
	- Paste coordinate-pair string from clipboard into Edit Form (see readme about this or the tooltip in the Edit Form) #100
	- Added a button to the Edit Form to move to the next image when there's a multi-selection (Apply & Move to Next) [also #100]
	- Bumped ExifTool to v12.77
	- Rewrote the logic of updating for ExifTool, from now onwards, it should be automatic.

- BUGS & FIXES:
	- Added an extra warning if the file-save fails for what's likely a UTF path error #98
	- Added a check to ensure that files have the necessary data before attempting to create FOV re #99
	- Patched two vaguely related issues regarding SQLITE REPLACE and LastLat/Lng read on startup when not using EN-xx culture.
	- While at it also patched a cleanup issue with the SQLite database.

**Build 8768/8822 [20240103] (released 20240216)**
- NEW & UPDATED:
	- Long-pressing a point on the map will now offer the user to save the map location to the image so that there's no need for extra click #91
	- Added functionality as per #92 to drag the map marker and allow the user to add the new value to the selected image(s).
	- Added toponomymName to the options within Custom City Allocation Rules
	- Changed how file names with `[]` chars are handled for saving.
	- Bumped ExifTool to v12.72
- BUGS & FIXES:
	- Fixed an issue re #93 Open Coords in API misbehaving. 
	- Fixed Custom Rules panel breaking because the object type was wrong due to an earlier logic-consolidation.
	- Fixed Copy-Paste empty Direction value showing as 0 on the map.
	- Fixed Copy-Paste empty Destination value breaking the the map when selecting multiple files.
	- Run a spell checker on the readme....

**Build 8680 [20231007]** 
- NEW & UPDATED:
	- App Version Bump: 1.14
	- Implemented an Export/Import functionality for Settings and Custom Rules
	- Bumped ExifTool to v12.67
	- All message boxes and dialogs, including the rewritten `About` box, now share the same custom dialog classes and follow Dark Mode.
	- Further Dark Mode work: menu strip item colours, the `About` box, dialogs and the order in which dark mode is initialised.
	- Added the capability to Restart the app immediately if the user wants so in the Settings
	- Added support for previewing HEIC images
	- Added two read-only columns, `IPTC Keywords` and `XMP Subject`.
- BUGS & FIXES:
	- Fixed Country DropDown not displaying anything if the existing data wasn't on the predefined list. It now takes value from CountryCode
	- Fixed Date Shift misbehaving 
	- Fixed newly-saved data not being written back into the DE-logic
	- Fixed the Edit File form's numeric fields using the current culture's decimal separator instead of the invariant one.
	- Fixed the time-zone offset list in the Edit File form not being picked up properly.
	- RAW previews are now rotated correctly (the Orientation tag read from the RAW preview was wrong).
	- Fixed settings import leaving the settings database locked.

**Build 8661 [20230918]** 
- NEW & UPDATED:
	- App Version Bump: 1.13
	- `GPSDestinationLat/Long` ...
		- is now being displayed in certain cases (when there is a series of images subject to a set of conditions. See the readme on how this works.),
		- can be modified via a new button below the map,
	- has been added to the list/function of `remove all geodata`
	- Added a new tab for the Exif info - this lists the values as they are held by GTN internally.
	- Added 2 new buttons for filing feature requests and bugs (both require a GitHub acct.)
	- Added Dark Mode support. Refer to the readme but it's very ugly and there's little I can do about that as WinForms doesn't support the rich capabilities Windows 10/11 can offer for the time being.
	- Added various options for `Dark Mode Map`
	- Rearranged the area below the map in the `Map` tab, and split the `Application` settings tab in two as it had grown too big.
- BUGS & FIXES:
	- Fixed an error when data in MyComputer wasn't properly recorded and this caused a crash
	- Reverted a change introduced earlier re: webView2 initialisation after it randomly failed on one of my VMs

**Build 8646 [20230903]** 
- NEW & UPDATED:
	- App Version Bump: 1.10
	- Graduated the app to version 1 [technically 1.10 because it's been edging up on the minor versions ever since initial release] - yayy. It now has all the features I initially wanted.
		- Added some support for reading and displaying ImgDirection/Ref.
		- Added a TaskbarProgressBarState indicator
		- Update the update logic -> there's now a Setting that enables the user to update to pre-release [dev] releases or master-only. Master releases will no longer be marked as pre-release on github.
	- Bumped ExifTool to v12.65
	- The map position on selection now comes from the file's own data (including unsaved edits) rather than from the text in the list, so markers for files with unsaved edited coordinates reflect the edit.
	- Changed internal logic re: (not) defaulting values to strings in certain cases
- BUGS & FIXES:
	- Fixed a bug where in Finland (English) culture [possibly others too] the app would crash because decimals were being converted in the wrong way.
	- Fixed some logic relating to certain Composite Tags not being written properly
	- Then fixed an issue caused by this where XMP tags weren't written out to XMP files properly. 
	- Also fixed a duplication issue in the outgoing args file while at it
	- Fixed a bug where Paste would also attempt to affect folders
	- Fixed clicking a row in the list not showing its location on the map (off-by-one in the column lookup).

**Build 8610 [20230729]** [dev branch release]
- NEW & UPDATED:
	- Added an option to use Imperial instead of Metric. In practice this still saves data in Metric but shows as Imperial. #82
	- Bumped ExifTool to v12.64
- BUGS & FIXES:
	- Fixed a bug where the original file is set not to be overwritten but XMP is and ultimately the DE didn't get cleread properly, resulting in what appeared to be an unresponsive non-save.
	- Fixed a bug pasting string values across files causing a crash
	- Updated the Kyiv TZ name (from Europe/Kiev to Europe/Kyiv) - this appears to have caused some problems before
	- Fixed a bug where timezone was read incorrectly from the Edit Form
	- Fixed a bug where RAW and XMP files contradict each other for Lat/Long Ref values and the wrong one is taken
	- Fixed a bug where opening the Edit Form via the File menu would cause crash
	- Fixed a logical flaw where, after pressing OK in the Edit File Form the code would parse the whole folder again for any outstanding data
	- Amended DE Parse logic for (lack of) dates values - re #86

**Build 8556 [20230605]**
- NEW & UPDATED:
	- App Version Bump: 0.9 
	- Added a `Collections Mode`, in particular to work with Jeffrey Frield's LightRoom Classic Plugin `Run Any Command`. Details on how to use this are in the readme.
	- Rewrote the sorting logic to account for the data type of the column being sorted (i.e. date, number, text etc)
	- Added Country to Favourites
	- Bumped ExifTool to v12.62
- BUGS & FIXES:
	- Fixed a bug where the TZ dropdown in Import GPX could cause a crash if the user was in a TZ that wasn't on the dropdown.
	- The Paste dialog no longer opens with every field ticked; only the values that were copied or edited are pre-ticked (#77).
	- Changed the default of `write into image file` to off for RAW and TIFF files (other types are unchanged and existing installs keep their saved choice).
	- Rewrote the File Edit Form load process. The existing one took way too long because it parsed data for a number of Objects that were entirely irrelevant.
	- Rewrote the Track Import logic not to overflow when too many files were involved. (see ticket 78).
	- Added a warning when one XMP sidecar matches several image files, listing the files (#57).
	- Fixed `.xmp` sidecars not being added in `Collections Mode`.

**Build 8469 [20230310]**
- NEW & UPDATED:
	- App Version Bump: 0.8
	- Entirely rewrote the code to work off DirectoryElements rather than DataTables. This is techy so I won't get into it here, for anyone cares read the code or discussion #62
	- Added functionality to auto-navigate to a selected Favourite in the dropdown.
	- Added a `recall last Track Sync Shift` option.
	- Added logic for the pick-from-API-choices Form to accept doubleClick and (keyboard) Enter (key)
	- Added a button in the Paste Form for generic All/None
	- Added a button in the Paste Form for recalling the last Paste settings
	- Added an option to halt further API pulls if one failed
	- Changed certain numeric TextBoxes to NumericUpDowns.
	- Added logic to replace hard-coded City-definition logic with user choices.
	- Changed versioning logic. Will use simple build numbers from now on in the public facing element of the app. Windows & Visual Studio still require the ##.##.#### logic rather than just a build number but the About section won't show it..
	- Added a right-click `Open Coordinates in API` item that opens the GeoNames nearby-place lookup for the selected file in the browser.
	- When the API offers several results to pick from, the file is now selected and its preview shown behind the picker.
	- Added a `Settings` option to restrict GeoNames results to populated places only (`fcode=PPL`).
- BUGS & FIXES:
	- Fixed a bug where NumericUpDown changes didn't trigger setting fonts to Bold
	- Fixed the map zooming way too far out when negative lat/long values are present
	- Changed the pick-from-API-choices Form to be 1-based-index rather than 0-based
	- Fixed MessageBox captions always saying `Error` as output
	- Fixed a bug where one or two Settings were ignored on load
	- Fixed time-shift values not copy-pasting entirely correctly.
	- When the API returns no rows you are now asked whether to clear the existing country/city fields. Previously they were blanked silently.
	- A failed write no longer drops the file's pending edits from the write queue (#58).
	- Fixed the numeric up-downs not working in the Edit form in comma-decimal locales such as German (#66, #68).
	- Removed a redundant preview generation while loading a folder (#55).

**Build 8421 [20230121]**
- NEW & UPDATED:
	- Added a `Manage Favourites` element to the Settings area.
	- Added Custom Rules. This is experimental for now. Wiki [here](https://github.com/nemethviktor/GeoTagNinja/wiki/Settings-&-Custom-Rules).
	- Updated CountryCode ISO SQLite logic with CSV
	- Updated Altitude-pull (from Web) logic. At the same time removed the separate button(s) to do that as it's now part of the Toponomy pull.
	- Added an option for changing the API language. This won't affect countrynames though because they derive from the CountryCode so there might be little visibility of this change in practice.
	- Added an option for GPX import to ignore reverse geocoding.
	- Bumped ExifTool to v12.55
	- Made the installer look a tad prettier. (I know, right?!)
	- Rewrote parts of the Settings Form and the underlying logic.
	- ExifTool is now kept running (`stay_open`) for reading folder contents: started with the app, closed on exit (kudos to Urmel).
	- Preview images now respect the picture's EXIF orientation.
- BUGS & FIXES:
	- Fixed Paste not actually pasting Country
	- Fixed crash when API offline or Unauth'd
	- Fixed crash when User Folder not existing
	- Fixed a bug re: the API sending back invalid Altitude data. While I can't do much about that per se but now if there is existing data in the file then that will be retained rather than making it -32756m or some such.
	- Fixed a recursion bug while loading the Edit Form. Should run faster now.
	- Fixed dates and times not working in certain locales: parsing and formatting no longer depend on the UI culture's short/long formats (#51).
	- Fixed a bug re: Time-Shift values not being properly recalled if user didn't explicitly refresh folder.
	- Fixed a bug in Settings where subject to certain preceding actions the wrong checkbox value would be saved.
	- Fixed GPX Track Import not completing (#47): `Cancel` is disabled while it runs and ExifTool's output is now read properly.
	- Fixed the `Insert` buttons for Taken/Create date in the Edit form being enabled or disabled wrongly (#48).
	- Fixed IPTC Country, CountryCode and State not being deleted when blanked.
	- Fixed the ExifTool version check reporting a wrong or stale version, and failing in comma-decimal locales.
	- Fixed the preview not showing in the Edit form (#45).

**Build 8391 [20221222]**
- NEW & UPDATED:
	- App Version Bump: 0.7
	- Added Column Sort, and dragging columns to reorder them, with the order remembered (kudos to Urmel, thank you!)
	- Added Column Show/Hide (kudos to Urmel, thank you!)
	- Added a Setting to return X rows of data from the API within Y miles radius (I think it's miles anyway, maybe KM)
	- Added a Setting to optionally replace empty Toponomy values with whatever the user wants
	- Updated Time-Shift to work properly w/ Copy Paste. 
	- Updated Read-in logic to process the whole folder in one go. Should run _a lot_ faster now.
	- Updated the Paste logic (preselection based on what has changed in the source file.)
	- Updated GPX import to only apply to selected files, not the whole folder
	- Updated logic so that map refreshes without markers when there are no files with coordinates selected (rather than leave markers on, which can be misleading)
	- Updated Translations. (thanks pbranly)
	- Updated City/Sublocation logic (thanks Clariden)
	- Bumped ExifTool to v12.52
	- Added `Favourites`: save the current location (coordinates, altitude, city, state, sub-location, country) under a name and apply it to the selected files from the main window.
	- Added a `Settings` option controlling whether `Remove GeoData` also deletes `OffsetTime` (off by default).
	- Saving now clears and regenerates the IPTC digest, so other programs are not confused by out-of-sync IPTC data.
	- The empty preview pane now says "No image to show", column widths are remembered and the Show/Hide Columns dialog has a Select/Deselect All tick (kudos to Urmel).
	- Refreshing the file list no longer re-sorts it, the map is hidden while the window is being resized, and manual resizing was replaced with flow layouts and docking (kudos to Urmel).
	- Language files are now plain UTF-8 CSV files, which are easier to edit.
- BUGS & FIXES:
	- Eliminate MD5 checks. Basically the bloody thing takes longer than re-parsing the whole folder.
	- Removed the built-in webView2 installer because it was more of a pain in the backside than benefit. Updated the readme w/ instructions should this cause a problem.
	- Fixed logic to ensure if a value in the FrmEdit is replaced with a blank it actually does get queued up for writing.
	- Fixed the file-list columns being in an odd order on fresh installs (#32).
	- Fixed the file-list sort order: `..` first, then drives, folders and files, and descending sort no longer reverses the folders (#30).
	- Pulling toponomy for a file without coordinates is now handled instead of failing (#31).
	- Fixed `Remove GeoData` in the Edit form not queueing the blanked tags for writing.
	- Fixed the Settings form clipping larger checkboxes (#26).
	- Fixed values that look like numbers being misread from CSV in non-English locales (the CSV reader is now CsvHelper with the invariant culture instead of OLEDB).
	- Fixed the context menu and some Edit/Paste labels not being translatable.

**Build 8370 [20221201]**
- NEW & UPDATED:
	- Added Modify TakenDate & CreateDate (it's in the Edit File section - and no the time-shift cannot be copy-pasted yet -> shift works in terms of modifying the literal DateTime at the moment not as in a proper copyable `shift` value.)
	- Added a hold/blocker on entering a folder until the folder loads. This is annoying but is needed to prevent users from starting operations before the files are processed.
	- Added some logic to locally store (for the length of the session) each file's data. This is so that if the actual image/xmp files don't change then there's no need to re-parse everything _again_. It's slow and pointless.
	- Added functionality to `Get Data from Other File` in the Edit File section.
	- Changed logic around the addition of sidecar XMP files and (possibly) overwriting the source image file.
	- Added this changeLog.md file to the project outputs. I don't expect anyone to read it locally but at least now it's possible.
	- Bumped ExifTool to v12.51
	- Added some logic to the above to allow for `Original Files DateTime` to be reset to CreateDateTime by default for RAW images. (These can all be changed in Settings/File Specific)
	- Rewrote the Excel macro that deals with exporting languages. It can now also import. (less relevant for the users but makes my life easier.)
	- The `About` box now shows the build date and time.
	- The file list now scrolls automatically to the file being processed.
- BUGS & FIXES:
	- Fixed Copy-Paste properly. Users can now pick what to paste. It's faster too now.
	- Error msg/image name not showing properly when file gone missing
	- The previous version introduced an error in Non-English regions when the user clicked on the map. This has been fixed.
	- Rewrote logic re: UK Cities/Regions being mixed up. Now only applies to London.
	- Thoroughly renamed all my rather ambigous `filePath` variables in the code to specify `fileNameWithPath` and `fileNameWithoutPath`. This isn't a material change but it makes things a bit more readable.
	- Further French lang updates. Thanks to pbranly once again.

**Build 8358 [20221119]**
- NEW & UPDATED:
	- App Version Bump: 0.6
	- Finally managed to get hold of ReSharper so the code has been refactored in totality. Famous last words but it shouldn't affect usage.
	- Added a `..` to the main grid (listView) where applicable (parent folder).
	- Added the capability to navigate to the top of the folder structure. (e.g. MyComputer and then list the drives.)
- BUGS & FIXES:
	- Changed how the previews get created. This will hopefully result in faster preview-creation. The orientation-problem is still unsolved but it's likely to remain so for the time being.
	- If a user's "Pictures" (or any other "Special") folder had been moved and renamed the would break because Windows treats special folders in odd ways. (e.g. if the Pics folder is called "Pics" Windows would still show "Pictures", which doesn't per se exist.)
	- If the user had chosen `Delete All GPS Data` and subsequently added GPS data the addition would not have gone through upon save. This is now fixed.
	- Rewrote the logic of (re)creating sidecar XMP files as the original logic would pull data from the RAW file (only), possibly overwriting Adobe-specific stuff that had been stored in an already-existing XMP.
	- Clicking into the folder-name box now selects its whole text.

**Build 8350 [20221111]**
- NEW & UPDATED:
	- Added sync/import GPS Track Files.
	- Added the capability to resize the main elements. Their positions aren't saved for now.
	- Added a button to the ToolStrip to _get all from the web_ (toponomy & altitude for selected items)
	- Bumped ExifTool to v12.50
	- Updated the logic of language file creation
	- Code refactoring
	- Updates to nuGet packages
	- Special thanks to pbranly for very extensive testing.
- BUGS & FIXES:
	- Fixed the keyboard (arrow keys, `Ctrl`+`A`) not working properly on the main grid (listView).
	- ToolStripButtons' ToolTips now work as intended.
	- Removing data when sidecar XMPs are enabled now actually removes data from the sidecar XMPs
	- Code updates re how integers and decimals are handled in various culture settings. (tested on HU and FR)
	- Files with a pending `get from web` edit are now shown in red in the list (the Edit form's toponomy/altitude pull marks them too).
	- If you changed folder while ExifTool was still reading, the old results could be written into the new folder's rows when file names matched. They are now discarded.
	- Added a `File` > `Import GPX` menu entry, and the toolbar buttons got new icons.

**Build 8334 [20221026]**
- NEW & UPDATED:
	- Bumped ExifTool to v12.49
	- Added Multi-Select capability to the map. (i.e. multiple pins now show properly)
	- Partial French translations added in (thanks to pbranly)
	- Update checks will now only happen once a week. No need to spam the world with API requests.

**Build 8333 [20221025]**
- NEW & UPDATED:
	- Changed the logic relating to checking the newest version of ExifTool online. The original was querying an API that hadn't been updated for months.

**Build 8314 [20221006] + Build 8318 [20221010]**
- NEW & UPDATED:
	- Added a `Don't ask again` button for the `loc-to-file` dialogbox. This is session specific (if you close/restart the app, it will come back again). [Updated this logic in the Build 8318 release]
- BUGS & FIXES:
	- Closing the `loc-to-file` dialogbox with `Alt`+`F4` no longer breaks the flow. (Build 8318)
	- Minor code cleanup

**Build 8304 [20220926]**
- NEW & UPDATED:
	- Added a new setting to control whether to default to lat/long 0/0 on the map if there is no geodata in the file clicked.

**Build 8293 [20220915]**
- NEW & UPDATED:
	- Disabled the notification for "1 new file created" when saving RAW files that don't already have an XMP s/c file. This came up for each file separately and was a bit annoying.
	- Changed max zoom on map to more "zoomier" (from lvl 13 to 19). FWIW I think the new one is the "zoomiest" the system allows.
- BUGS & FIXES:
	- The ExifTool update prompt no longer fires when the stored ExifTool version is blank.

**Build 8270 [20220823]**
- NEW & UPDATED:
	- Added check for ExifTool version change tracking
	- Added check for GeoTagNinja version change tracking
	- Added (better) commentary to the code
	- Changed Settings/Edit Forms' behaviour not to block other windows.
	- Toponomy and altitude lookups now check a local SQLite cache before calling the web API.
- BUGS & FIXES:
	- Typing a value such as `50` in an Edit field no longer queues both `5` and `50` for the file; a newer edit now replaces the earlier pending one for that field.
	- Negative numbers are now accepted in the Edit form's type-in fields, and typed-in numbers are saved properly.
	- Leaving a lat/long field blank (`-`) in the Edit form no longer triggers the "must be numbers" warning or forces the field to 0.
	- Selecting only folders and pressing `Edit` no longer shows the "file disappeared" warning.
	- After `OK` in the Edit form the main window's map and preview now refresh for the selected file.

**Build 8251 [20220804]**
- NEW & UPDATED:
	- Added `Remove GeoData` to main form as well as Edit form
	- Added this changeLog.md file
	- Added a readme to the ExtraFiles folder
	- Added handling to MessageBox texts being read from SQLite
 
**Build 8248 [20220801]**
- NEW & UPDATED:
	- Initial release
	- App Version Bump: 0.5