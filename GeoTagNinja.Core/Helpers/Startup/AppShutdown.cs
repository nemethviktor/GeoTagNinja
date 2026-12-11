using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.FileSystem;
using NLog;
using System;
using System.IO;

namespace GeoTagNinja.Helpers.Startup;

/// <summary>
///     What the app does once it has decided to close (any edits are dealt with by then): tidy the settings database,
///     close the thumbnail cache, stop ExifTool, unpack an ExifTool the update check downloaded, and clean the user
///     folder. The shared counterpart of the end of the WinForms form's closing code.
/// </summary>
internal static class AppShutdown
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private static bool _done;

    /// <summary>Runs the clean-up once (a second call does nothing). Every step is guarded: closing must not fail.</summary>
    internal static void Run()
    {
        if (_done)
        {
            return;
        }

        _done = true;
        Step(name: "settings clean-up", action: () =>
        {
            ApplicationSettings.DataDeleteSQLiteSettingsCleanup();
            ApplicationSettings.DataVacuumDatabase();
        });
        Step(name: "thumbnail cache", action: ThumbnailStore.Shutdown);
        Step(name: "ExifTool", action: () => HelperVariables.DirectoryElements?.ExifTool?.Dispose());
        Step(name: "new ExifTool", action: () =>
        {
            // The zip is the one the weekly check downloaded (see APIVersionCheckers). Unpacking replaces the installed
            // ExifTool, which is why it is done now, with ExifTool stopped. A failed unpack leaves the zip for next time.
            if (File.Exists(path: HelperVariables.ExifToolExeZippedPathRoamingTemp) &&
                ExifToolInstaller.ExtractZip(zipPath: HelperVariables.ExifToolExeZippedPathRoamingTemp,
                    userDataFolder: HelperVariables.UserDataFolderPath,
                    installedExePath: HelperVariables.ExifToolExePathRoamingPerm))
            {
                File.Delete(path: HelperVariables.ExifToolExeZippedPathRoamingTemp);
            }
            else if (File.Exists(path: HelperVariables.ExifToolExeZippedPathRoamingTemp))
            {
                // a zip that will not unpack (cut short, say) would be armed and fail on every run: drop it, so the next
                // check downloads a fresh one
                File.Delete(path: HelperVariables.ExifToolExeZippedPathRoamingTemp);
            }
        });
        Step(name: "user folder clean-up", action: Operators.FsoCleanUpUserFolder);
    }

    private static void Step(string name,
                             Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Warn(message: $"Shutdown - {name} failed: {ex.Message}");
        }
    }
}
