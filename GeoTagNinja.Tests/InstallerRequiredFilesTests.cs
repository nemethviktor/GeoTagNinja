using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace GeoTagNinja.Tests;

/// <summary>
///     Guards against the installer (or the build output it packages) silently lacking a file the app cannot run
///     without, which has happened more than once (issue 239: SQLite's native DLL). The list lives in
///     <c>GeoTagNinja.Setup/RequiredFiles.txt</c>, which the main csproj, the wixproj and <c>.vscode/msbuild.ps1</c>
///     also enforce. Reads source files and the build output on disk (like <see cref="InstallerLanguageCoverageTests" />).
/// </summary>
[TestFixture]
public class InstallerRequiredFilesTests
{
    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        return Path.GetFullPath(path: Path.Combine(path1: Path.GetDirectoryName(path: thisFile)!, path2: ".."));
    }

    private static string[] RequiredFiles()
    {
        return File.ReadAllLines(path: Path.Combine(path1: RepoRoot(), path2: "GeoTagNinja.Setup", path3: "RequiredFiles.txt"))
            .Select(selector: l => l.Trim())
            .Where(predicate: l => l.Length > 0 && !l.StartsWith(value: "#", comparisonType: StringComparison.Ordinal))
            .ToArray();
    }

    [Test]
    public void RequiredFilesList_NamesSqliteNativeDlls()
    {
        string[] required = RequiredFiles();
        Assert.That(actual: required, expression: Does.Contain(expected: "e_sqlite3.dll"));
        Assert.That(actual: required, expression: Does.Contain(expected: "System.Data.SQLite.dll"));
        Assert.That(actual: required, expression: Does.Contain(expected: "GeoTagNinja.runtimeconfig.json"),
            message: ".NET cannot start the exe without its runtimeconfig.json");
    }

    [Test]
    public void Installer_PicksUpEveryRootDll_ByWildcard()
    {
        string files = File.ReadAllText(path: Path.Combine(path1: RepoRoot(), path2: "GeoTagNinja.Setup", path3: "Files.wxs"));
        Assert.That(actual: files, expression: Does.Contain(expected: @"Include=""$(AppBinDir)*.dll"""),
            message: "Files.wxs no longer ships $(AppBinDir)*.dll, so managed and native DLLs (SQLite's included) would be left out.");
    }

    [Test]
    public void Installer_ShipsContentFolders_ForRequiredSubfolderFiles()
    {
        string files = File.ReadAllText(path: Path.Combine(path1: RepoRoot(), path2: "GeoTagNinja.Setup", path3: "Files.wxs"));
        foreach (string folder in RequiredFiles().Where(predicate: f => f.Contains(value: Path.DirectorySeparatorChar)).Select(selector: f => f.Split(Path.DirectorySeparatorChar)[0]).Distinct())
        {
            Assert.That(actual: files, expression: Does.Contain(expected: $@"$(AppBinDir){folder}\**"),
                message: $@"Files.wxs does not ship the '{folder}' folder, but RequiredFiles.txt needs a file in it.");
        }
    }

    [Test]
    public void BuildOutput_ContainsEveryRequiredFile()
    {
        // The test assembly sits in %LOCALAPPDATA%\build\GeoTagNinja\GeoTagNinja.Tests\bin\<config>\<tfm>\ (see
        // Directory.Build.props); the app's output is the Avalonia project's folder for the same configuration.
        DirectoryInfo tfm = new(path: AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string config = tfm.Parent?.Name ?? "";
        string appBin = Path.GetFullPath(path: Path.Combine(paths: new[] { tfm.FullName, "..", "..", "..", "..", "GeoTagNinja", "bin", config, tfm.Name, "win-x64" }));
        if (!File.Exists(path: Path.Combine(path1: appBin, path2: "GeoTagNinja.exe")))
        {
            Assert.Ignore(message: $"The main app has not been built into {appBin}.");
        }

        string[] missing = RequiredFiles().Where(predicate: f => !File.Exists(path: Path.Combine(path1: appBin, path2: f))).ToArray();
        Assert.That(actual: missing, expression: Is.Empty,
            message: $"Missing from {appBin}: {string.Join(separator: ", ", value: missing)}");
    }
}
