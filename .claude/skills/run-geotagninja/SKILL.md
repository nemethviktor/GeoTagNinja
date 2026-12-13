---
name: run-geotagninja
description: Build, run, launch, start, screenshot and drive the GeoTagNinja Avalonia app (avalonia-port branch) through Windows UI Automation. Use to select a photo, open Edit Data, set altitude/city/coordinates, save, and check the written EXIF/IPTC in the real app.
---

# Run GeoTagNinja (avalonia-port)

Paths are relative to the repo root. Windows only. This covers the Avalonia app on `avalonia-port`; `master` is WinForms and builds into `GeoTagNinja-master`.

The app is driven by `.claude/skills/run-geotagninja/driver.ps1` (UI Automation, one command per invocation). `invoke-menu.ps1` next to it is used by the driver; do not call it directly.

## Prerequisites
- .NET 10 SDK and Visual Studio MSBuild (found through `vswhere`).
- The bundled ExifTool, `Resources\exiftool.exe`, or a newer one, to make and check test photos.

## Build
```powershell
powershell -File .vscode\msbuild.ps1 -Action Build
```
Stop your own running instance first (`driver.ps1 quit`), or the build fails with `MSB3021`.

## Run (agent path)
```powershell
$d = '.claude\skills\run-geotagninja\driver.ps1'
powershell -NoProfile -File $d launch -Folder 'D:\temp\skillcheck'
powershell -NoProfile -File $d rows
powershell -NoProfile -File $d select -Name demo.jpg
powershell -NoProfile -File $d open-edit
powershell -NoProfile -File $d get -Field altitude
powershell -NoProfile -File $d set -Field altitude -Value -25
powershell -NoProfile -File $d set -Field city -Value Zürich
powershell -NoProfile -File $d shot -Out "$env:TEMP\gtn-dialog.png"
powershell -NoProfile -File $d ok
powershell -NoProfile -File $d save-all
powershell -NoProfile -File $d windows
powershell -NoProfile -File $d quit
```
- Fields for `set`/`get`: `state, city, sublocation, latitude, longitude, altitude, direction, destlatitude, destlongitude`.
- `windows` lists child windows (dialogs, message boxes); `dismiss` closes a stray one. Run `windows` if a command reports a modal.
- Make a test folder first: copy any JPG into `D:\temp\skillcheck` and give it GPS with ExifTool, e.g. `exiftool -GPSLatitude=47.5 -GPSLatitudeRef=N -GPSLongitude=19.0 -GPSLongitudeRef=E -GPSAltitude=430 -GPSAltitudeRef=1 demo.jpg`.
- Check the result with ExifTool: `exiftool -G1 -GPSAltitude -GPSAltitudeRef -IPTC:CodedCharacterSet -City demo.jpg` (altitude is stored unsigned, with Ref 1 for below sea level).

## Gotchas
- **Window position varies** (it may have been moved or be off-screen). Every command re-reads the window rectangle, restores it if minimised, moves it on-screen and brings it to the foreground. Do not cache coordinates.
- Dialogs and message boxes are **children of the main window** in the UIA tree, not top-level windows.
- `Invoke` on a menu item that opens a modal blocks its caller until the window closes. `open-edit` therefore runs `invoke-menu.ps1` in a detached hidden process and polls for the dialog.
- `AutomationElement.SetFocus` fails on the window root; the driver uses Win32 `SetForegroundWindow`/`SetWindowPos`. The PowerShell process must be DPI-aware (the driver calls `SetProcessDPIAware`).
- A grid row spans the whole scrolled width: `select` clicks the file-name cell, not the row centre (the centre lands under the map).
- Number boxes commit only on focus loss; `set` sends Tab.
- `save-all` with nothing staged opens a modal "nothing in your write-queue" warning that blocks every later command. Use `windows` and `dismiss`.
- Paths with spaces must be quoted inside `Start-Process -ArgumentList` (the driver does this).
- Save screenshots **outside** the watched folder, otherwise the PNG appears as a file in the grid. The default is `$env:TEMP\gtn-shot.png`.
- `quit` stops only the instance the driver started (PID in `$env:TEMP\gtn-driver.pid`), never other copies.

## Troubleshooting
- `Processing -File 'E:\Google' failed`: an unquoted path with spaces; use the driver, which quotes it.
- `Target element cannot receive focus`: `SetFocus` on the window; the driver avoids it.
- Commands hang or time out: a modal is open. `windows`, then `dismiss`.
- `MSB3021` when building: a GeoTagNinja instance is still running; `quit`.
