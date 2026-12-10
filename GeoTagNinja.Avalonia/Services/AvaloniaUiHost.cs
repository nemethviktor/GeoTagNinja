using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Avalonia.Views;
using GeoTagNinja.Helpers.Update;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     What the shared Core code needs from "the UI" (<see cref="IUiHost" />), answered by the Avalonia app.
///     Registered once at start-up as <c>UiServices.Host</c>. Anything that has no Avalonia equivalent yet (taskbar
///     progress, the toponomy picker, the map) is logged and does nothing; each is filled in with its own phase.
/// </summary>
internal sealed class AvaloniaUiHost : IUiHost
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly MainViewModel _mainViewModel;

    /// <param name="mainViewModel">The main window's view model, which owns the status text and file-list state.</param>
    internal AvaloniaUiHost(MainViewModel mainViewModel)
    {
        _mainViewModel = mainViewModel;
    }

    /// <summary>The window message boxes are shown over, or null before the main window exists.</summary>
    // The window in front if there is one (a message from inside the Settings dialog must be shown over that dialog, not
    // over the main window it has disabled), otherwise the main window.
    private static Window OwnerWindow
    {
        get
        {
            IClassicDesktopStyleApplicationLifetime desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            return desktop?.Windows.FirstOrDefault(predicate: w => w.IsActive && w.IsVisible) ?? desktop?.MainWindow;
        }
    }

    public UiDialogResult ShowMessage(string message,
                                      string caption,
                                      UiMessageButtons buttons,
                                      UiMessageIcon icon)
    {
        Log.Info(message: $"Message box '{caption}': {message}");
        return UiThread.RunAndWait(action: () => MessageBoxWindow.ShowAsync(
            owner: OwnerWindow, message: message, caption: caption, buttons: buttons));
    }

    public UiDialogResult ShowChangelog(bool beforeUpdate,
                                        string intro,
                                        IReadOnlyList<ChangelogSection> sections,
                                        out bool doNotShowAgain)
    {
        // The changelog dialog (and the update flow it belongs to) comes with the dialogs phase.
        Log.Info(message: "Changelog dialog requested; not available in the Avalonia app yet.");
        doNotShowAgain = false;
        return UiDialogResult.OK;
    }

    public void SetWaitStage(UiWaitStage stage)
    {
        // The wait box words itself by the stage (it is shown while the view model is scanning).
        UiThread.Post(action: () => _mainViewModel.IsParsing = stage == UiWaitStage.Parsing);
    }

    public void SetTaskbarProgress(UiTaskbarProgress state)
    {
        TaskbarProgress.SetState(state: state);
    }

    public void ProcessUiEvents()
    {
        // Folder reading is asynchronous here, so nothing has to pump the UI by hand.
    }

    public void SetStatusText(string text)
    {
        UiThread.Post(action: () => _mainViewModel.StatusText = text);
    }

    public void ScrollFileListTo(string itemText)
    {
        UiThread.Post(action: () => _mainViewModel.RequestScrollTo(fileName: itemText));
    }

    public void MarkFileListItemClean(DirectoryElement directoryElement)
    {
        UiThread.Post(action: () => _mainViewModel.RefreshRow(directoryElement: directoryElement));
    }

    public void MarkFileListItemChanged(DirectoryElement directoryElement)
    {
        UiThread.Post(action: () => _mainViewModel.RefreshRow(directoryElement: directoryElement));
    }

    public Task RefreshFileListRowAsync(DirectoryElement directoryElement)
    {
        UiThread.Post(action: () => _mainViewModel.RefreshRow(directoryElement: directoryElement));
        return Task.CompletedTask;
    }

    public int PickToponomyRow(DataTable choices,
                               string fileNameWithoutPath)
    {
        // The picker dialog comes with the dialogs phase; the first row is the best match GeoNames returned.
        Log.Info(message: $"Toponomy picker requested for '{fileNameWithoutPath}'; using the first row.");
        return 0;
    }

    public IReadOnlyList<DirectoryElement> GetSelectedDirectoryElements()
    {
        return UiThread.RunAndWait(action: () => Task.FromResult(result: _mainViewModel.GetSelectedElements()));
    }

    public void RequestMapRefresh()
    {
        // The map arrives with its own phase.
    }

    public void ShowReport(string text)
    {
        _ = ShowMessage(message: text, caption: EditFieldViewModel.LocalisedOr(controlName: "Generic_Report", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic, fallback: "Report"), buttons: UiMessageButtons.OK, icon: UiMessageIcon.Information);
    }

    public bool ConfirmTrackImport(int positionCount,
                                   string reviewText)
    {
        return ShowMessage(
                   message: string.Format(format: EditFieldViewModel.LocalisedOr(controlName: "mbx_FrmImportExportGpx_QuestionApplyPositions", type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: "{0} positions were found. Apply them?"), arg0: positionCount),
                   caption: EditFieldViewModel.LocalisedOr(controlName: "Generic_ImportTrack", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic, fallback: "Import track"),
                   buttons: UiMessageButtons.OKCancel,
                   icon: UiMessageIcon.Question) == UiDialogResult.OK;
    }

    public void ExitApplication()
    {
        UiThread.Post(action: () =>
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(exitCode: 1));
    }

    public void ReloadFavouritesDropDown()
    {
        // Called from wherever the favourites changed (the dialog, an import, the start-up read), maybe off the UI thread.
        UiThread.Post(action: _mainViewModel.ReloadFavourites);
    }
}
