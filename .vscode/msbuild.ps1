# Helper for the VS Code tasks: locates Visual Studio's MSBuild and runs one action (the .sln builds with plain
# `dotnet build` too; MSBuild is what the installer build and these tasks use). Keep in step with the Build and test
# section of CLAUDE.md.
param(
    [Parameter(Mandatory)][ValidateSet('Restore', 'Build', 'Run', 'Test', 'Installer')][string]$Action
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)

# Output lives outside the repo (see Directory.Build.props). The app is the GeoTagNinja project (GeoTagNinja.exe);
# the win-x64 RuntimeIdentifier puts it one folder below the target framework.
$appBin = Join-Path $env:LOCALAPPDATA 'build\GeoTagNinja\GeoTagNinja\bin\Debug'

function Stop-StaleExifTool {
    # A leftover stay_open exiftool locks files in the build output.
    $stale = Get-Process -Name exiftool -ErrorAction SilentlyContinue
    if ($stale) {
        Write-Host 'Stopping stale exiftool processes...'
        $stale | Stop-Process -Force -ErrorAction SilentlyContinue
    }
}

function Get-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $found = $null
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -prerelease -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    }
    if (-not $found) {
        throw 'No Visual Studio MSBuild found. Install Visual Studio or Build Tools with the .NET desktop build tools workload.'
    }
    return $found
}

switch ($Action) {
    'Restore' {
        $msb = Get-MSBuild
        Write-Host "Using MSBuild: $msb"
        & $msb 'GeoTagNinja.sln' /t:Restore
        exit $LASTEXITCODE
    }
    'Build' {
        Stop-StaleExifTool
        $msb = Get-MSBuild
        Write-Host "Using MSBuild: $msb"
        & $msb 'GeoTagNinja.sln' /t:Build /p:Configuration=Debug /p:Platform=x64
        exit $LASTEXITCODE
    }
    'Run' {
        Stop-StaleExifTool
        $exe = Get-ChildItem -LiteralPath $appBin -Recurse -Filter 'GeoTagNinja.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $exe) { throw "Build output not found under $appBin. Run the build task first." }
        Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName
    }
    'Installer' {
        # Release solution build (app, then the tests: a failing test fails it), then the WiX installer. The installer is
        # deliberately not in the .sln: Visual Studio cannot open a .wixproj without the HeatWave extension, and this
        # keeps VS out of the picture. Restore is done here because the plain Restore action runs in Debug.
        Stop-StaleExifTool
        $msb = Get-MSBuild
        Write-Host "Using MSBuild: $msb"
        & $msb 'GeoTagNinja.sln' /t:Build /p:Configuration=Release /p:Platform=x64
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & $msb 'GeoTagNinja.Setup\GeoTagNinja.Setup.wixproj' -restore /t:Build /p:Configuration=Release
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

        # The "current" build number is the third part of the exe's version (2.0.<build>.x, it auto-increments), which is
        # also what the MSI is stamped with and what the release tag uses (b<build>). Cross-check it against the newest
        # changelog entry, then leave a copy of the MSI in a per-build folder (the file name must stay
        # GeoTagNinja_Setup.msi: the in-app updater downloads it by that name).
        $root = Join-Path $env:LOCALAPPDATA 'build\GeoTagNinja'
        $msi = Join-Path $root 'GeoTagNinja.Setup\bin\x64\Release\GeoTagNinja_Setup.msi'
        $releaseExe = Join-Path $root 'GeoTagNinja\bin\Release\net10.0-windows10.0.17763.0\win-x64\GeoTagNinja.exe'
        $build = (Get-Item $releaseExe).VersionInfo.FileBuildPart
        $top = Select-String -Path 'changelog.md' -Pattern '^\*\*Build (\d+)' | Select-Object -First 1
        if ($top -and [int]$top.Matches[0].Groups[1].Value -ne $build) {
            Write-Warning "The exe is build $build but the top changelog entry is build $($top.Matches[0].Groups[1].Value)."
        }
        # Every file in RequiredFiles.txt must be inside the MSI itself (File table), not merely in the output folder.
        $wi = New-Object -ComObject WindowsInstaller.Installer
        $db = $wi.OpenDatabase($msi, 0)
        $view = $db.OpenView('SELECT FileName FROM File')
        $view.Execute()
        $inMsi = @()
        while ($rec = $view.Fetch()) {
            $inMsi += ($rec.StringData(1) -split '\|')[-1]
        }
        $required = Get-Content 'GeoTagNinja.Setup\RequiredFiles.txt' | Where-Object { $_.Trim() -and -not $_.StartsWith('#') } | ForEach-Object { Split-Path -Leaf $_.Trim() }
        $missing = $required | Where-Object { $inMsi -notcontains $_ }
        if ($missing) { throw "The MSI is missing: $($missing -join ', ')" }
        Write-Host "MSI contains all $(@($required).Count) required files."
        $dest = Join-Path $root "release\b$build"
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        Copy-Item -LiteralPath $msi -Destination $dest -Force
        Write-Host "Build $build installer: $(Join-Path $dest 'GeoTagNinja_Setup.msi')"
        exit 0
    }
    'Test' {
        # Run against the Debug build the previous task made.
        & dotnet test 'GeoTagNinja.Tests\GeoTagNinja.Tests.csproj' --no-build --no-restore
        exit $LASTEXITCODE
    }
}
