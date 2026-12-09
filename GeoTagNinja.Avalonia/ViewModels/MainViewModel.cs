using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using NLog;
using static GeoTagNinja.Model.SourcesAndAttributes;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     State and actions of the main window: which folder is open, its files (as <see cref="FileRowViewModel" />s), the
///     view mode (details grid or thumbnail tiles), the selection, the preview of the selected file and the status
///     text. It drives Core's <see cref="DirectoryElementCollection" /> (scan, then the background ExifTool read) and
///     Core's thumbnail and preview loaders, and keeps no controls, so it can be tested without a window.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>How long the selection must rest before the preview loads, so arrowing through files stays smooth.</summary>
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(value: 120);

    /// <summary>Cancels the scan and metadata read of the folder being left when another one is opened.</summary>
    private CancellationTokenSource _loadCts;

    /// <summary>Cancels the preview request that a newer selection supersedes.</summary>
    private CancellationTokenSource _previewCts;

    /// <summary>Row lookup by model element, so a metadata or thumbnail update finds its row without scanning the list.</summary>
    private readonly Dictionary<DirectoryElement, FileRowViewModel> _rowsByElement = [];

    private readonly ThumbnailService _thumbnails = new();

    /// <summary>The folder shown in the address bar (always with a trailing backslash once a folder is open).</summary>
    [ObservableProperty]
    private string _folderPath = string.Empty;

    /// <summary>Text for the status bar: scan progress, then "N files" counts.</summary>
    [ObservableProperty]
    private string _statusText = "Starting ...";

    /// <summary>True while a folder is being scanned or its metadata is being read.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>True to show the thumbnail tiles instead of the details grid.</summary>
    [ObservableProperty]
    private bool _thumbnailsVisible;

    /// <summary>The preview of the single selected file, or null (nothing selected, still loading, or no preview).</summary>
    [ObservableProperty]
    private Bitmap _previewImage;

    /// <summary>Why there is no preview picture ("No preview available"), or empty.</summary>
    [ObservableProperty]
    private string _previewMessage = string.Empty;

    /// <summary>The map pane (shows the selected files' positions).</summary>
    public MapViewModel Map { get; } = new();

    /// <summary>The folder tree at the left (drives, folders, favourites).</summary>
    public FolderTreeViewModel FolderTree { get; } = new();

    /// <summary>
    ///     Tooltips of the icon strip above the folder path (the WinForms "tsr_MainAppToolStrip"). Filled by
    ///     <see cref="LoadToolbarCaptions" /> once the language strings are loaded.
    /// </summary>
    [ObservableProperty]
    private ToolbarCaptions _toolbar = new();

    /// <summary>Reads the toolbar tooltips from the same keys WinForms uses.</summary>
    public void LoadToolbarCaptions()
    {
        static string Tip(string key) => HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: key,
            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);

        Toolbar = new ToolbarCaptions
        {
            Save = Tip(key: "tsb_SaveFiles"),
            Refresh = Tip(key: "tsb_Refresh_lvwFileList"),
            Edit = Tip(key: "tsb_EditFile"),
            GetAllFromWeb = Tip(key: "tsb_GetAllFromWeb"),
            RemoveGeoData = Tip(key: "tsb_RemoveGeoData"),
            Feedback = Tip(key: "tsb_FeedbackFeatureRequest"),
            Bug = Tip(key: "tsb_BugReport"),
            Donate = Tip(key: "tsb_Donate")
        };
    }

    public MainViewModel()
    {
        // A folder picked in the tree or the favourites menu opens like a typed path.
        FolderTree.FolderChosen += path => _ = OpenFolderIfDifferentAsync(folder: path);
    }

    /// <summary>
    ///     Opens a folder chosen in the tree, unless the list is already showing it (a refresh is what F5 is for). A folder
    ///     that has disappeared since the tree was drawn makes the tree re-read its drives.
    /// </summary>
    private async Task OpenFolderIfDifferentAsync(string folder)
    {
        if (!System.IO.Directory.Exists(path: folder))
        {
            await FolderTree.ReloadRootsAsync();
            await FolderTree.SelectFolderAsync(path: FolderPath);
            return;
        }

        if (!string.Equals(a: FolderBookmarks.Normalise(path: folder), b: FolderBookmarks.Normalise(path: FolderPath),
                comparisonType: StringComparison.OrdinalIgnoreCase))
        {
            await OpenFolderAsync(folder: folder);
        }
    }

    /// <summary>The rows of the open folder, in the order the scan found them (the grid sorts them for display).</summary>
    public BulkObservableCollection<FileRowViewModel> Rows { get; } = [];

    /// <summary>The rows currently selected, whichever view the user selected them in.</summary>
    public IReadOnlyList<FileRowViewModel> SelectedRows { get; private set; } = [];

    /// <summary>The picture size of a thumbnail tile on screen (the cache stores 128 or 256 px).</summary>
    public int ThumbnailDisplaySize { get; } = 128;

    /// <summary>The cache size the tiles read from; the view passes it to <see cref="FileRowViewModel.LoadThumbnail" />.</summary>
    public int ThumbnailBucket => _thumbnails.Bucket;

    /// <summary>Raised when something asks the list to scroll a file into view (the view does the scrolling).</summary>
    public event Action<string> ScrollToRequested;

    /// <summary>Raised after <see cref="SelectedRows" /> was changed from code (the view mirrors it into its controls).</summary>
    public event Action SelectionChangedFromCode;

    /// <summary>
    ///     Opens a folder: cancels whatever is still loading, empties the list, shows the files as the scan finds them
    ///     and then lets ExifTool fill in the metadata columns in the background. While the thumbnail view is showing,
    ///     thumbnails are made alongside.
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

        // Edits that were never written: ask first (save, discard or stay), as the WinForms app does.
        if (!await CanLeaveFolderAsync(appClosing: false))
        {
            return;
        }

        // Leaving the previous folder: stop its work so it can't add rows to this one.
        _loadCts?.Cancel();
        CancellationTokenSource cts = new();
        _loadCts = cts;

        FolderPath = folder.EndsWith(value: "\\") ? folder : $"{folder}\\";
        _ = FolderTree.SelectFolderAsync(path: FolderPath); // keep the tree on the folder the list shows
        foreach (FileRowViewModel row in Rows)
        {
            row.ReleaseThumbnail();
        }

        Rows.Clear();
        _rowsByElement.Clear();
        lock (_batchLock)
        {
            _newElements = []; // batches of the previous folder must not land in this one
            _refreshElements = [];
        }

        SetSelection(rows: []);
        RestartThumbnailsIfVisible();
        IsBusy = true;

        try
        {
            // 1. Scan: rows appear as the files are found (the wait box shows meanwhile, with Cancel).
            CancelRequested = false;
            IsParsing = false;
            IsScanning = true;
            // The scan has its own token (linked to this load's), so Cancel on the wait box stops only the scan: the
            // files found so far are still read, as in WinForms. Opening another folder cancels both.
            using CancellationTokenSource scanCts = CancellationTokenSource.CreateLinkedTokenSource(token: cts.Token);
            _scanCts = scanCts;
            try
            {
                await HelperVariables.DirectoryElements.ParseFolderOrFileListToDEsAsync(
                    folderOrCollectionFileName: FolderPath,
                    updateProgressHandler: text => UiThread.Post(action: () => StatusText = text),
                    collectionModeEnabled: false,
                    processSubFolders: false,
                    cts: scanCts,
                    onElementFound: element =>
                    {
                        if (!cts.IsCancellationRequested)
                        {
                            QueueNewRow(element: element);
                        }
                    });
            }
            finally
            {
                IsScanning = false;
                _scanCts = null;
            }

            if (cts.IsCancellationRequested)
            {
                return;
            }

            FlushNewRows();
            await UiThread.FlushAsync();
            FlushNewRows();
            SortRows();
            StatusText = $"{CountFiles()} files - reading metadata ...";

            // 2. ExifTool read, one file at a time off the UI thread; each finished file refreshes its row.
            await HelperVariables.DirectoryElements.StartBackgroundMetadataRead(
                onUpdated: element =>
                {
                    if (!cts.IsCancellationRequested)
                    {
                        QueueRefresh(element: element);
                    }
                },
                ct: cts.Token);

            if (!cts.IsCancellationRequested)
            {
                // Values arrived after the rows were first ordered: order them again by what is known now (like
                // WinForms' ResortAfterHydration), unless the list is by name, which metadata can't change.
                await UiThread.FlushAsync();
                FlushRefreshes();
                if (SortKey != NameSortKey)
                {
                    SortRows();
                }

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

    /// <summary>True while the folder is being scanned (the "please wait" box shows for this).</summary>
    [ObservableProperty]
    private bool _isScanning;

    /// <summary>The scan's own cancellation (see <see cref="CancelLoad" />); null when no scan is running.</summary>
    private CancellationTokenSource _scanCts;

    /// <summary>True once Core reports the parsing stage (after scanning); the wait box words itself by it.</summary>
    [ObservableProperty]
    private bool _isParsing;

    /// <summary>True once the user pressed Cancel on the wait box for the folder being loaded.</summary>
    [ObservableProperty]
    private bool _cancelRequested;

    /// <summary>Stops the folder scan (what Cancel on the wait box does); files found so far are still read.</summary>
    public void CancelLoad()
    {
        CancelRequested = true;
        _scanCts?.Cancel();
    }

    /// <summary>
    ///     Asks what to do with edits that are staged but not yet written (save, discard or cancel) and reports whether
    ///     the folder (or the app) may be left. Rows are redrawn afterwards, since saving or discarding changes them.
    /// </summary>
    /// <param name="appClosing">True when the window is closing (so the question is only asked once).</param>
    public async Task<bool> CanLeaveFolderAsync(bool appClosing)
    {
        await Operators.FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: appClosing);
        bool okay = HelperVariables.OperationChangeFolderIsOkay;
        if (okay)
        {
            foreach (FileRowViewModel row in Rows)
            {
                row.Refresh();
            }
        }

        return okay;
    }

    /// <summary>True when the selection holds at least one file (not just folders): enables position actions.</summary>
    public bool HasSelectedFiles => SelectedRows.Any(predicate: row => !row.IsFolder);

    /// <summary>
    ///     Stages a position (latitude, longitude and the Coordinates composite) on every selected file, optionally
    ///     with the place names from GeoNames, and marks the rows as changed. Nothing is written to the files yet.
    /// </summary>
    /// <param name="latitude">Latitude as invariant text.</param>
    /// <param name="longitude">Longitude as invariant text.</param>
    /// <param name="lookUpPlace">Whether to also fill country, state, city and so on from the position.</param>
    /// <returns>The files for which the lookup found no place (empty when no lookup was asked for); their old place names are kept.</returns>
    public async Task<IReadOnlyList<DirectoryElement>> ApplyPositionToSelectionAsync(string latitude,
                                                                                      string longitude,
                                                                                      bool lookUpPlace)
    {
        List<DirectoryElement> files = GetSelectedElements()
                                      .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                      .ToList();
        List<DirectoryElement> notFound = [];
        FileLocking.FileListBeingUpdated = true;
        try
        {
            foreach (DirectoryElement file in files)
            {
                // A file still being read by ExifTool must not be edited under it.
                while (FileLocking.GenericLockCheckLockFile(fileNameWithoutPath: file.ItemNameWithoutPath))
                {
                    await Task.Delay(millisecondsDelay: 10);
                }

                foreach ((SourcesAndAttributes.ElementAttribute attribute, string value) in new[]
                         {
                             (SourcesAndAttributes.ElementAttribute.GPSLatitude, latitude),
                             (SourcesAndAttributes.ElementAttribute.GPSLongitude, longitude),
                             (SourcesAndAttributes.ElementAttribute.Coordinates, $"{latitude};{longitude}")
                         })
                {
                    file.SetAttributeValueAnyType(
                        attribute: attribute,
                        value: value,
                        version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite,
                        isMarkedForDeletion: false);
                }

                if (lookUpPlace)
                {
                    // The lookup may call the web, so it runs off the UI thread.
                    bool found = await Task.Run(function: () => ToponomyStaging.StageFromPosition(
                        file: file, latitude: latitude, longitude: longitude));
                    if (!found)
                    {
                        notFound.Add(item: file);
                    }
                }

                RefreshRow(directoryElement: file);
            }
        }
        finally
        {
            FileLocking.FileListBeingUpdated = false;
        }

        StatusText = $"Position applied to {files.Count} file(s); save to write it.";
        return notFound;
    }

    /// <summary>
    ///     Toolbar "Get toponomy and altitude for all selected files": each file's own position is looked up on GeoNames
    ///     and the place names and altitude are staged for writing (files without a position are skipped).
    /// </summary>
    /// <returns>How many files got data.</returns>
    public async Task<int> GetToponomyForSelectionAsync()
    {
        List<DirectoryElement> files = GetSelectedElements()
                                      .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                      .ToList();
        HelperVariables.OperationAPIReturnedOKResponse = true;
        int done = 0;
        IsBusy = true;
        FileLocking.FileListBeingUpdated = true;
        try
        {
            foreach (DirectoryElement file in files)
            {
                while (FileLocking.GenericLockCheckLockFile(fileNameWithoutPath: file.ItemNameWithoutPath))
                {
                    await Task.Delay(millisecondsDelay: 10);
                }

                string lat = EditSession.GetText(file: file, attribute: ElementAttribute.GPSLatitude);
                string lng = EditSession.GetText(file: file, attribute: ElementAttribute.GPSLongitude);
                if (lat.Length == 0 || lng.Length == 0)
                {
                    continue;
                }

                if (await Task.Run(function: () => ToponomyStaging.StageFromPosition(file: file, latitude: lat, longitude: lng)))
                {
                    done++;
                    RefreshRow(directoryElement: file);
                }
            }
        }
        finally
        {
            FileLocking.FileListBeingUpdated = false;
            IsBusy = false;
        }

        StatusText = HelperVariables.OperationAPIReturnedOKResponse
            ? $"Toponomy and altitude found for {done} of {files.Count} file(s); save to write it."
            : "The app could not reach the web service (GeoNames).";
        return done;
    }

    /// <summary>
    ///     Toolbar "Remove all location data": stages removal of the position and place names on every selected file.
    ///     Like the other edits it is only written on save.
    /// </summary>
    public async Task RemoveLocationDataFromSelectionAsync()
    {
        List<DirectoryElement> files = GetSelectedElements()
                                      .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                      .ToList();
        if (files.Count == 0)
        {
            return;
        }

        // The note about keywords that stay behind is a message box, so it is shown from a worker, off the UI thread.
        await Task.Run(action: () => EditLocation.WarnIfKeywordsRemain(files: files));
        FileLocking.FileListBeingUpdated = true;
        try
        {
            foreach (DirectoryElement file in files)
            {
                while (FileLocking.GenericLockCheckLockFile(fileNameWithoutPath: file.ItemNameWithoutPath))
                {
                    await Task.Delay(millisecondsDelay: 10);
                }

                await DataPointInteractions.ExifRemoveLocationData(
                    dirElemFileToModify: file,
                    attributeVersion: DirectoryElement.AttributeVersion.Stage3ReadyToWrite);
                RefreshRow(directoryElement: file);
            }
        }
        finally
        {
            FileLocking.FileListBeingUpdated = false;
        }

        StatusText = $"Location data removed from {files.Count} file(s); save to write it.";
    }

    /// <summary>Stages blank place names (country, state, city, sublocation) on these files and redraws them.</summary>
    public void ClearPlaceNames(IEnumerable<DirectoryElement> files)
    {
        foreach (DirectoryElement file in files)
        {
            ToponomyStaging.StageBlankPlace(file: file);
            RefreshRow(directoryElement: file);
        }
    }

    /// <summary>
    ///     Writes the staged edits to the files (ExifTool) and redraws their rows. Waits first for any read or save
    ///     still running, as the file may be locked by it.
    /// </summary>
    /// <param name="selectedOnly">True for the selected files, false for every file with pending edits.</param>
    public async Task SaveAsync(bool selectedOnly)
    {
        while (FileLocking.FileListBeingUpdated || FileLocking.FilesAreBeingSaved)
        {
            await Task.Delay(millisecondsDelay: 10);
        }

        HashSet<string> guids = selectedOnly
            ? HelperVariables.DirectoryElements.FindDirtyElements(optionalListOfDEs: GetSelectedElements()
                                                                     .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                                                     .ToList())
            : HelperVariables.DirectoryElements.FindDirtyElements();
        if (guids.Count == 0)
        {
            UiServices.ShowMessageBox(
                message: EditFieldViewModel.LocalisedOr(controlName: "mbx_Helper_WarningNothingInWriteQueue", type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: "There's nothing in your write-queue."),
                icon: UiMessageIcon.Warning);
            return;
        }

        IsBusy = true;
        try
        {
            await WriteSaveToFile.ExifWriteExifToFile(distinctGUIDs: guids);
        }
        catch (Exception ex)
        {
            Log.Error(exception: ex, message: "Saving failed");
            StatusText = $"Saving failed: {ex.Message}";
        }
        finally
        {
            FileLocking.FilesAreBeingSaved = false;
            IsBusy = false;
            foreach (FileRowViewModel row in Rows)
            {
                row.Refresh();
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
    ///     What a double-click on a row does: folders (and "..") open; files are edited by the window (Edit file data).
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

    /// <summary>
    ///     Replaces the selection (called by the grid or the tiles when the user selects). Updates each row's
    ///     <see cref="FileRowViewModel.IsSelected" /> and, when exactly one file is selected, loads its preview.
    /// </summary>
    /// <param name="rows">The newly selected rows.</param>
    public void SetSelection(IReadOnlyList<FileRowViewModel> rows)
    {
        HashSet<FileRowViewModel> wanted = [.. rows];
        foreach (FileRowViewModel row in SelectedRows.Where(predicate: row => !wanted.Contains(item: row)))
        {
            row.IsSelected = false;
        }

        foreach (FileRowViewModel row in rows)
        {
            row.IsSelected = true;
        }

        SelectedRows = rows;
        OnPropertyChanged(propertyName: nameof(HasSelectedFiles));
        _ = UpdatePreviewAsync();
        Map.ShowSelection(files: GetSelectedElements());
    }

    /// <summary>
    ///     Selection change that comes from code (select all, or from tile clicks): sets it and lets the grid mirror it.
    /// </summary>
    public void SetSelectionFromCode(IReadOnlyList<FileRowViewModel> rows)
    {
        SetSelection(rows: rows);
        SelectionChangedFromCode?.Invoke();
    }

    /// <summary>
    ///     A tile came on screen: shows its thumbnail from the cache if there is one, and tells the worker the
    ///     visible files are the ones wanted first.
    /// </summary>
    public void TileShown(FileRowViewModel row)
    {
        row.IsOnScreen = true;
        row.LoadThumbnail(bucket: _thumbnails.Bucket);
    }

    /// <summary>A tile left the screen: frees its decoded picture.</summary>
    public void TileHidden(FileRowViewModel row)
    {
        row.IsOnScreen = false;
        row.ReleaseThumbnail();
    }

    /// <summary>Asks the worker to do these files (the ones on screen) before the rest.</summary>
    public void PrioritiseThumbnails(IEnumerable<FileRowViewModel> visibleRows)
    {
        _thumbnails.Prioritise(elements: visibleRows.Select(selector: row => row.Element).ToList());
    }

    /// <summary>Redraws the row of an element after its values changed. UI thread only.</summary>
    internal void RefreshRow(DirectoryElement directoryElement)
    {
        if (_rowsByElement.TryGetValue(key: directoryElement, value: out FileRowViewModel row))
        {
            row.Refresh();
        }
    }

    private static string Message(string key,
                                   string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: fallback);
    }

    /// <summary>
    ///     "Copy geo data" (Ctrl+Shift+C): remembers the values of the one selected file in <see cref="CopyPool" />, to be
    ///     pasted onto others (also in another folder). Says so when not exactly one file is selected.
    /// </summary>
    internal void CopyGeoData()
    {
        IReadOnlyList<DirectoryElement> selected = GetSelectedElements();
        if (selected.Count != 1)
        {
            UiServices.ShowMessageBox(message: Message(key: "mbx_Helper_WarningTooManyFilesSelected", fallback: "This will only work if you have one and only one file selected."), icon: UiMessageIcon.Warning);
            return;
        }

        if (!CopyPool.CopyFrom(source: selected[0]))
        {
            UiServices.ShowMessageBox(message: Message(key: "mbx_Helper_WarningTooManyFilesSelected", fallback: "This will only work if you have one and only one file selected."), icon: UiMessageIcon.Warning);
        }
    }

    /// <summary>
    ///     "Paste geo data" (Ctrl+Shift+V), after the Paste What dialog: puts the ticked values of the copy pool on the write
    ///     queue of the selected files, one by one (a file the reader still holds is waited for), redrawing each row.
    /// </summary>
    internal async Task PasteGeoDataAsync(PasteWhatViewModel choice)
    {
        List<DirectoryElement> files = GetSelectedElements().Where(predicate: element => element.Type == DirectoryElement.ElementType.File).ToList();
        HashSet<ElementAttribute> ticked = choice.Ticked;
        for (int done = 0; done < files.Count; done++)
        {
            DirectoryElement file = files[done];
            while (FileLocking.GenericLockCheckLockFile(fileNameWithoutPath: file.ItemNameWithoutPath))
            {
                await Task.Delay(millisecondsDelay: 10);
            }

            StatusText = $"Processing: {file.ItemNameWithoutPath}";
            if (CopyPool.Paste(targets: [file], attributes: ticked, taken: choice.TakenMode, create: choice.CreateMode).Count > 0)
            {
                RefreshRow(directoryElement: file);
            }

            TaskbarProgress.SetValue(completed: done + 1, total: files.Count);
        }

        TaskbarProgress.SetState(state: UiTaskbarProgress.NoProgress);
        StatusText = $"{CountFiles()} files";
        RefreshMap();
    }

    /// <summary>Shows the current selection on the map again (its positions may have changed). UI thread only.</summary>
    internal void RefreshMap()
    {
        Map.ShowSelection(files: GetSelectedElements());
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

    /// <summary>Starts or stops thumbnail production when the view mode changes.</summary>
    partial void OnThumbnailsVisibleChanged(bool value)
    {
        if (!value)
        {
            _thumbnails.Stop();
            return;
        }

        RestartThumbnailsIfVisible();
        foreach (FileRowViewModel row in Rows)
        {
            _thumbnails.Queue(element: row.Element);
        }
    }

    /// <summary>
    ///     (Re)starts the thumbnail worker for the current folder when the tiles are showing; nothing is produced
    ///     while the details grid is shown (thumbnails are not wanted there).
    /// </summary>
    private void RestartThumbnailsIfVisible()
    {
        if (ThumbnailsVisible)
        {
            _thumbnails.Restart(displaySize: ThumbnailDisplaySize, onReady: OnThumbnailReady);
        }
    }

    /// <summary>
    ///     A thumbnail reached the cache (worker thread): if its tile is on screen, shows it.
    /// </summary>
    private void OnThumbnailReady(DirectoryElement element)
    {
        UiThread.Post(action: () =>
        {
            if (_rowsByElement.TryGetValue(key: element, value: out FileRowViewModel row) && row.IsOnScreen)
            {
                row.LoadThumbnail(bucket: _thumbnails.Bucket);
            }
        });
    }

    /// <summary>
    ///     Shows the preview of the selected file: waits a moment (a newer selection cancels this one), loads it off the
    ///     UI thread through Core's <see cref="PreviewLoader" />, and puts it in <see cref="PreviewImage" />.
    /// </summary>
    private async Task UpdatePreviewAsync()
    {
        _previewCts?.Cancel();
        CancellationTokenSource cts = new();
        _previewCts = cts;

        FileRowViewModel single = SelectedRows.Count == 1 && !SelectedRows[0].IsFolder ? SelectedRows[0] : null;
        Bitmap old = PreviewImage;
        PreviewImage = null;
        old?.Dispose();
        PreviewMessage = string.Empty;
        if (single == null)
        {
            return;
        }

        try
        {
            await Task.Delay(delay: PreviewDelay, cancellationToken: cts.Token);
            using SKBitmap loaded = await PreviewLoader.LoadAsync(directoryElement: single.Element, ct: cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            if (loaded == null)
            {
                PreviewMessage = EditFieldViewModel.LocalisedOr(controlName: "pbx_imagePreviewEmptyText", type: HelperControlAndMessageBoxHandling.FakeControlTypes.PictureBox, fallback: "No image to show");
                return;
            }

            PreviewImage = SkiaAvalonia.ToBitmap(source: loaded);
        }
        catch (OperationCanceledException)
        {
            // superseded by a newer selection
        }
        catch (Exception ex)
        {
            Log.Error(exception: ex, message: $"Preview failed for '{single.Element.FileNameWithPath}'");
            if (!cts.IsCancellationRequested)
            {
                PreviewMessage = EditFieldViewModel.LocalisedOr(controlName: "pbx_imagePreviewEmptyText", type: HelperControlAndMessageBoxHandling.FakeControlTypes.PictureBox, fallback: "No image to show");
            }
        }
    }

    /// <summary>The sort key of the name column (a file's name rather than an attribute).</summary>
    internal const string NameSortKey = FileListColumnCatalogue.FileName;

    /// <summary>The column the list is sorted by: a row property name ("Name", "Coordinates", "TakenDate", "City" ...).</summary>
    public string SortKey { get; private set; } = NameSortKey;

    /// <summary>True for ascending (A to Z, oldest first), false for descending.</summary>
    public bool SortAscending { get; private set; } = true;

    /// <summary>Raised after the sort column or direction changed (the view shows it in the column headers).</summary>
    public event Action SortChanged;

    /// <summary>
    ///     What clicking a column header does: sort by that column ascending, or flip the direction if the list already
    ///     is sorted by it.
    /// </summary>
    public void SortBy(string key)
    {
        SortAscending = key != SortKey || !SortAscending;
        SortKey = key;
        SortRows();
        SortChanged?.Invoke();
    }

    /// <summary>Sorts by a column in a given direction (the View, Sort by menu).</summary>
    public void SortBy(string key,
                       bool ascending)
    {
        SortKey = key;
        SortAscending = ascending;
        SortRows();
        SortChanged?.Invoke();
    }

    /// <summary>The model attribute behind a sort key (a column key); null means the file name.</summary>
    private static ElementAttribute? AttributeFor(string key)
    {
        return Enum.TryParse(value: key, result: out ElementAttribute attribute) ? attribute : null;
    }

    /// <summary>
    ///     Orders the rows by the current column with Core's <see cref="DirectoryElementComparer" /> (folders always on
    ///     top) and swaps them in with one change notification, which keeps large folders quick. The selection is kept.
    /// </summary>
    private void SortRows()
    {
        DirectoryElementComparer comparer = new(attribute: AttributeFor(key: SortKey), ascending: SortAscending);
        List<FileRowViewModel> sorted = Rows.OrderBy(keySelector: row => row.Element, comparer: comparer).ToList();
        Rows.ReplaceAll(items: sorted);
        SelectionChangedFromCode?.Invoke(); // the grid dropped its selection with the reset: mirror ours back
    }

    // ---- Batching for big folders -------------------------------------------------------------------------------
    // Core reports found files and finished metadata reads one at a time from worker threads. Posting each to the UI
    // thread (and each refresh raising a dozen property changes) swamps it on a folder of thousands, so both are
    // collected and applied in batches roughly every 100 ms.

    private readonly object _batchLock = new();
    private List<DirectoryElement> _newElements = [];
    private HashSet<DirectoryElement> _refreshElements = [];
    private bool _newRowsScheduled;
    private bool _refreshScheduled;

    /// <summary>Called from a worker thread for each file found: adds its row with the next batch.</summary>
    private void QueueNewRow(DirectoryElement element)
    {
        lock (_batchLock)
        {
            _newElements.Add(item: element);
            if (_newRowsScheduled)
            {
                return;
            }

            _newRowsScheduled = true;
        }

        _ = Task.Delay(millisecondsDelay: 100).ContinueWith(continuationAction: _ => UiThread.Post(action: FlushNewRows));
    }

    /// <summary>Adds the rows of every element found since the last batch (UI thread).</summary>
    private void FlushNewRows()
    {
        List<DirectoryElement> batch;
        lock (_batchLock)
        {
            batch = _newElements;
            _newElements = [];
            _newRowsScheduled = false;
        }

        if (batch.Count == 0)
        {
            return;
        }

        List<FileRowViewModel> added = [];
        foreach (DirectoryElement element in batch)
        {
            FileRowViewModel row = new(element: element);
            _rowsByElement[element] = row;
            added.Add(item: row);
            _thumbnails.Queue(element: element);
        }

        Rows.ReplaceAll(items: Rows.Concat(second: added).ToList()); // materialised: ReplaceAll clears Rows first
    }

    /// <summary>Called from a worker thread when a file's metadata arrived: redraws its row with the next batch.</summary>
    private void QueueRefresh(DirectoryElement element)
    {
        lock (_batchLock)
        {
            _refreshElements.Add(item: element);
            if (_refreshScheduled)
            {
                return;
            }

            _refreshScheduled = true;
        }

        _ = Task.Delay(millisecondsDelay: 100).ContinueWith(continuationAction: _ => UiThread.Post(action: FlushRefreshes));
    }

    /// <summary>Redraws the rows of every element whose metadata arrived since the last batch (UI thread).</summary>
    private void FlushRefreshes()
    {
        HashSet<DirectoryElement> batch;
        lock (_batchLock)
        {
            batch = _refreshElements;
            _refreshElements = [];
            _refreshScheduled = false;
        }

        foreach (DirectoryElement element in batch)
        {
            RefreshRow(directoryElement: element);
        }
    }

    /// <summary>How many real files (not folders) are listed.</summary>
    private int CountFiles()
    {
        return Rows.Count(predicate: row => !row.IsFolder);
    }
}

/// <summary>Tooltips for the main icon strip. One property per icon that has been ported so far.</summary>
public sealed class ToolbarCaptions
{
    public string Save { get; init; } = string.Empty;
    public string Refresh { get; init; } = string.Empty;
    public string Edit { get; init; } = string.Empty;
    public string GetAllFromWeb { get; init; } = string.Empty;
    public string RemoveGeoData { get; init; } = string.Empty;
    public string Feedback { get; init; } = string.Empty;
    public string Bug { get; init; } = string.Empty;
    public string Donate { get; init; } = string.Empty;
}
