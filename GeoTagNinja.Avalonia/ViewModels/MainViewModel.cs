using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     State and actions of the main window: which folder is open, its files (as <see cref="FileRowViewModel" />s), the
///     status text and the selection. It drives Core's <see cref="DirectoryElementCollection" /> (scan, then the
///     background ExifTool read) and keeps no UI types, so it can be tested without a window.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>Cancels the scan and metadata read of the folder being left when another one is opened.</summary>
    private CancellationTokenSource _loadCts;

    /// <summary>Row lookup by model element, so a metadata update finds its row without scanning the list.</summary>
    private readonly Dictionary<DirectoryElement, FileRowViewModel> _rowsByElement = [];

    /// <summary>The folder shown in the address bar (always with a trailing backslash once a folder is open).</summary>
    [ObservableProperty]
    private string _folderPath = string.Empty;

    /// <summary>Text for the status bar: scan progress, then "N files" counts.</summary>
    [ObservableProperty]
    private string _statusText = "Starting ...";

    /// <summary>True while a folder is being scanned or its metadata is being read.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>The rows of the open folder, in the order the scan found them (the grid sorts them for display).</summary>
    public ObservableCollection<FileRowViewModel> Rows { get; } = [];

    /// <summary>The rows currently selected in the grid. The view keeps this up to date.</summary>
    public IList<FileRowViewModel> SelectedRows { get; set; } = [];

    /// <summary>Raised when something asks the list to scroll a file into view (the view does the scrolling).</summary>
    public event Action<string> ScrollToRequested;

    /// <summary>
    ///     Opens a folder: cancels whatever is still loading, empties the list, shows the files as the scan finds them
    ///     and then lets ExifTool fill in the metadata columns in the background.
    /// </summary>
    /// <param name="folder">The folder to open. A path that doesn't exist is ignored with a status message.</param>
    public async Task OpenFolderAsync(string folder)
    {
        if (string.IsNullOrWhiteSpace(value: folder))
        {
            return;
        }

        if (!System.IO.Directory.Exists(path: folder))
        {
            StatusText = $"Folder not found: {folder}";
            return;
        }

        // Leaving the previous folder: stop its work so it can't add rows to this one.
        _loadCts?.Cancel();
        CancellationTokenSource cts = new();
        _loadCts = cts;

        FolderPath = folder.EndsWith(value: "\\") ? folder : $"{folder}\\";
        Rows.Clear();
        _rowsByElement.Clear();
        IsBusy = true;

        try
        {
            // 1. Scan: rows appear as the files are found. Core calls back on the thread that awaits, i.e. this one.
            await HelperVariables.DirectoryElements.ParseFolderOrFileListToDEsAsync(
                folderOrCollectionFileName: FolderPath,
                updateProgressHandler: text => UiThread.Post(action: () => StatusText = text),
                collectionModeEnabled: false,
                processSubFolders: false,
                cts: cts,
                onElementFound: element => UiThread.Post(action: () => AddRow(element: element)));

            if (cts.IsCancellationRequested)
            {
                return;
            }

            StatusText = $"{CountFiles()} files - reading metadata ...";

            // 2. ExifTool read, one file at a time off the UI thread; each finished file refreshes its row.
            await HelperVariables.DirectoryElements.StartBackgroundMetadataRead(
                onUpdated: element => UiThread.Post(action: () => RefreshRow(directoryElement: element)),
                ct: cts.Token);

            if (!cts.IsCancellationRequested)
            {
                StatusText = $"{CountFiles()} files";
            }
        }
        catch (OperationCanceledException)
        {
            // A newer folder was opened: nothing to report.
        }
        catch (Exception ex)
        {
            Log.Error(exception: ex, message: $"Could not open '{folder}'");
            StatusText = $"Could not open the folder: {ex.Message}";
        }
        finally
        {
            if (_loadCts == cts)
            {
                IsBusy = false;
            }
        }
    }

    /// <summary>Re-reads the open folder (also drops edits that were never written, as in WinForms).</summary>
    public Task RefreshAsync()
    {
        return OpenFolderAsync(folder: FolderPath);
    }

    /// <summary>The parent of the open folder, or null at a drive root.</summary>
    public string GetParentFolder()
    {
        string trimmed = FolderPath.TrimEnd('\\');
        return string.IsNullOrEmpty(value: trimmed) ? null : System.IO.Path.GetDirectoryName(path: trimmed);
    }

    /// <summary>
    ///     What a double-click on a row does: folders (and "..") open; files will open the editor once that exists.
    /// </summary>
    public Task OpenRowAsync(FileRowViewModel row)
    {
        if (row == null || !row.IsFolder)
        {
            return Task.CompletedTask;
        }

        string target = row.Element.Type == DirectoryElement.ElementType.ParentDirectory
            ? GetParentFolder()
            : row.Element.FileNameWithPath;
        return OpenFolderAsync(folder: target);
    }

    /// <summary>Redraws the row of an element after its values changed. UI thread only.</summary>
    internal void RefreshRow(DirectoryElement directoryElement)
    {
        if (_rowsByElement.TryGetValue(key: directoryElement, value: out FileRowViewModel row))
        {
            row.Refresh();
        }
    }

    /// <summary>Asks the view to scroll the named entry into view (Core wants this after a rename or import).</summary>
    internal void RequestScrollTo(string fileName)
    {
        ScrollToRequested?.Invoke(obj: fileName);
    }

    /// <summary>The model elements of the selected rows (what Core's batch operations work on).</summary>
    internal IReadOnlyList<DirectoryElement> GetSelectedElements()
    {
        return SelectedRows.Select(selector: row => row.Element).ToList();
    }

    /// <summary>Adds the row for a newly found element and remembers it for later updates. UI thread only.</summary>
    private void AddRow(DirectoryElement element)
    {
        FileRowViewModel row = new(element: element);
        _rowsByElement[element] = row;
        Rows.Add(item: row);
    }

    /// <summary>How many real files (not folders) are listed.</summary>
    private int CountFiles()
    {
        return Rows.Count(predicate: row => !row.IsFolder);
    }
}
