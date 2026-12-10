using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Avalonia.Views;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia;

/// <summary>
///     Batch Rename (Ctrl+Shift+R), F2 (rename the selected file or folder) and Delete / Shift+Delete (Recycle Bin /
///     for good) on the file list. The disk work and the rules are Core's (<see cref="BatchRenameExecutor" />,
///     <see cref="SingleRename" />, <see cref="FileDeletion" />); this asks the questions and tells the list afterwards.
/// </summary>
public partial class MainWindow
{
    private const HelperControlAndMessageBoxHandling.FakeControlTypes Generic = HelperControlAndMessageBoxHandling.FakeControlTypes.Generic;

    /// <summary>Adds the keys. Called once while the window is set up.</summary>
    private void WireFileOperationKeys()
    {
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+Shift+R"), Command = new RelayAction(action: () => _ = BatchRenameAsync()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "F2"), Command = new RelayAction(action: () => { if (FileListHasFocus()) { _ = RenameSelectedAsync(); } }) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Delete"), Command = new RelayAction(action: () => { if (FileListHasFocus()) { _ = DeleteSelectedAsync(permanently: false); } }) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Shift+Delete"), Command = new RelayAction(action: () => { if (FileListHasFocus()) { _ = DeleteSelectedAsync(permanently: true); } }) });

        // the tiles take the keyboard focus when clicked, so F2 and Delete know they are meant for the list
        TileScroller.Focusable = true;
        TileScroller.AddHandler(routedEvent: PointerPressedEvent, handler: (_,
                                                                            _) => TileScroller.Focus(), routes: RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>
    ///     Delete and F2 only mean files when the file list (grid or tiles) has the focus: in a text box, a drop-down or
    ///     the folder tree they belong to that control.
    /// </summary>
    private bool FileListHasFocus()
    {
        if (TopLevel.GetTopLevel(visual: this)?.FocusManager?.GetFocusedElement() is not Visual focused)
        {
            return false;
        }

        return ReferenceEquals(objA: focused, objB: FileGrid) ||
               FileGrid.IsVisualAncestorOf(focused) ||
               ReferenceEquals(objA: focused, objB: TileScroller) ||
               TileScroller.IsVisualAncestorOf(focused);
    }

    private static string GenericCaption(string key,
                                         string fallback)
    {
        return Caption(key: key, fallback: fallback, type: Generic);
    }

    // ---- Batch Rename ----------------------------------------------------------------------------------------------

    private void OnBatchRenameClick(object sender,
                                    RoutedEventArgs e)
    {
        _ = BatchRenameAsync();
    }

    /// <summary>
    ///     Opens Batch Rename for the selected files (in the order they are listed) and, if the user goes ahead, renames,
    ///     moves or copies them with their XMP sidecars and brings the list and the model up to date.
    /// </summary>
    private async Task BatchRenameAsync()
    {
        string caption = BatchRenameText.Get(key: "frm_BatchRename");
        if (HelperVariables.DirectoryElements.IsHydrating)
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_WarningDataParseStillInProgress", fallback: "The data is still being read. Please wait.", icon: UiMessageIcon.Warning);
            return;
        }

        List<DirectoryElement> files = _viewModel.SelectedFilesInListOrder();
        if (files.Count == 0)
        {
            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_SelectFiles"), caption: caption, icon: UiMessageIcon.Information);
            return;
        }

        List<BatchRenameSource> sources = files.Select(selector: BatchRenameSources.SourceOf).ToList();
        BatchRenameSources.MarkSharedSidecars(sources: sources);

        BatchRenameViewModel model = new(sources: sources, fields: BatchRenameSources.FieldCaptions());
        if (!await new BatchRenameWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            return;
        }

        // A step can still fail after the checks passed (a file gets locked a moment later). The executor puts back
        // whatever it had done; the user then chooses between stopping and going on without that file.
        BatchRenameResult result;
        List<BatchRenameEntry> skipped = [];
        while (true)
        {
            List<BatchRenameEntry> plan = model.ResultPlan;
            BatchRenameDestination destination = model.Result.Destination;
            result = await Task.Run(function: () => BatchRenameExecutor.Execute(entries: plan, destination: destination));
            if (result.Success)
            {
                break;
            }

            Log.Error(message: $"Batch rename failed: {result.Error}");
            if (result.FailedEntry == null)
            {
                UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_NothingRenamed", result.Error), caption: caption, icon: UiMessageIcon.Error);
                return;
            }

            string failedName = Path.GetFileName(path: result.FailedEntry.Source.FullPath);
            if (UiServices.ShowMessageBoxWithResult(message: BatchRenameText.Get(key: "mbx_BatchRename_StepFailed", result.Error, failedName), caption: caption,
                    buttons: UiMessageButtons.YesNo, icon: UiMessageIcon.Question) != UiDialogResult.Yes)
            {
                return;
            }

            skipped.AddRange(collection: BatchRenameExecutor.ExcludeWithDependents(entries: plan, failed: result.FailedEntry));
            if (plan.All(predicate: entry => entry.Unchanged))
            {
                UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_NothingLeft"), caption: caption, icon: UiMessageIcon.Information);
                return;
            }
        }

        _viewModel.ApplyBatchRename(applied: result.Applied, destination: model.Result.Destination);
        Log.Info(message: $"Batch rename done: {result.Applied.Count} file(s), {skipped.Count} left as they were");
        if (skipped.Count > 0)
        {
            string names = string.Join(separator: Environment.NewLine,
                values: skipped.Take(count: 10).Select(selector: entry => Path.GetFileName(path: entry.Source.FullPath)));
            if (skipped.Count > 10)
            {
                names += Environment.NewLine + BatchRenameText.Get(key: "mbx_BatchRename_AndMore", skipped.Count - 10);
            }

            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_DoneSkipped", result.Applied.Count, names), caption: caption,
                icon: UiMessageIcon.Information);
        }
    }

    // ---- F2: rename one -------------------------------------------------------------------------------------------

    /// <summary>
    ///     F2: asks for a new name for the one selected file or folder (a file keeps its extension) and renames it,
    ///     together with its XMP sidecar. Does nothing unless exactly one file or folder is selected.
    /// </summary>
    private async Task RenameSelectedAsync()
    {
        List<DirectoryElement> selected = _viewModel.SelectedDeletableInListOrder();
        if (selected.Count != 1)
        {
            return;
        }

        if (HelperVariables.DirectoryElements.IsHydrating)
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_WarningDataParseStillInProgress", fallback: "The data is still being read. Please wait.", icon: UiMessageIcon.Warning);
            return;
        }

        DirectoryElement element = selected[index: 0];
        bool isFile = element.Type == DirectoryElement.ElementType.File;
        string oldName = element.ItemNameWithoutPath;
        string caption = Mnemonics.Strip(caption: GenericCaption(key: "Generic_Rename", fallback: "Rename"));

        string typed = await PromptWindow.AskAsync(owner: this, title: caption,
            prompt: BatchRenameText.Get(key: "lbl_FrmMainApp_RenamePrompt"),
            ok: GenericCaption(key: "Generic_OK", fallback: "OK"), cancel: GenericCaption(key: "Generic_Cancel", fallback: "Cancel"),
            initialText: isFile
                ? Path.GetFileNameWithoutExtension(path: element.FileNameWithPath)
                : oldName);
        if (string.IsNullOrWhiteSpace(value: typed))
        {
            return;
        }

        string error = await Task.Run(function: () => isFile
            ? SingleRename.RenameFile(element: element, typedName: typed)
            : SingleRename.RenameFolder(element: element, typedName: typed));
        if (error != null)
        {
            Log.Error(message: $"Rename failed for {oldName}: {error}");
            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_FrmMainApp_RenameFailed", oldName, error), caption: caption, icon: UiMessageIcon.Error);
            return;
        }

        Log.Info(message: $"Renamed {oldName} to {element.ItemNameWithoutPath}");
        _viewModel.AfterRename(renamed: [element]);
        _viewModel.RequestScrollTo(fileName: element.ItemNameWithoutPath);
    }

    // ---- Delete ---------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Delete (Recycle Bin) or Shift+Delete (for good) on the selected files and folders, after asking. Their XMP
    ///     sidecars go with them. Only what was really deleted leaves the list.
    /// </summary>
    private async Task DeleteSelectedAsync(bool permanently)
    {
        List<DirectoryElement> items = _viewModel.SelectedDeletableInListOrder();
        if (items.Count == 0)
        {
            return;
        }

        if (UiServices.ShowMessageBoxWithResult(
                message: BatchRenameText.Get(key: permanently
                    ? "mbx_FrmMainApp_ConfirmDeletePermanently"
                    : "mbx_FrmMainApp_ConfirmRecycle", items.Count),
                caption: BatchRenameText.Get(key: "mbx_FrmMainApp_CaptionConfirmDeletion"), buttons: UiMessageButtons.YesNo,
                icon: permanently
                    ? UiMessageIcon.Warning
                    : UiMessageIcon.Question) != UiDialogResult.Yes)
        {
            return;
        }

        FileDeletionResult result = await Task.Run(function: () => FileDeletion.Delete(items: items, permanently: permanently));
        _viewModel.RemoveElements(gone: result.Deleted);
        Log.Info(message: $"Deleted {result.Deleted.Count} item(s) ({(permanently ? "permanently" : "to the Recycle Bin")}), {result.Busy.Count} busy, {result.Failed.Count} failed");

        string caption = BatchRenameText.Get(key: "mbx_FrmMainApp_CaptionConfirmDeletion");
        if (result.Busy.Count > 0)
        {
            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_FrmMainApp_DeleteBusy", NameList(names: result.Busy.Select(selector: e => e.ItemNameWithoutPath))),
                caption: caption, icon: UiMessageIcon.Warning);
        }

        if (result.Failed.Count > 0)
        {
            UiServices.ShowMessageBox(
                message: BatchRenameText.Get(key: "mbx_FrmMainApp_DeleteFailed", NameList(names: result.Failed.Select(selector: f => $"{f.element.ItemNameWithoutPath}: {f.error}"))),
                caption: caption, icon: UiMessageIcon.Error);
        }
    }

    /// <summary>Up to ten names, one per line (with a count of the rest).</summary>
    private static string NameList(IEnumerable<string> names)
    {
        List<string> all = names.ToList();
        string text = string.Join(separator: Environment.NewLine, values: all.Take(count: 10));
        return all.Count > 10
            ? text + Environment.NewLine + BatchRenameText.Get(key: "mbx_BatchRename_AndMore", all.Count - 10)
            : text;
    }
}
