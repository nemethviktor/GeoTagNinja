using Avalonia.Controls;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Avalonia.Views;
using GeoTagNinja.Helpers.API;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Helpers.Update;
using NLog;
using System;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     The update check at start-up and what follows from it: the online check (which also reads the local ExifTool
///     version for the About box), the question to the user with the release notes, the download and the installer.
/// </summary>
internal static class UpdateService
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>
    ///     Runs the checks and, if a newer GeoTagNinja is known, offers it. Never throws: an update is a courtesy.
    /// </summary>
    /// <param name="window">The main window; it is closed to let the installer replace the app.</param>
    internal static async Task CheckAsync(Window window)
    {
        try
        {
            await APIVersionCheckers.CheckForNewVersions();

            if (!UpdateCheckPolicy.IsEnabled)
            {
                return;
            }

            UpdateOffer offer = AppUpdater.ReadPendingOffer();
            if (offer == null)
            {
                return;
            }

            Version installed = AppUpdater.InstalledVersion;
            Log.Info(message: $"Update offered: {offer.Version} (running {installed}).");

            // the notes come from the web (a few seconds at most), so ask off the UI thread
            UiDialogResult answer = await Task.Run(function: () =>
                                        ChangelogNotes.AskToUpdate(installedBuild: installed.Build, newBuild: offer.Version.Build) ??
                                        UiServices.ShowMessageBoxWithResult(
                                            message: MainViewModel.Status(key: "mbx_Update_NewVersionAvailable", fallback: "There is a new version ({0}) available. You are using version {1}.\r\nDo you want to update the application now?", arg0: offer.Version, arg1: installed),
                                            icon: UiMessageIcon.Question, buttons: UiMessageButtons.YesNo));
            if (answer != UiDialogResult.Yes && answer != UiDialogResult.OK)
            {
                return;
            }

            string msi = await UpdateDownloadWindow.RunAsync(owner: window, offer: offer);
            if (msi == null)
            {
                return;
            }

            // The installer starts once the window has really closed (closing asks about unsaved edits first, and can be
            // cancelled; then nothing starts). It cannot replace the files while the app is still running.
            window.Closed += (_,
                              _) => AppUpdater.StartInstaller(msiPath: msi);
            window.Close();
        }
        catch (Exception ex)
        {
            Log.Warn(message: $"The update check failed: {ex.Message}");
        }
    }
}
