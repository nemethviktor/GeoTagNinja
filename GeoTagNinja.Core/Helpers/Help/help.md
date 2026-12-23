<!--
  The text of the in-app Help (F1). One "## Title {#id}" section per topic; the left-hand list shows the titles.
  Plain Markdown (no tables, no raw HTML). Keep it in step with the app: see "Keeping the Help current" in development-notes.md.
  Ids used by code (the callers of HelpLauncher.Show): getting-started, main-window, tagging, edit-files, favourites, gpx, batch-rename, shortcuts, settings, troubleshooting.
-->

## Getting started {#getting-started}

GeoTagNinja reads and writes photo metadata through [ExifTool](https://exiftool.org/). If ExifTool can read or write a file, GeoTagNinja can too.

1. Type or browse to a folder in the box at the top of the window (`Backspace` or the up-folder button goes up one).
2. Select one or more photos. The map shows where they are (if they have a location).
3. Give them a location: drag the map marker, long-press a point on the map, search for a place in the map's search box, or type the coordinates under the map.
4. Press `Get from Web` to fill in country, state, city and altitude from GeoNames.
5. Save with `Ctrl+S` (or from the `File` menu). **Nothing is written to your files until you save**; edits are shown in the list as pending.

Before place names and altitudes work, open `Settings` and enter your GeoNames user name. Register for free at geonames.org, then activate the free web service on your account's `Manage Account` page.

Make backups of photos you care about. The author accepts no liability for damage.

Press `F1` at any time to open this Help. In `Edit File(s)`, `Manage Favourites`, `Batch Rename`, `Import/Export GPX` and `Settings` it opens at the matching topic.

## The main window {#main-window}

- **Folder box and file list**: the current folder's files. `Enter` opens a folder, `Backspace` goes up one. Columns can be chosen from the list's right-click menu, which also filters them (see *The list's right-click menu*). Drag the divider between two column headings to resize a column, or double-click it to fit the column to its content.
- **Folder tree** (`View` > `Folder tree`, `Ctrl+B`, or the × on its header): drives and folders at the left; click one to go there. It follows the folder box. The star in its header opens your **favourite folders**: pick one to jump to it, or add or remove the current folder (right-clicking a folder does the same). Not to be confused with the favourite locations.
- **Details and Thumbnails** (`View` menu): switch at any time. Thumbnails can be resized with `Ctrl` + mouse wheel, `Ctrl` + `+` / `-`, the slider under the list, or `View` > `Thumbnail Size`. There are no column headers in the thumbnail view, so use `View` > `Sort By` there; filtering by column is for `Details` only. Drag a rectangle over empty space to select several pictures.
- **Preview and metadata panel**: the selected photo's preview (RAW, HEIC, AVIF, WebP, JPEG XL and Photoshop files included, with nothing extra to install) and its metadata.
- **Map**: shows the selected photos. Drag the marker, or long-press a point, to apply a location to the selected photos. The map's search box tries GeoNames, then Photon, then Nominatim (street addresses come from the last two; Nominatim only when you press `Enter`). If a photo has an image direction, a line shows it when exactly one such photo is selected.
- **Strip under the map**: the coordinates, what to do with them (`Show on Map`, `Save to File(s)`, `Save to Destination`) and `Favourites` (`Save Photo`, `Apply to Photos`, `Manage...`). The `Latitude` and `Longitude` boxes follow the map, the selected photo and a chosen favourite; type a position and press `Enter` (or `Show on Map`) to go there. Latitude is limited to -90..90; a longitude past the date line wraps round. `Save to File(s)` and `Save to Destination` need a selected photo; `Save to Destination` stages the position as where the subject was heading. If you drop the marker with photos selected you are asked whether to put it on them. The last position is remembered for the next start.
- **Exif tab** (next to `Map`): every tag of the selected photo with the value in the file and, beside it, the value waiting to be saved (red). It updates as you edit, save or discard. `Changed only` hides the rest; `Ctrl+C` copies the selected lines (or all of them) as tab-separated text. With several photos selected it shows the first.
- **Flat Mode** (`File` menu): loads every subfolder of the current folder at once; the name column then shows each file's path relative to the folder you opened (hover for the full path), and the Edit window lists full paths. While Flat Mode is on, going to another folder or refreshing first asks whether to turn it off (`Yes` turns it off, `No` stays flat). It is not remembered between runs.
- **Loading**: big folders load in the background, with progress on the status bar and the taskbar button. `Esc` cancels.
- The **theme** (Light, Dark and so on), the language and the map colour mode are in `Settings`.

## Tagging photos with a location {#tagging}

Everything here applies to all the photos you have selected.

- **From the map**: drag the marker, long-press a point, or use the search box.
- **From coordinates**: type them into `Latitude` / `Longitude` under the map, or paste a `lat, lon` pair.
- **From the web**: `Get from Web` fills in country, country code, state, city, sublocation and altitude from GeoNames. It always uses the coordinates the photo has in the main list, not what you have typed into an edit form but not yet applied. Existing country details are not changed unless you press `Get from Web`.
- **From a GPX or KML track**: see *Importing and exporting tracks*.
- **From a favourite**: see *Favourites*.
- **Copy and paste between photos**: `Ctrl+Shift+C` copies the selected photo's location data, `Ctrl+Shift+V` pastes it onto the selected photos (also in the `File` and right-click menus). Copy needs exactly one photo selected; what was copied stays available when you open another folder. Paste opens `Paste What`, where the values the copied photo had edited (and its position) are ticked; the photo you copied from is skipped.
- **Remove location data**: `Remove all location data` clears the location from the selected files. With the setting `Keep keywords in step with the location` on, the keywords for the old place are removed too.
- **Open the position elsewhere**: the right-click menu can open the coordinates in Google, Bing, OpenStreetMap and other maps (one photo selected; a photo with no position says so instead).

**The list's right-click menu**

Right-click a row (it is selected first if it was not) in the details list or the thumbnails:

- `Filter: <column>` (details list only): `Is Empty`, `Is Not Empty`, `Is` / `Is Not` the value of the cell you clicked, and `Is...`, `Is Not...`, `Contains...`, `Doesn't Contain...`, which ask for a text. The comparison ignores case and surrounding spaces; folders always stay. Filters on different columns work together (a new filter on a column replaces that column's old one); `Clear All` removes them all. The status line then reads `N of M files - filtered`. Opening another folder clears the filters, and filtering waits until the folder has been read.
- `Show or Hide Columns`.
- `Remove Cached Data`: forgets the place lookups and checksums remembered for the selected photos, and says whether anything was found.
- `Open Coordinates in API` / `in Browser/Maps`.
- `Copy All Geodata` / `Paste All Geodata...`.
- `Select All`, `Select None` (this also unselects folders) and `Invert Selection`.
- **Save**: `Ctrl+S`. Until then, edits are only staged.

Notes:

- Altitude values of `32K` or `-32K` from the web service are treated as "unknown" and blanked.
- RAW files: with `Process the original image` switched off for an extension, only the `.xmp` sidecar is written and the RAW file itself is left alone. Data in the XMP takes precedence over the RAW when they disagree. Some programs (Adobe Bridge) still read the RAW's coordinates; process the original in GeoTagNinja if that matters.
- If a file's data does not show, try moving it to a simple folder such as `C:\temp` with a plain file name. That is an ExifTool limitation.

## Edit File(s) {#edit-files}

Open it with the toolbar button, `File` > `Edit Files...` or `Ctrl+Enter`. It edits the selected photos.

- **Tabs**: `Location` (coordinates also as degrees-minutes-seconds, altitude, image direction with a compass drop-down, destination latitude and longitude, country, state, city, sublocation, time zone, `Get from Web`), the date tabs, `Categories/Keywords`, `Source/Description` and `Contact`.
- **Country and Country Code** are drop-downs of known entries; picking one fills in the other, and the blank entry clears both.
- **Enter** is OK, except in a number box, a date or time picker, an editable drop-down or a several-line text box, where it belongs to that box. In the file list, a file with edits that are not saved yet is shown in red.
- **The `...` buttons** beside the text fields offer `Insert from` and `Copy to` any other field, `Most Recently Used Items` (the last 20 values typed into that field) and `Forget a Remembered Item`.
- **Keywords** are a real list: each keyword is written as its own entry, to `IPTC:Keywords` and `XMP-dc:Subject` together. As you change location fields the old place names in the list are replaced by the new ones; you can still correct them before saving.
- **Templates**: `Load from Template...`, `Save as Template...` and `Load from Image...` move a chosen set of values between the photo, a saved template and another image. Dates and the time zone start unticked. Anything loaded is staged like a hand edit; you review and save as usual.
- **Pasting coordinates**: `Ctrl+V` in the form pastes a clipboard that holds only a coordinate pair such as `56.1234, 12.5678` (separated by a comma, or your Windows list separator).
- **Time shifts** are applied to each photo's own original date.
- **Time zone** starts blank: files hold an offset such as `+01:00`, not a zone, so GeoTagNinja cannot know which zone it was. Choose one yourself or use `Get from Web` (coordinates plus the date identify it).

## Favourites {#favourites}

Open `Manage Favourites` from `Settings` > `Favourites` or from the `Manage...` button under the map.

- The tree on the left groups favourites by country, state/province and city (`Group By` also offers country code, coordinates, or no grouping). The selected favourite's details are on the right.
- `Add from selected photo` makes a favourite from the photo selected in the main window. `Duplicate` and `Delete` act on the selected favourite.
- Edits are staged: `Accept` / `Discard` apply to the favourite you are on. Nothing is saved until `OK`; `Cancel` throws all changes away.
- **Radius, Auto Assign and Snap Images to Favourite Position**: when a photo that already has coordinates is read and lies inside the radius of an `Auto Assign` favourite (the nearest wins), that favourite's country, state, city and sublocation are staged on the photo, and with `Snap` its coordinates and altitude too. They are staged like any other edit, so you review and save as usual. Photos that already have pending edits are left alone.
- `Get from Web` fills country, state, city, sublocation and time zone from GeoNames for the favourite's position.
- **Under the map**: the favourites drop-down moves the map to a favourite. `Save` makes a favourite from the selected photo (an existing one with the same name, in any letter case, keeps its radius, keywords and other settings), `Load` puts the chosen favourite's position and place on the selected photos as pending edits, and `Manage...` opens the dialog. A folder, or a photo without a position, cannot be saved as a favourite.
- Favourites exported by GeoSetter can be imported from the `File` menu (`geosetter_settings.zip` or `favorites.xml`). Names are kept as written, entries without a name or a usable position are skipped and counted in the message, and keywords already on a favourite of the same name are kept.

## Importing and exporting tracks {#gpx}

Open `Import/Export GPX` from the `File` menu, or use the two toolbar buttons: `Import` opens the dialog on its `Import` tab, `Export` on its `Export` tab. Both need at least one file selected.

- **Import**: reads a GPX, KML or similar track file and matches your photos to it by time. The track can be overlaid on the map first, so you can decide whether it is the right one. Check the time zone and offset options: the camera's clock and the track's clock must agree. When the track has been matched, a box tells you how many positions were found: `Apply` tags the photos, `Review` first opens a table of what would change, one row per photo (where it is now and the position the track gives it, with the altitude; click a column heading to sort), plus a second table of ExifTool's messages (error, warning or information, which photo, what it says), and `Cancel` changes nothing.
- **Export**: writes the selected photos' positions to a `GPX` or `KML` track. The file extension you choose picks the format. Photos missing a coordinate or a timestamp (or an altitude, if `Include altitude` is ticked) are left out.

## Batch Rename {#batch-rename}

`File` > `Batch Rename...`, the file list's right-click menu or `Ctrl+Shift+R`. It renames, moves or copies many files at once.

- Build the new name from pieces (`Text`, `New Extension`, `Current Filename`, `Preserved Filename`, `Sequence Number`, `Sequence Letter`, `Date Time`, `Metadata`, `Folder Name`, `String Substitution`); `-` removes a piece and `+` adds one.
- Choose `Rename In Same Folder`, `Move to Other Folder` or `Copy to Other Folder`.
- The first file's new name is shown live; `Preview` lists every file. Files are numbered in the order they are listed.
- Save a setup as a preset.
- `Compatibility` always applies the Windows rules (illegal characters become `_`); `Mac` and `Unix` also drop a leading full stop.
- The batch cannot start while any file has a problem (a name already taken, two files getting the same name, a missing date, a path that is too long). On `Rename`, the disk is checked too (missing or locked files, no write access, not enough free space) before anything moves. If a move fails part-way, everything already done is put back and you are asked whether to carry on without that file or stop.
- XMP sidecars follow their photo.

## Keyboard shortcuts {#shortcuts}

**Anywhere**

- `F1`: this Help
- `Esc`: cancel the folder load or other running operation
- `Ctrl+B`: show or hide the folder tree

**File list and thumbnails**

- `Ctrl+A`: select all
- `Ctrl+S`: save all the files with pending edits; `Ctrl+Shift+S`: save only the selected files
- `Ctrl+Enter`: edit the selected files
- `Ctrl+Shift+C` / `Ctrl+Shift+V`: copy / paste location data
- `Ctrl+Shift+R`: Batch Rename
- `Enter`: open the selected folder
- `Backspace`: up one folder
- `F5`: refresh the folder
- `F2`: rename the selected file or folder (a file keeps its extension)
- `Delete`: send the selected files to the Recycle Bin after asking (`Shift+Delete` deletes them permanently, also after asking)
- `Shift+F10` or the menu key: right-click menu

**Thumbnails only**

- Arrow keys, `Home`, `End`, `Page Up`, `Page Down`: move; with `Shift` they extend the selection, with `Ctrl` they move without selecting
- `Ctrl+Space`: toggle the current picture's selection
- `Ctrl` + mouse wheel, or `Ctrl` + `+` / `-`: thumbnail size

**Edit File(s)**

- `Ctrl+V`: paste a coordinate pair into the latitude and longitude boxes

## Settings {#settings}

Open `Settings` > `Settings...`. Nothing changes until you click `OK`; `Cancel` (or closing the window) throws every edit away, and asks first if there is something to lose. This goes for the rules tabs too: edit the table freely, and `OK` applies it all at once.

**Application** is in groups:

- **Map**: `Always Re-centre map?`, `Retain map zoom level between clicks`, `Set Map to 0/0 if no GeoData`, and the map colour mode.
- **Reading and writing files**: whether `Remove Geodata` also removes the time zone offset; `Do Not Change File's Modified Date When Saving` (the file keeps its date); `Keep keywords in step with the location` (on by default, see *Tagging photos with a location*); `Do Not Download Altitude Values from API`.
- **Language, units and appearance**: the language, the **theme** (Light, Dark and so on), the **text size** (Small, Medium, Large or XL; it changes the text, headings and row heights together, on top of your Windows display scaling) and imperial or metric altitude. A new theme and a new language apply as soon as you click `OK`: the main window switches language at once and windows opened afterwards use it. Until you choose a language, GeoTagNinja uses your Windows display language if it has been translated well enough, otherwise English. The imperial/metric choice needs a restart.
- **Startup folder**: a folder you choose, or the one you used last.
- **Updates**: `Check for updates (once a week)` (on by default; off, GeoTagNinja never looks online for a newer version of itself or of ExifTool), pre-release updates, and `After an update, show what has changed`.
- **Video**: `Show video files (experimental)`: off by default. Switched on, MP4, MOV and similar clips are listed after you reopen the folder, with the location and date they carry (a phone clip's location, a GoPro's). A video's location can be saved (and removed), and so can its descriptive details (title, caption, keywords, place names, rating and so on, written as XMP, which not every player shows). Dates can't be saved to a video yet, so a date change is skipped on saving with a message, and the other files in the same save are written as usual. For a picture of each video in the thumbnail view and the preview pane, Windows' own thumbnail is used; to cover every codec (iPhone and many Android clips are HEVC) give **Path to ffmpeg** the location of ffmpeg (the file, or the folder holding it). The path is shown in red if nothing is there; if it is not a working ffmpeg, the Windows thumbnail is used instead, and a video with no picture at all shows a play symbol.

**GeoNames Settings** holds your GeoNames user name and password (needed for place names and altitude, and tried first by the map search; the sign-up steps are on the tab), each with a show/hide box, plus the search radius, how many places to offer, the language place names come back in, and what to do with blank place names.

**File Options** chooses, per file extension, whether to write into the file itself as well as an XMP sidecar (`Process the original image`), and the related per-extension options. Video extensions only appear while video files are switched on.

**Custom City Assignment Logic** says, per country, which GeoNames name becomes the city. **Custom Rules** are your own rules on top of that: *if* a GeoNames value of the place *is*, *contains*, *starts with* or *ends with* some text (case does not matter), *then* the state, city or sublocation *becomes* one of the GeoNames values, nothing, or a custom text. Rules run from top to bottom, so the last matching rule wins for each of state, city and sublocation (the first, if `Stop processing rules` is ticked); `Move up` and `Move down` reorder them. Countries whose city already comes from a fixed GeoNames level are left out unless `Include predetermined countries` is ticked. `OK` stays open and points at the row if a rule is incomplete. Both tabs apply only to places looked up afterwards: to redo files you have already looked up, right-click them and choose `Remove Cached Data`. `Reset to Defaults` restores the city assignment table (still only applied on `OK`).

`Import` / `Export` back up your settings, custom rules, favourites, `Edit Data` templates and field history, and Batch Rename presets; you choose which groups. Window layout is deliberately left out. After an import the app asks you to restart.

## Troubleshooting {#troubleshooting}

- **No place names or altitude**: check your GeoNames user name in `Settings` and that the free web service is activated on your GeoNames account.
- **The map is blank or the app complains about WebView2**: install the Microsoft Edge WebView2 runtime (needed mostly on Windows 7). Some antivirus programs that inspect embedded pages can crash the app on its first start; it should be fine afterwards.
- **A file's data does not show**: move it to a simple folder with a plain name (ExifTool limitation).
- **A file will not save**: another program may have it open. Close it and try again.
- **Long paths** (260+ characters) work where Windows allows them (`LongPathsEnabled`) and ExifTool 13 is installed; `Help` > `About` shows the ExifTool version in use.
- **Command line**: `GeoTagNinja.exe -f "C:\Pics"` starts in a folder; `--collection=<list.txt>` starts in Collection Mode (a text file with one file path per line, as used with Lightroom Classic's *Run Any Command* plug-in).
- **Still stuck?** `Help` > `Bug Report` and `Help` > `Feedback / Feature Request` open the GitHub issue forms. Please say which build and Windows version you have, what you did and what you expected.
