# Drives a running GeoTagNinja (Avalonia) through Windows UI Automation. One command per invocation:
#   powershell -NoProfile -File driver.ps1 <command> [-Folder p] [-Name file] [-Field f] [-Value v] [-Out png]
# Commands: launch | rows | select | open-edit | set | get | ok | save-all | windows | dismiss | shot | quit
# State: the PID of the instance this driver started is kept in $env:TEMP\gtn-driver.pid (it only ever stops that one).
param(
    [Parameter(Mandatory, Position = 0)][ValidateSet('launch', 'rows', 'select', 'open-edit', 'set', 'get', 'ok', 'save-all', 'windows', 'dismiss', 'shot', 'quit')][string]$Command,
    [string]$Folder, [string]$Name, [string]$Field, [string]$Value, [string]$Out = "$env:TEMP\gtn-shot.png"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public class GtnWin {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(int f, int dx, int dy, int d, int e);
  public static void Click(int x, int y) { SetCursorPos(x, y); mouse_event(2, 0, 0, 0, 0); mouse_event(4, 0, 0, 0, 0); }
}
'@
[GtnWin]::SetProcessDPIAware() | Out-Null   # without this UIA rectangles and screenshots are scaled wrongly
$A = [System.Windows.Automation.AutomationElement]; $TS = [System.Windows.Automation.TreeScope]
$pidFile = Join-Path $env:TEMP 'gtn-driver.pid'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$exe = Join-Path $env:LOCALAPPDATA 'build\GeoTagNinja\GeoTagNinja\bin\Debug\net10.0-windows10.0.17763.0\win-x64\GeoTagNinja.exe'

function Prop($n, $v) { New-Object System.Windows.Automation.PropertyCondition($n, $v) }
function ById($root, $id) { $root.FindFirst($TS::Descendants, (Prop $A::AutomationIdProperty $id)) }
function MainWindow {
    $p = Get-Process -Id ([int](Get-Content $pidFile)) -ErrorAction Stop
    $A::FromHandle($p.MainWindowHandle)
}
function ChildWindows { # dialogs and message boxes are children of the main window in the UIA tree, not top-level windows
    (MainWindow).FindAll($TS::Children, (Prop $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Window)))
}
function Dialog { ChildWindows | Where-Object { $_.Current.Name -eq 'Edit Data' } | Select-Object -First 1 }
function AssertNoModal { # a message box (or the edit dialog) blocks the main window: say so instead of clicking into the void
    $w = ChildWindows | Where-Object { $_.Current.Name -ne 'Edit Data' } | Select-Object -First 1
    if ($w) { throw "A window is blocking the main window: '$($w.Current.Name)' - run 'windows' to read it, 'dismiss' to close it" }
}
function EnsureVisible($el) { # the window may be minimised, behind others, or half off-screen (moved by hand, or opened elsewhere): fix that before any click
    $h = [IntPtr]$el.Current.NativeWindowHandle
    if ([GtnWin]::IsIconic($h)) { [GtnWin]::ShowWindow($h, 9) | Out-Null }   # SW_RESTORE
    $r = $el.Current.BoundingRectangle; $s = [System.Windows.Forms.SystemInformation]::VirtualScreen
    if ($r.X -lt $s.Left -or $r.Y -lt $s.Top -or $r.X + 200 -gt $s.Right -or $r.Y + 100 -gt $s.Bottom) {
        [GtnWin]::SetWindowPos($h, [IntPtr]::Zero, $s.Left + 40, $s.Top + 40, 0, 0, 0x0005) | Out-Null   # SWP_NOSIZE | SWP_NOZORDER
    }
    [GtnWin]::SetForegroundWindow($h) | Out-Null; Start-Sleep -Milliseconds 500
}
function Cells($row) {
    $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker; $cells = @(); $c = $w.GetFirstChild($row)
    while ($c) {
        $t = $c.Current.Name
        if (-not $t) { $d = $c.FindFirst($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition); if ($d) { $t = $d.Current.Name } }
        $cells += $t; $c = $w.GetNextSibling($c)
    }
    $cells
}
function FileRow($main, $file) {
    $e = $main.FindFirst($TS::Descendants, (Prop $A::NameProperty $file))
    if (-not $e) { throw "No row named '$file'" }
    [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($e)
}
function MenuInvoke($main, $menuId, $itemId) { # Expand then Invoke. Invoke BLOCKS if the item opens a modal window: run it in a job.
    $m = ById $main $menuId; $m.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 700
    (ById $main $itemId).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
# The Location tab's text boxes in the dialog, top to bottom, in the one column that holds them (labels are not exposed).
$locationFields = 'state', 'city', 'sublocation', 'latitude', 'longitude', 'altitude', 'direction', 'destlatitude', 'destlongitude'
function LocationBox($dlg, $field) {
    $i = [array]::IndexOf($locationFields, $field.ToLower()); if ($i -lt 0) { throw "Field must be one of: $($locationFields -join ', ')" }
    $dr = $dlg.Current.BoundingRectangle
    $edits = $dlg.FindAll($TS::Descendants, (Prop $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Edit))) |
        Where-Object { $r = $_.Current.BoundingRectangle; $r.Width -gt 0 -and $r.Y -gt $dr.Y + 100 -and $r.Y -lt $dr.Y + 700 -and $r.X -gt $dr.X + 600 }
    $col = ($edits | Group-Object { [int]$_.Current.BoundingRectangle.X } | Sort-Object Count -Descending | Select-Object -First 1).Group |
        Sort-Object { $_.Current.BoundingRectangle.Y }
    $col[$i]
}

switch ($Command) {
    'launch' {
        if (-not $Folder) { throw '-Folder is required' }
        if (-not (Test-Path $exe)) { throw "Build first: powershell -File .vscode\msbuild.ps1 -Action Build  (expected $exe)" }
        $p = Start-Process -FilePath $exe -ArgumentList '-f', $Folder -WorkingDirectory (Split-Path $exe) -PassThru
        $p.Id | Set-Content $pidFile
        for ($i = 0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 500; $p.Refresh(); if ($p.MainWindowHandle -ne 0 -and (ById (MainWindow) 'FileGrid')) { break } }
        Start-Sleep -Seconds 2
        "started PID $($p.Id): $((ById (MainWindow) 'StatusBarText').Current.Name)"
    }
    'rows' { # name | coordinates | altitude | country | state | city | sublocation | ... (column order of the grid)
        $main = MainWindow
        foreach ($item in (ById $main 'FileGrid').FindAll($TS::Children, (Prop $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::DataItem)))) { (Cells $item) -join ' | ' }
    }
    'select' { # click the file-name cell (the row element spans the whole scrolled grid, so its centre may be under the map)
        AssertNoModal; EnsureVisible (MainWindow)
        $cell = (MainWindow).FindFirst($TS::Descendants, (Prop $A::NameProperty $Name))
        if (-not $cell) { throw "No row named '$Name'" }
        $r = $cell.Current.BoundingRectangle; [GtnWin]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 500; 'selected'
    }
    'open-edit' {
        # a modal window: the click is made by a separate hidden process (see invoke-menu.ps1) that outlives this one
        AssertNoModal; EnsureVisible (MainWindow)
        Start-Process powershell -WindowStyle Hidden -ArgumentList '-NoProfile', '-File', ('"' + (Join-Path $PSScriptRoot 'invoke-menu.ps1') + '"'),   # quoted: the repo path has a space
            '-ProcId', ([int](Get-Content $pidFile)), '-MenuId', 'FileMenu', '-ItemId', 'EditDataMenuItem' | Out-Null
        for ($i = 0; $i -lt 30 -and -not (Dialog); $i++) { Start-Sleep -Milliseconds 500 }
        if (-not (Dialog)) { throw 'Edit Data did not open' }; EnsureVisible (Dialog); 'edit dialog open'
    }
    'set' {
        EnsureVisible (Dialog)
        $box = LocationBox (Dialog) $Field
        $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
        $box.SetFocus(); Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait('{TAB}')   # commit (a number box only applies on focus loss)
        "$Field = $($box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)"
    }
    'get' { (LocationBox (Dialog) $Field).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
    'ok' { EnsureVisible (Dialog); (Dialog).FindFirst($TS::Descendants, (Prop $A::NameProperty 'OK')).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Seconds 2; 'dialog closed' }
    'save-all' { AssertNoModal; EnsureVisible (MainWindow); MenuInvoke (MainWindow) 'FileMenu' 'SaveAllMenuItem'; Start-Sleep -Seconds 8; (ById (MainWindow) 'StatusBarText').Current.Name }
    'windows' { # every window the app has open besides the main one, with its text
        foreach ($w in ChildWindows) {
            $texts = $w.FindAll($TS::Descendants, (Prop $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Text))) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }
            "$($w.Current.Name): $(($texts | Select-Object -First 3) -join ' / ')"
        }
    }
    'dismiss' { # presses the first button (Ok / OK / Close ...) of each message box; the edit dialog is closed with 'ok'
        foreach ($w in (ChildWindows | Where-Object { $_.Current.Name -ne 'Edit Data' })) {
            $b = $w.FindFirst($TS::Descendants, (Prop $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::Button)))
            if ($b) { $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); "closed '$($w.Current.Name)'" }
        }
    }
    'shot' { # the Edit Data dialog if it is open, else the main window
        $el = Dialog; if (-not $el) { $el = MainWindow }
        $r = $el.Current.BoundingRectangle
        $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
        [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size); $bmp.Save($Out); $Out
    }
    'quit' { Stop-Process -Id ([int](Get-Content $pidFile)) -ErrorAction SilentlyContinue; Remove-Item $pidFile -ErrorAction SilentlyContinue; 'stopped' }
}
