using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using GeoTagNinja.Helpers;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using GeoTagNinja.Services;
using GeoTagNinja.Themes;
using GeoTagNinja.ViewModels;
using GeoTagNinja.Views;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.Help;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja;

/// <summary>
///     The main window. It only wires events to <see cref="MainViewModel" /> (what to do) and builds the pieces that
///     need Avalonia types: the folder picker, the theme menu and the grid selection.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly NLog.Logger Log = NLog.LogManager.GetCurrentClassLogger();

    private readonly MainViewModel _viewModel;
    private readonly ThemeService _themeService;

    /// <summary>The tiles currently on screen and their index in the list (for "visible first" thumbnail order).</summary>
    private readonly Dictionary<FileRowViewModel, int> _visibleTiles = [];

    private bool _prioritiseQueued;

    /// <summary>The row a Shift-click range starts from (the last plain or Ctrl click).</summary>
    private int _selectionAnchor;

    /// <summary>True while the grid's selection is being set from the view model (so it isn't read back as a user change).</summary>
    private bool _mirroringSelection;

    /// <summary>Only for the XAML designer and loader.</summary>
    public MainWindow() : this(viewModel: new MainViewModel(), themeService: null)
    {
    }

    /// <param name="viewModel">The state and actions behind the window.</param>
    /// <param name="themeService">Applies themes; null in the designer, which hides the theme menu items.</param>
    public MainWindow(MainViewModel viewModel,
                      ThemeService themeService)
    {
        _viewModel = viewModel;
        _themeService = themeService;
        InitializeComponent();
        DataContext = viewModel;
        BuildThemeMenu();
        _viewModel.SortChanged += ShowSortInHeaders;
        _viewModel.ScrollToRequested += ScrollToFile;
        _viewModel.SelectionChangedFromCode += MirrorSelectionToGrid;
        ConnectMap();
        _viewModel.PropertyChanged += (_,
                                       e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsScanning))
            {
                OnScanningChanged(isScanning: _viewModel.IsScanning);
            }
            else if (e.PropertyName == nameof(MainViewModel.ThumbnailDisplaySize))
            {
                FolderTreeView.AddHandler(routedEvent: ContextRequestedEvent, handler: OnFolderTreeContextRequested, routes: RoutingStrategies.Tunnel);
        ApplyTileSize();
            }
        };
        _viewModel.FolderTree.PropertyChanged += (_,
                                                 e) =>
        {
            if (e.PropertyName == nameof(FolderTreeViewModel.IsVisible))
            {
                ApplyFolderTreeWidth();
            }
        };
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+B"), Command = new RelayAction(action: () => _viewModel.FolderTree.IsVisible = !_viewModel.FolderTree.IsVisible) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+O"), Command = new RelayAction(action: () => _ = PickFolderAsync()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+Enter"), Command = new RelayAction(action: () => _ = OpenEditorAsync()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+S"), Command = new RelayAction(action: () => _ = _viewModel.SaveAsync(selectedOnly: false)) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+Shift+S"), Command = new RelayAction(action: () => _ = _viewModel.SaveAsync(selectedOnly: true)) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+Shift+C"), Command = new RelayAction(action: () => _viewModel.CopyGeoData()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+Shift+V"), Command = new RelayAction(action: () => _ = PasteGeoDataAsync()) });
        foreach (string smaller in new[] { "Ctrl+OemMinus", "Ctrl+Subtract" })
        {
            KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: smaller), Command = new RelayAction(action: () => ChangeThumbnailSize(delta: -ThumbnailStep)) });
        }

        foreach (string larger in new[] { "Ctrl+OemPlus", "Ctrl+Add" })
        {
            KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: larger), Command = new RelayAction(action: () => ChangeThumbnailSize(delta: ThumbnailStep)) });
        }

        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "F5"), Command = new RelayAction(action: () => _ = _viewModel.RefreshAsync()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "F1"), Command = new RelayAction(action: () => HelpWindow.ShowOrActivate(owner: this, topicId: HelpContent.DefaultTopicId)) });
        WireFileOperationKeys();
    }

    /// <summary>
    ///     Joins the map pane's view model to the browser control: scripts go to the page, the page's messages and
    ///     "loaded" signal come back, and a browser that can't start is reported.
    /// </summary>
    private void ConnectMap()
    {
        MapHost.CoreReady += MapWebViewSetup.Configure;
        _viewModel.Map.PositionPicked += OnMapPositionPicked;
        MapHost.WebMessageReceived += _viewModel.Map.OnWebMessage;
        MapHost.NavigationCompleted += _viewModel.Map.OnPageLoaded;
        MapHost.InitialisationFailed += _viewModel.Map.OnUnavailable;
        _viewModel.Map.ScriptRequested += MapHost.ExecuteScript;
    }

    /// <summary>Makes the tree's column as wide as stored when the tree is shown, and nothing when it is hidden.</summary>
    private void ApplyFolderTreeWidth()
    {
        MainColumns.ColumnDefinitions[0].Width = _viewModel.FolderTree.IsVisible
            ? new GridLength(value: _viewModel.FolderTree.Width)
            : new GridLength(value: 0);
        MainColumns.ColumnDefinitions[1].Width = _viewModel.FolderTree.IsVisible ? new GridLength(value: 5) : new GridLength(value: 0);
    }

    private const string PanelSettingsTab = "generic";
    private const string MapPaneWidthSettingId = "mapPaneWidth";
    private const string PreviewHeightSettingId = "previewHeight";

    /// <summary>The smallest stored pane size that is applied: a pane dragged (nearly) shut comes back usable.</summary>
    private const int MinimumStoredPaneSize = 80;

    /// <summary>True once the stored pane sizes are in place; until then closing must not overwrite them.</summary>
    private bool _panelSizesApplied;

    /// <summary>Gives the map pane and the preview the sizes they had when the app was last closed.</summary>
    private void ApplyPanelSizes()
    {
        if (ReadPanelSize(settingId: MapPaneWidthSettingId) is { } width)
        {
            ContentColumns.ColumnDefinitions[2].Width = new GridLength(value: width);
        }

        if (ReadPanelSize(settingId: PreviewHeightSettingId) is { } height)
        {
            FileRows.RowDefinitions[2].Height = new GridLength(value: height);
        }

        _panelSizesApplied = true;
    }

    private static int? ReadPanelSize(string settingId)
    {
        string stored = ApplicationSettings.DataReadSQLiteSettings(dataTable: HelperVariables.DtHelperDataApplicationSettings,
            settingTabPage: PanelSettingsTab,
            settingId: settingId);
        return int.TryParse(s: stored, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int size) && size >= MinimumStoredPaneSize
            ? size
            : null;
    }

    /// <summary>Stores the sizes of the panes the splitters set (the folder tree's is stored as it is dragged).</summary>
    private void SavePanelSizes()
    {
        if (!_panelSizesApplied)
        {
            return;
        }

        MenuSettings.WriteInt(settingId: MapPaneWidthSettingId, value: (int)Math.Round(a: ContentColumns.ColumnDefinitions[2].ActualWidth), settingTabPage: PanelSettingsTab);
        MenuSettings.WriteInt(settingId: PreviewHeightSettingId, value: (int)Math.Round(a: FileRows.RowDefinitions[2].ActualHeight), settingTabPage: PanelSettingsTab);
    }

    private void OnFolderTreeSplitterDragCompleted(object sender,
                                                   VectorEventArgs e)
    {
        _viewModel.FolderTree.SaveWidth(width: (int)MainColumns.ColumnDefinitions[0].ActualWidth);
    }

    private void OnHideFolderTreeClick(object sender,
                                       RoutedEventArgs e)
    {
        _viewModel.FolderTree.IsVisible = false;
    }

    private void OnRefreshFolderTreeClick(object sender,
                                          RoutedEventArgs e)
    {
        _ = RefreshFolderTreeAsync();
    }

    /// <summary>Re-reads the drives and takes the tree back to the folder the list shows.</summary>
    private async Task RefreshFolderTreeAsync()
    {
        await _viewModel.FolderTree.ReloadRootsAsync();
        await _viewModel.FolderTree.SelectFolderAsync(path: _viewModel.FolderPath);
    }

    /// <summary>
    ///     Builds the favourites menu each time it opens: "add"/"remove" for the folder the list shows, then the favourite
    ///     folders (each opens when clicked).
    /// </summary>
    private void OnFavouritesOpening(object sender,
                                     EventArgs e)
    {
        FolderTreeViewModel tree = _viewModel.FolderTree;
        MenuFlyout flyout = (MenuFlyout)sender;
        flyout.Items.Clear();

        string current = _viewModel.FolderPath;
        bool isFavourite = !string.IsNullOrEmpty(value: current) && tree.IsFavourite(path: current);
        MenuItem toggle = new() { Header = isFavourite ? tree.Captions.RemoveCurrent : tree.Captions.AddCurrent };
        toggle.Click += (_,
                         _) =>
        {
            if (isFavourite)
            {
                tree.RemoveFavourite(path: current);
            }
            else
            {
                tree.AddFavourite(path: current);
            }
        };
        flyout.Items.Add(toggle);
        flyout.Items.Add(new Separator());

        if (tree.Favourites.Count == 0)
        {
            flyout.Items.Add(new MenuItem { Header = tree.Captions.NoFavourites, IsEnabled = false });
            return;
        }

        foreach (string path in tree.Favourites)
        {
            MenuItem item = new() { Header = path };
            item.Click += (_,
                           _) => tree.ChooseFolder(path: path);
            flyout.Items.Add(item);
        }
    }

    /// <summary>Adds one checkable entry per registered theme to View > Theme.</summary>
    private void BuildThemeMenu()
    {
        if (_themeService == null)
        {
            return;
        }

        ThemeMenu.Items.Clear();
        foreach (ThemeDefinition theme in ThemeService.Themes)
        {
            MenuItem item = new()
            {
                Header = LocalisedChoiceNames.Theme(theme: theme).Replace(oldValue: "_", newValue: "__"),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "Theme",
                IsChecked = theme == _themeService.Current
            };
            item.Click += (_,
                           _) => _themeService.Apply(themeId: theme.Id);
            ThemeMenu.Items.Add(item);
        }
    }

    /// <summary>Shows the system folder picker and opens the chosen folder.</summary>
    private async Task PickFolderAsync()
    {
        System.Collections.Generic.IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            options: new FolderPickerOpenOptions { AllowMultiple = false, Title = Caption(key: "Generic_OpenFolder", fallback: "Open folder", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic) });
        string path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            await _viewModel.OpenFolderAsync(folder: path);
        }
    }

    /// <summary>Scrolls the grid to the row of the named entry, when it is listed.</summary>
    private void ScrollToFile(string fileName)
    {
        FileRowViewModel row = _viewModel.Rows.FirstOrDefault(predicate: r => r.Name == fileName);
        if (row != null)
        {
            FileGrid.ScrollIntoView(item: row, column: null);
        }
    }

    private void OnOpenFolderClick(object sender,
                                   RoutedEventArgs e)
    {
        _ = PickFolderAsync();
    }

    private void OnRefreshClick(object sender,
                                RoutedEventArgs e)
    {
        _ = _viewModel.RefreshAsync();
    }

    /// <summary>The grid's columns by key, as built from the user's layout.</summary>
    private readonly Dictionary<string, DataGridColumn> _columnsByKey = [];

    /// <summary>A grid row came on screen: marks it as edited when the file has unwritten edits, and keeps it in step.</summary>
    private void OnGridLoadingRow(object sender, DataGridRowEventArgs e)
    {
        if (e.Row.DataContext is FileRowViewModel row)
        {
            e.Row.Classes.Set(name: "edited", value: row.IsDirty);
            row.PropertyChanged += MarkRowEdited;
            e.Row.Tag = row;
        }
    }

    private void OnGridUnloadingRow(object sender, DataGridRowEventArgs e)
    {
        if (e.Row.Tag is FileRowViewModel row)
        {
            row.PropertyChanged -= MarkRowEdited;
            e.Row.Tag = null;
        }
    }

    /// <summary>The edited state of a row changed (after Refresh): restyles its grid row.</summary>
    private void MarkRowEdited(object sender, PropertyChangedEventArgs e)
    {
        if (sender is FileRowViewModel row)
        {
            foreach (DataGridRow gridRow in FileGrid.GetVisualDescendants().OfType<DataGridRow>().Where(predicate: candidate => ReferenceEquals(objA: candidate.Tag, objB: row)))
            {
                gridRow.Classes.Set(name: "edited", value: row.IsDirty);
            }
        }
    }

    /// <summary>Widths the user had set for columns that are hidden now, so showing them again restores the width.</summary>
    private readonly Dictionary<string, int> _hiddenWidths = [];

    /// <summary>
    ///     Builds the grid's columns from <see cref="FileListColumnCatalogue" />: every column WinForms has, in the order
    ///     and width the user saved (the settings are shared with the WinForms app); width 0 means hidden. Cells bind to the
    ///     row's indexer, so one definition serves every column.
    /// </summary>
    private void BuildColumns()
    {
        FileGrid.Columns.Clear();
        _columnsByKey.Clear();
        foreach (FileListColumnPlacement placement in FileListColumnCatalogue.ReadLayout())
        {
            string key = placement.Key;
            DataGridColumn column = key == FileListColumnCatalogue.FileName
                ? new DataGridTemplateColumn { CellTemplate = new FuncDataTemplate<FileRowViewModel>(build: (row, _) => NameCell(row: row), supportsRecycling: false) }
                : new DataGridTextColumn { Binding = new Binding(path: $"[{key}]") };
            column.Header = FileListColumnCatalogue.Caption(key: key);
            column.SortMemberPath = key;
            column.Width = new DataGridLength(value: placement.Width > 0 ? placement.Width : 100);
            column.IsVisible = placement.Width > 0;
            if (placement.Width <= 0)
            {
                _hiddenWidths[key] = 100;
            }

            FileGrid.Columns.Add(column);
            _columnsByKey[key] = column;
        }

        ShowSortInHeaders();
    }

    /// <summary>The name cell: the shell icon of the file type, then the name.</summary>
    private static Control NameCell(FileRowViewModel row)
    {
        StackPanel panel = new() { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Margin = new global::Avalonia.Thickness(left: 6, top: 0, right: 0, bottom: 0), VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center };
        panel.Children.Add(new Image { Source = row.Icon, Width = 16, Height = 16 });
        panel.Children.Add(new TextBlock { Text = row.Name, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center });
        if (HelperVariables.FlatMode && row.FullPath != null)
        {
            ToolTip.SetTip(element: panel, value: row.FullPath); // flat mode shows a relative path: the full one on hover
        }

        return panel;
    }

    /// <summary>Saves the column order and widths (width 0 for hidden ones) to the shared settings.</summary>
    private void SaveColumnLayout()
    {
        if (_columnsByKey.Count == 0)
        {
            return;
        }

        try
        {
            FileListColumnCatalogue.WriteLayout(layout: _columnsByKey
                .OrderBy(keySelector: pair => pair.Value.DisplayIndex)
                .Select(selector: (pair, index) => new FileListColumnPlacement(
                    Key: pair.Key,
                    Index: index,
                    Width: pair.Value.IsVisible ? Math.Max(val1: 20, val2: (int)pair.Value.ActualWidth) : 0))
                .ToList());
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Warn(exception: ex, message: "Could not save the column layout");
        }
    }

    /// <summary>View, Columns...: lets the user pick which columns the list shows (as WinForms' column dialog does).</summary>
    /// <summary>Settings > Settings: the dialog edits a copy and writes on OK (see <see cref="SettingsViewModel" />).</summary>
    /// <summary>
    ///     (Re)reads every caption of the window from the current app language: menus, toolbar tips, folder tree, column
    ///     headers, sort menu. Called at start-up and after Settings changed the language. The right-click menus and the
    ///     dialogs read their captions when they are built, so they follow without help.
    /// </summary>
    private void ApplyLanguage()
    {
        TextDirection.Instance.Refresh(); // right-to-left languages mirror every window
        // WinForms captions carry '&amp;' access keys; Avalonia's use '_', so the keys are dropped and literal underscores doubled.
        static string Menu(string key, string fallback) => Mnemonics.Strip(caption: Caption(key: key, fallback: fallback)).Replace(oldValue: "_", newValue: "__");

        FileMenu.Header = Menu(key: "tmi_File", fallback: "File");
        RefreshMenuItem.Header = Caption(key: "tsb_Refresh_lvwFileList", fallback: "Refresh").Replace(oldValue: "_", newValue: "__");
        EditDataMenuItem.Header = Menu(key: "tmi_File_EditFiles", fallback: "Edit file data...");
        BatchRenameMenuItem.Header = Menu(key: "tmi_File_BatchRename", fallback: "Batch Rename...");
        SaveAllMenuItem.Header = Menu(key: "tmi_File_SaveAll", fallback: "Save all");
        SaveSelectedMenuItem.Header = Menu(key: "tmi_File_SaveSelected", fallback: "Save selected");
        ExitMenuItem.Header = Menu(key: "tmi_File_Quit", fallback: "Exit");
        ImportExportGpxMenuItem.Header = Menu(key: "tmi_File_ImportExportGPX", fallback: "Import/Export GPX...");
        EditMenu.Header = Menu(key: "tmi_Edit", fallback: "Edit");
        SelectAllMenuItem.Header = Menu(key: "tmi_Edit_SelectAll", fallback: "Select All");
        SelectNoneMenuItem.Header = Menu(key: "tmi_Edit_SelectNone", fallback: "Select None");
        InvertSelectionMenuItem.Header = Menu(key: "tmi_Edit_InvertSelection", fallback: "Invert Selection");
        SettingsMenu.Header = Menu(key: "tmi_Settings", fallback: "Settings");
        SettingsMenuItem.Header = Menu(key: "tmi_Settings_Settings", fallback: "Settings");
        ViewMenu.Header = Menu(key: "tmi_View", fallback: "View");
        FolderTreeMenuItem.Header = Menu(key: "tmi_View_FolderTree", fallback: "Folder tree");
        DetailsMenuItem.Header = Menu(key: "tmi_View_Details", fallback: "Details");
        ThumbnailsMenuItem.Header = Menu(key: "tmi_View_Thumbnails", fallback: "Thumbnails");
        ThumbnailSizeMenu.Header = Menu(key: "tmi_View_ThumbnailSize", fallback: "Thumbnail size");
        SizeSmallMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_Small", fallback: "Small");
        SizeMediumMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_Medium", fallback: "Medium");
        SizeLargeMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_Large", fallback: "Large");
        SizeExtraLargeMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_ExtraLarge", fallback: "Extra Large");
        SmallerThumbnailsMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_Smaller", fallback: "Smaller thumbnails");
        LargerThumbnailsMenuItem.Header = Menu(key: "tmi_View_ThumbnailSize_Larger", fallback: "Larger thumbnails");
        ToolTip.SetTip(element: ThumbnailSizeSlider, value: Caption(key: "ttp_ThumbnailSize", fallback: "Thumbnail size", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolTip));
        HelpMenu.Header = Menu(key: "tmi_Help", fallback: "Help");
        HelpHelpMenuItem.Header = Menu(key: "tmi_Help_Help", fallback: "Help");
        HelpAboutMenuItem.Header = Menu(key: "tmi_Help_About", fallback: "About");
        DonateMenu.Header = Menu(key: "tmi_Help_Donate", fallback: "Donate");
        DonatePayPalMenuItem.Header = Menu(key: "tmi_Help_Donate_PayPal", fallback: "PayPal");
        DonateRevolutMenuItem.Header = Menu(key: "tmi_Help_Donate_Revolut", fallback: "Revolut");
        DonateBuyMeCoffeeMenuItem.Header = Menu(key: "tmi_Help_Donate_BuyMeCoffee", fallback: "Buy Me A Coffee");
        HelpFeedbackMenuItem.Header = Menu(key: "tmi_Help_FeedbackFeatureRequest", fallback: "Feedback / Feature request");
        HelpBugMenuItem.Header = Menu(key: "tmi_Help_BugReport", fallback: "Report a bug");
        ThemeMenu.Header = Caption(key: "lbl_Theme", fallback: "Theme", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
        GoButton.Content = Caption(key: "btn_FolderGo", fallback: "Go", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
        LatitudeLabel.Text = Mnemonics.Strip(caption: Caption(key: "lbl_lat", fallback: "Latitude", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label));
        LongitudeLabel.Text = Mnemonics.Strip(caption: Caption(key: "lbl_lng", fallback: "Longitude", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label));
        FavouritesLabel.Text = Mnemonics.Strip(caption: Caption(key: "lbl_Favourites", fallback: "Favourites", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label));
        foreach ((Button button, string key, string fallback, string tip) in new[]
                 {
                     (ShowOnMapButton, "btn_NavigateMapGo", "Show on Map", "ttp_NavigateMapGo"),
                     (ApplyPositionButton, "btn_loctToFile", "Save to File(s)", "ttp_loctToFile"),
                     (ApplyDestinationButton, "btn_loctToFileDestination", "Save to Destination", "ttp_loctToFileDestination"),
                     (SaveFavouriteButton, "btn_SaveFavourite", "Save Photo", "ttp_SaveFavourite"),
                     (LoadFavouriteButton, "btn_LoadFavourite", "Apply to Photos", "ttp_LoadFavourite"),
                     (ManageFavouritesButton, "btn_ManageFavourites", "Manage...", "ttp_ManageFavourites")
                 })
        {
            button.Content = Mnemonics.Strip(caption: Caption(key: key, fallback: fallback, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button)).Replace(oldValue: "_", newValue: "__");
            ToolTip.SetTip(element: button, value: Caption(key: tip, fallback: "", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolTip));
        }
        UpButton.Content = Menu(key: "tsb_OneFolderUp", fallback: "Up");

        FavouritesMenuItem.Header = Menu(key: "tmi_Settings_Favourites", fallback: "Manage Favourites");
        ImportFavouritesMenuItem.Header = Menu(key: "tmi_File_ImportFavouritesFromGeoSetter", fallback: "Import favourites from GeoSetter");

        _viewModel.LoadToolbarCaptions();
        _viewModel.FolderTree.LoadCaptions();
        _viewModel.Exif.LoadCaptions();
        ApplyExifColumnHeaders();
        LoadCopyPasteCaptions();
        foreach ((string key, DataGridColumn column) in _columnsByKey)
        {
            column.Header = FileListColumnCatalogue.Caption(key: key);
        }

        BuildSortMenu();
        BuildThemeMenu();
    }

    // ---- Favourite locations ---------------------------------------------------------------------------------

    private void OnFavouritePicked(object sender,
                                   SelectionChangedEventArgs e)
    {
        // an item was picked from the list (typing does not raise this): go there.
        if (e.AddedItems.Count > 0)
        {
            _viewModel.FavouriteText = e.AddedItems[0] as string ?? _viewModel.FavouriteText;
            _viewModel.OnFavouritePicked();
        }
    }

    private void OnSaveFavouriteClick(object sender,
                                      RoutedEventArgs e)
    {
        _viewModel.SaveFavourite();
    }

    private void OnLoadFavouriteClick(object sender,
                                      RoutedEventArgs e)
    {
        _viewModel.LoadFavourite();
    }

    private async void OnManageFavouritesClick(object sender,
                                               RoutedEventArgs e)
    {
        ManageFavouritesWindow dialog = new(viewModel: new FavouritesViewModel(selectedPhoto: _viewModel.FirstSelectedFile));
        _ = await dialog.ShowDialog<bool>(owner: this);
        _viewModel.ReloadFavourites();
    }

    /// <summary>File > Import favourites from GeoSetter: its geosetter_settings.zip, or the favorites.xml inside it.</summary>
    private async void OnImportGeoSetterFavouritesClick(object sender,
                                                        RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> picked = await StorageProvider.OpenFilePickerAsync(options: new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = Caption(key: "ofd_tmi_File_ImportFavouritesFromGeoSetter_SelectFile", fallback: "Select the GeoSetter export", type: HelperControlAndMessageBoxHandling.FakeControlTypes.OpenFileDialog),
            FileTypeFilter =
            [
                new FilePickerFileType(name: "GeoSetter (geosetter_settings.zip, favorites.xml)") { Patterns = ["*.zip", "*.xml"] }
            ]
        });
        string path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null)
        {
            return;
        }

        Favourites.GeoSetterImportResult result = await Task.Run(function: () => ImportGeoSetter(path: path));

        string Text(string key, string fallback) => Caption(key: key, fallback: fallback, type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);
        if (result.Error != null)
        {
            UiServices.ShowMessageBox(message: Text(key: "mbx_FrmMainApp_ErrorImportGeoSetterFavourites", fallback: "The GeoSetter favourites could not be imported.") + Environment.NewLine + result.Error,
                icon: UiMessageIcon.Error, buttons: UiMessageButtons.OK);
            return;
        }

        _viewModel.ReloadFavourites();
        string message = Text(key: "mbx_FrmMainApp_InfoImportGeoSetterFavouritesDone", fallback: "Favourites imported:") + Environment.NewLine + result.Imported;
        if (result.Skipped > 0)
        {
            message += Environment.NewLine + string.Format(format: Text(key: "mbx_FrmMainApp_InfoImportGeoSetterFavouritesSkipped", fallback: "{0} entries had no name or no usable position and were skipped."), arg0: result.Skipped);
        }

        UiServices.ShowMessageBox(message: message, icon: UiMessageIcon.Information, buttons: UiMessageButtons.OK);
    }

    /// <summary>Imports from the zip (favorites.xml only) or the xml file itself. Off the UI thread.</summary>
    private static Favourites.GeoSetterImportResult ImportGeoSetter(string path)
    {
        string temp = null;
        try
        {
            string xmlPath = path;
            if (string.Equals(a: Path.GetExtension(path: path), b: ".zip", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                // Only favorites.xml is taken out of the archive, into a folder of its own that is removed afterwards
                // (extracting every entry under its stored name would let a crafted archive write elsewhere).
                using ZipArchive archive = ZipFile.OpenRead(archiveFileName: path);
                ZipArchiveEntry entry = archive.Entries.FirstOrDefault(predicate: candidate => string.Equals(a: candidate.Name, b: "favorites.xml", comparisonType: StringComparison.OrdinalIgnoreCase));
                if (entry == null)
                {
                    return new Favourites.GeoSetterImportResult(Imported: 0, Skipped: 0, Error: "favorites.xml");
                }

                temp = Path.Combine(path1: Path.GetTempPath(), path2: "GeoTagNinja_" + Guid.NewGuid().ToString(format: "N"));
                _ = Directory.CreateDirectory(path: temp);
                xmlPath = Path.Combine(path1: temp, path2: "favorites.xml");
                entry.ExtractToFile(destinationFileName: xmlPath);
            }

            return Favourites.ImportGeoSetterFavourites(fileNameToParse: xmlPath);
        }
        catch (Exception ex)
        {
            return new Favourites.GeoSetterImportResult(Imported: 0, Skipped: 0, Error: ex.Message);
        }
        finally
        {
            if (temp != null && Directory.Exists(path: temp))
            {
                Directory.Delete(path: temp, recursive: true);
            }
        }
    }

    private async void OnSettingsClick(object sender,
                                       RoutedEventArgs e)
    {
        SettingsViewModel settings = new();
        bool saved = await new SettingsWindow(viewModel: settings, themeService: _themeService).ShowDialog<bool>(owner: this);
        if (saved)
        {
            if (settings.LanguageChanged)
            {
                ApplyLanguage();
            }

            // the map's search box reads the GeoNames username and language from the page, so hand it the new ones
            _viewModel.Map.ApplySearchSettings();

            _viewModel.StatusText = EditFieldViewModel.LocalisedOr(controlName: "Generic_Done", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Done.");
        }
    }

    private async void OnChooseColumnsClick(object sender,
                                            RoutedEventArgs e)
    {
        List<(string Key, string Caption, bool Visible)> entries = _columnsByKey
            .OrderBy(keySelector: pair => pair.Value.DisplayIndex)
            .Select(selector: pair => (pair.Key, FileListColumnCatalogue.Caption(key: pair.Key), pair.Value.IsVisible))
            .ToList();
        ColumnSelectionWindow dialog = new(entries: entries);
        await dialog.ShowDialog(owner: this);
        if (dialog.Result == null)
        {
            return;
        }

        foreach ((string key, bool visible) in dialog.Result)
        {
            DataGridColumn column = _columnsByKey[key];
            if (column.IsVisible && !visible)
            {
                _hiddenWidths[key] = Math.Max(val1: 40, val2: (int)column.ActualWidth);
            }
            else if (!column.IsVisible && visible)
            {
                column.Width = new DataGridLength(value: _hiddenWidths.GetValueOrDefault(key: key, defaultValue: 100));
            }

            column.IsVisible = visible;
        }

        SaveColumnLayout();
        BuildSortMenu();
    }

    /// <summary>
    ///     Clicking a column header: sort through the view model (typed values, folders on top) instead of the grid's own
    ///     text sort, which would put dates and numbers in the wrong order.
    /// </summary>
    private void OnGridSorting(object sender,
                               DataGridColumnEventArgs e)
    {
        e.Handled = true;
        string key = e.Column.SortMemberPath;
        if (!string.IsNullOrEmpty(value: key))
        {
            _viewModel.SortBy(key: key);
        }
    }

    /// <summary>Marks the sorted column's header with an arrow (the grid's own arrow is off, as we sort ourselves).</summary>
    private void ShowSortInHeaders()
    {
        foreach ((string key, DataGridColumn column) in _columnsByKey)
        {
            string caption = FileListColumnCatalogue.Caption(key: key);
            column.Header = key == _viewModel.SortKey
                ? $"{caption} {(_viewModel.SortAscending ? "▲" : "▼")}"
                : caption;
        }

        foreach (MenuItem item in SortMenu.Items.OfType<MenuItem>().Where(predicate: m => m.Tag is string))
        {
            item.IsChecked = (string)item.Tag == _viewModel.SortKey;
        }
    }

    /// <summary>View, Sort by: pick one of the shown columns (for the tile view, which has no headers) and the direction.</summary>
    private void BuildSortMenu()
    {
        SortMenu.Items.Clear();
        foreach ((string key, DataGridColumn column) in _columnsByKey.Where(predicate: pair => pair.Value.IsVisible)
                                                                         .OrderBy(keySelector: pair => pair.Value.DisplayIndex))
        {
            MenuItem item = new() { Header = FileListColumnCatalogue.Caption(key: key).Replace(oldValue: "_", newValue: "__"), Tag = key, ToggleType = MenuItemToggleType.Radio, GroupName = "SortKey" };
            string sortKey = key;
            item.Click += (_, _) => _viewModel.SortBy(key: sortKey, ascending: _viewModel.SortAscending);
            SortMenu.Items.Add(item);
        }

        SortMenu.Items.Add(new Separator());
        MenuItem ascending = new() { Header = Caption(key: "tmi_View_SortBy_Ascending", fallback: "Ascending").Replace(oldValue: "_", newValue: "__") };
        ascending.Click += (_, _) => _viewModel.SortBy(key: _viewModel.SortKey, ascending: true);
        MenuItem descending = new() { Header = Caption(key: "tmi_View_SortBy_Descending", fallback: "Descending").Replace(oldValue: "_", newValue: "__") };
        descending.Click += (_, _) => _viewModel.SortBy(key: _viewModel.SortKey, ascending: false);
        SortMenu.Items.Add(ascending);
        SortMenu.Items.Add(descending);
        ShowSortInHeaders();
    }

    private void OnEditFileDataClick(object sender,
                                     RoutedEventArgs e)
    {
        _ = OpenEditorAsync();
    }

    /// <summary>
    ///     A double-click (grid or tile): a folder opens, any file opens the "Edit file data" dialog, as in WinForms.
    /// </summary>
    private void OpenRowOrEdit(FileRowViewModel row)
    {
        Log.Trace(message: $"Double-click on '{row.Name}' (folder: {row.IsFolder}, selected: {row.IsSelected})");
        if (row.IsFolder)
        {
            _ = _viewModel.OpenRowAsync(row: row);
            return;
        }

        // The first click of the double-click normally selected the row; make sure of it (a tile may have been double-tapped before its selection).
        if (!row.IsSelected)
        {
            _viewModel.SetSelectionFromCode(rows: [row]);
        }

        _ = OpenEditorAsync();
    }

    /// <summary>
    ///     Opens the "Edit file data" dialog on the selected files (only files whose metadata has been read; folders are
    ///     skipped). Does nothing but say why when there is nothing to edit.
    /// </summary>
    private async Task OpenEditorAsync()
    {
        List<DirectoryElement> selectedFiles = _viewModel.GetSelectedElements()
                                                         .Where(predicate: element => element.Type == DirectoryElement.ElementType.File)
                                                         .ToList();
        if (selectedFiles.Count == 0)
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_WarningNoItemSelected", fallback: "No Item selected.", icon: UiMessageIcon.Warning);
            return;
        }

        // Files that are online-only (cloud placeholders) can't be read: say so, and edit the rest.
        List<DirectoryElement> files = selectedFiles.Where(predicate: element => !element.IsCloudOffline).ToList();
        if (files.Count < selectedFiles.Count)
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_ErrorNonHydratedItemsPresent",
                fallback: "Your selection contains files that haven't been parsed and will not be loaded for editing.",
                icon: files.Count == 0 ? UiMessageIcon.Error : UiMessageIcon.Warning);
            if (files.Count == 0)
            {
                return;
            }
        }

        if (files.Any(predicate: element => !System.IO.File.Exists(path: element.FileNameWithPath)))
        {
            ShowOpenMessage(key: "mbx_Helper_WarningFileDisappeared", fallback: "Your files seem to have disappeared.", icon: UiMessageIcon.Warning);
            return;
        }

        // A file whose metadata has not been read yet (the folder is still being read) is read next, and the dialog
        // opens as soon as it is there, rather than refusing or showing empty boxes that OK would write.
        Log.Trace(message: $"Edit file data requested for {files.Count} file(s)");
        List<DirectoryElement> unread = files.Where(predicate: element => !element.IsMetadataReadDone).ToList();
        if (unread.Count > 0)
        {
            string before = _viewModel.StatusText;
            _viewModel.StatusText = MainViewModel.Status(key: "lbl_Status_ReadingSelected", fallback: "Reading the data of the selected file(s) ...");
            HelperVariables.DirectoryElements.PrioritiseHydration(elements: unread);
            for (int waited = 0; unread.Any(predicate: element => !element.IsMetadataReadDone) && waited < 600; waited++)
            {
                await Task.Delay(millisecondsDelay: 100);
            }

            Log.Trace(message: $"Edit file data: waited {unread.Count} unread file(s), {unread.Count(predicate: element => !element.IsMetadataReadDone)} still unread");
            _viewModel.StatusText = before;
            files = files.Where(predicate: element => element.IsMetadataReadDone).ToList();
            if (files.Count == 0)
            {
                ShowOpenMessage(key: "mbx_FrmMainApp_ErrorNonHydratedItemsPresent",
                    fallback: "Your selection contains files that haven't been parsed and will not be loaded for editing.", icon: UiMessageIcon.Error);
                return;
            }
        }

        EditFileDataWindow window = new(viewModel: new EditFileViewModel(main: _viewModel, files: files));
        await window.ShowDialog(owner: this);
    }

    /// <summary>A localised message box for a problem found before the Edit dialog opens.</summary>
    private static void ShowOpenMessage(string key, string fallback, UiMessageIcon icon)
    {
        UiServices.ShowMessageBox(message: EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: fallback), icon: icon);
    }

    /// <summary>
    ///     Captions of Copy / Paste geo data: the File menu items and the right-click menu of the list and the tiles
    ///     (WinForms: <c>tmi_File_CopyGeoData</c>, <c>cmi_CopyGeoData</c> and so on).
    /// </summary>
    private void LoadCopyPasteCaptions()
    {
        string Caption(string key, string fallback) => EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem, fallback: fallback);

        CopyGeoMenuItem.Header = Caption(key: "tmi_File_CopyGeoData", fallback: "Copy All Geodata");
        PasteGeoMenuItem.Header = Caption(key: "tmi_File_PasteGeoData", fallback: "Paste Geodata");

        FlatModeMenuItem.Header = Caption(key: "tmi_File_FlatMode", fallback: "Flat Mode (parse Subfolders)");
    }

    /// <summary>Hooks the list's and the tiles' right-click menus up (once; the menus themselves are built per click).</summary>
    private void WireContextMenus()
    {
        // The list's right-click menus are built when the right button goes down (they depend on what was clicked).
        FileGrid.AddHandler(routedEvent: PointerPressedEvent, handler: OnGridRightPressed, routes: RoutingStrategies.Tunnel, handledEventsToo: true);
        FileGrid.AddHandler(routedEvent: PointerPressedEvent, handler: OnGridPointerPressedTunnel, routes: RoutingStrategies.Tunnel);
        FileGrid.AddHandler(routedEvent: ContextRequestedEvent, handler: OnGridContextRequested, routes: RoutingStrategies.Tunnel);
        TileScroller.AddHandler(routedEvent: ContextRequestedEvent, handler: OnTileContextRequested, routes: RoutingStrategies.Tunnel);
        // Ctrl + wheel resizes the thumbnails, as in other image browsers; the plain wheel scrolls
        TileScroller.AddHandler(routedEvent: PointerWheelChangedEvent, handler: OnTileWheel, routes: RoutingStrategies.Tunnel);
        ApplyTileSize();
    }


    // ---- Flat mode and the file list's right-click menu ----------------------------------------------------------

    /// <summary>The row and column under the pointer when the right-click menu was last asked for (null when none).</summary>
    private FileRowViewModel _menuRow;
    private string _menuColumnKey;

    private static string Caption(string key,
                                  string fallback,
                                  HelperControlAndMessageBoxHandling.FakeControlTypes type = HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: type, fallback: fallback);
    }

    /// <summary>File menu opened: shows whether flat mode is on.</summary>
    private void OnFileMenuOpened(object sender,
                                  RoutedEventArgs e)
    {
        FlatModeMenuItem.IsChecked = _viewModel.FlatMode;
    }

    /// <summary>File, Flat Mode: flips it and re-reads the folder (no question: the user has just chosen).</summary>
    private void OnFlatModeClick(object sender,
                                 RoutedEventArgs e)
    {
        _viewModel.FlatMode = !_viewModel.FlatMode;
        FlatModeMenuItem.IsChecked = _viewModel.FlatMode;
        if (!_viewModel.IsCollectionMode && !string.IsNullOrEmpty(value: _viewModel.FolderPath))
        {
            _ = _viewModel.OpenFolderAsync(folder: _viewModel.FolderPath, askFlatMode: false);
        }
    }

    /// <summary>
    ///     Right button on the grid: remembers the row and column under the pointer, selects the row when it is not selected
    ///     (as Windows lists do) and builds the menu for it.
    /// </summary>
    private void OnGridRightPressed(object sender,
                                    PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(relativeTo: this).Properties.IsRightButtonPressed)
        {
            return;
        }

        _menuRow = null;
        _menuColumnKey = null;
        if (e.Source is global::Avalonia.Visual source)
        {
            if (source.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is FileRowViewModel row)
            {
                _menuRow = row;
                if (!row.IsSelected)
                {
                    _viewModel.SetSelectionFromCode(rows: [row]);
                }
            }

            if (source.FindAncestorOfType<DataGridCell>(includeSelf: true) is { Parent: Panel cells } cell)
            {
                int index = cells.Children.OfType<DataGridCell>().ToList().IndexOf(item: cell);
                List<string> keys = _columnsByKey.OrderBy(keySelector: pair => pair.Value.DisplayIndex).Select(selector: pair => pair.Key).ToList();
                _menuColumnKey = index >= 0 && index < keys.Count ? keys[index] : null;
            }
        }

    }

    /// <summary>The grid asked for its context menu (right-click released, or the menu key): builds it for the cell last pressed and opens it.</summary>
    private void OnGridContextRequested(object sender,
                                        ContextRequestedEventArgs e)
    {
        BuildFileListMenu(includeFilter: _menuColumnKey != null).ShowAt(placementTarget: FileGrid, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>The same menu without Filter for the tiles (WinForms: the thumbnail view has no columns to filter by).</summary>
    private void OnTileContextRequested(object sender,
                                        ContextRequestedEventArgs e)
    {
        BuildFileListMenu(includeFilter: false).ShowAt(placementTarget: TileScroller, showAtPointer: true);
        e.Handled = true;
    }

    /// <summary>
    ///     The file list's right-click menu as WinForms has it: Filter (details only), Show / hide columns, Remove cached
    ///     data, Open coordinates in ..., Copy / Paste geo data, Select all / none / invert.
    /// </summary>
    private MenuFlyout BuildFileListMenu(bool includeFilter)
    {
        // A flyout, not a ContextMenu: in this window a ContextMenu opens but is never drawn.
        MenuFlyout menu = new();
        if (includeFilter && _menuColumnKey != null)
        {
            menu.Items.Add(BuildFilterMenu());
            menu.Items.Add(new Separator());
        }

        MenuItem Item(string key,
                      string fallback,
                      EventHandler<RoutedEventArgs> click,
                      string gesture = null,
                      HelperControlAndMessageBoxHandling.FakeControlTypes type = HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem)
        {
            MenuItem item = new() { Header = Mnemonics.Strip(caption: Caption(key: key, fallback: fallback, type: type)).Replace(oldValue: "_", newValue: "__") };
            if (gesture != null)
            {
                item.InputGesture = KeyGesture.Parse(gesture: gesture);
            }

            item.Click += click;
            return item;
        }

        menu.Items.Add(Item(key: "cmi_BatchRename", fallback: "Batch Rename...", click: OnBatchRenameClick, gesture: "Ctrl+Shift+R"));
        menu.Items.Add(Item(key: "Generic_Rename", fallback: "Rename", click: (_, _) => _ = RenameSelectedAsync(), gesture: "F2", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic));
        menu.Items.Add(Item(key: "Generic_Delete", fallback: "Delete", click: (_, _) => _ = DeleteSelectedAsync(permanently: false), gesture: "Delete", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(key: "cmi_ShowHideCols", fallback: "Show / hide columns", click: OnChooseColumnsClick));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(key: "cmi_RemoveCachedData", fallback: "Remove cached data", click: (_, _) => _viewModel.RemoveCachedData()));
        menu.Items.Add(Item(key: "cmi_OpenCoordsInAPI", fallback: "Open coordinates in API", click: (_, _) => OpenCoordinates(link: CoordinateLink.GeoNamesApi)));
        MenuItem browser = new() { Header = Caption(key: "cmi_OpenCoordsInBrowser", fallback: "Open Coordinates in Browser/Maps") };
        foreach ((string key, string fallback, CoordinateLink link) in new[]
                 {
                     ("cmi_OpenCoordsInBrowserBing", "Bing", CoordinateLink.Bing),
                     ("cmi_OpenCoordsInBrowserGeoNamesMaps", "GeoNames (Maps)", CoordinateLink.GeoNamesMaps),
                     ("cmi_OpenCoordsInBrowserGoogle", "Google Maps", CoordinateLink.Google),
                     ("cmi_OpenCoordsInBrowserWeGoHere", "WeGo/Here", CoordinateLink.WeGoHere),
                     ("cmi_OpenCoordsInBrowserOpenStreetMap", "OpenStreetMap", CoordinateLink.OpenStreetMap)
                 })
        {
            CoordinateLink target = link;
            browser.Items.Add(value: Item(key: key, fallback: fallback, click: (_, _) => OpenCoordinates(link: target)));
        }

        menu.Items.Add(browser);
        menu.Items.Add(Item(key: "cmi_CopyGeoData", fallback: "Copy All Geodata", click: OnCopyGeoDataClick, gesture: "Ctrl+Shift+C"));
        menu.Items.Add(Item(key: "cmi_PasteGeoData", fallback: "Paste Geodata", click: OnPasteGeoDataClick, gesture: "Ctrl+Shift+V"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(key: "cmi_SelectAll", fallback: "Select All", click: (_, _) => _viewModel.SelectAllFiles(), gesture: "Ctrl+A"));
        menu.Items.Add(Item(key: "cmi_SelectNone", fallback: "Select None", click: (_, _) => _viewModel.SelectNoFiles()));
        menu.Items.Add(Item(key: "cmi_InvertSelection", fallback: "Invert Selection", click: (_, _) => _viewModel.InvertSelection()));
        return menu;
    }

    /// <summary>
    ///     "Filter: column": Is Empty / Is Not Empty, Is / Is Not the clicked cell's value, Is... / Is Not... / Contains... /
    ///     Doesn't Contain... (asking for the text), Clear All. The filters of other columns stay (WinForms kept only the last).
    /// </summary>
    private MenuItem BuildFilterMenu()
    {
        const HelperControlAndMessageBoxHandling.FakeControlTypes generic = HelperControlAndMessageBoxHandling.FakeControlTypes.Generic;
        string key = _menuColumnKey;
        string clicked = _menuRow != null ? _viewModel.CellText(row: _menuRow, key: key) : string.Empty;
        MenuItem filter = new() { Header = $"{Caption(key: "Generic_Filter", fallback: "Filter", type: generic)}: {FileListColumnCatalogue.Caption(key: key).Replace(oldValue: "_", newValue: "__")}" };

        string OperatorText(FilterOperator op) => op switch
        {
            FilterOperator.IsEmpty => Caption(key: "Generic_IsEmpty", fallback: "Is Empty", type: generic),
            FilterOperator.IsNotEmpty => Caption(key: "Generic_IsNotEmpty", fallback: "Is Not Empty", type: generic),
            FilterOperator.Is => Caption(key: "Generic_Is", fallback: "Is", type: generic),
            FilterOperator.IsNot => Caption(key: "Generic_IsNot", fallback: "Is Not", type: generic),
            FilterOperator.Contains => Caption(key: "Generic_Contains", fallback: "Contains", type: generic),
            _ => Caption(key: "Generic_DoesntContain", fallback: "Doesn't Contain", type: generic)
        };

        void Add(FilterOperator op,
                 string value,
                 bool ask)
        {
            string opText = OperatorText(op: op);
            string header = ask ? $"{opText}..." : value.Length == 0 ? opText : $"{opText} \"{value}\"";
            MenuItem item = new() { Header = header.Replace(oldValue: "_", newValue: "__") };
            item.Click += async (_, _) =>
            {
                string text = value;
                if (ask)
                {
                    text = await PromptWindow.AskAsync(owner: this, title: Caption(key: "Generic_Filter", fallback: "Filter", type: generic), prompt: $"{opText}:",
                        ok: Caption(key: "Generic_OK", fallback: "OK", type: generic), cancel: Caption(key: "Generic_Cancel", fallback: "Cancel", type: generic));
                    if (string.IsNullOrEmpty(value: text))
                    {
                        return;
                    }
                }

                _ = _viewModel.ApplyFilter(filter: new ColumnFilter(Key: key, Operator: op, Value: text));
            };
            filter.Items.Add(value: item);
        }

        Add(op: FilterOperator.IsEmpty, value: string.Empty, ask: false);
        Add(op: FilterOperator.IsNotEmpty, value: string.Empty, ask: false);
        filter.Items.Add(value: new Separator());
        if (!FileListFilter.IsBlank(text: clicked))
        {
            Add(op: FilterOperator.Is, value: clicked.Trim(), ask: false);
            Add(op: FilterOperator.IsNot, value: clicked.Trim(), ask: false);
            filter.Items.Add(value: new Separator());
        }

        foreach (FilterOperator op in new[] { FilterOperator.Is, FilterOperator.IsNot, FilterOperator.Contains, FilterOperator.DoesNotContain })
        {
            Add(op: op, value: null, ask: true);
        }

        filter.Items.Add(value: new Separator());
        MenuItem clear = new() { Header = Caption(key: "Generic_ClearAll", fallback: "Clear All", type: generic) };
        clear.Click += (_, _) => _viewModel.ClearFilters();
        filter.Items.Add(value: clear);
        return filter;
    }

    /// <summary>Opens the one selected file's coordinates in the API (GeoNames JSON) or a map site, after the checks.</summary>
    private void OpenCoordinates(CoordinateLink link)
    {
        string url = _viewModel.BuildCoordinateLink(link: link);
        if (url != null)
        {
            OpenUrl(url: url);
        }
    }

    /// <summary>The state to go back to from minimised.</summary>
    private WindowState _stateBeforeMinimise = WindowState.Maximized;

    protected override void OnPropertyChanged(global::Avalonia.AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change: change);
        if (change.Property == WindowStateProperty && change.NewValue is WindowState state && state != WindowState.Minimized)
        {
            _stateBeforeMinimise = state;
        }
    }

    /// <summary>
    ///     A second launch of the app: shows this window (restored and in front) and opens the folder or collection it was
    ///     given, if any.
    /// </summary>
    internal void BringToFrontAndOpen(string request)
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _stateBeforeMinimise;
        }

        Activate();
        global::GeoTagNinja.Helpers.Startup.StartupArguments launch = global::GeoTagNinja.Helpers.Startup.StartupArguments.Parse(args: [request]);
        if (launch.IsCollection)
        {
            _ = _viewModel.OpenCollectionAsync(collectionFile: launch.CollectionFile);
        }
        else if (launch.Folder != null)
        {
            _ = _viewModel.OpenFolderAsync(folder: launch.Folder);
        }
    }

    private void OnCopyGeoDataClick(object sender,
                                    RoutedEventArgs e)
    {
        _viewModel.CopyGeoData();
    }

    private void OnPasteGeoDataClick(object sender,
                                     RoutedEventArgs e)
    {
        _ = PasteGeoDataAsync();
    }

    /// <summary>
    ///     "Paste geo data": the Paste What dialog over what was copied, then the paste onto the selected files. Says so when
    ///     nothing has been copied or no file is selected.
    /// </summary>
    private async Task PasteGeoDataAsync()
    {
        if (CopyPool.IsEmpty)
        {
            ShowOpenMessage(key: "mbx_Helper_WarningNothingToPaste", fallback: "Nothing to Paste.", icon: UiMessageIcon.Warning);
            return;
        }

        if (!_viewModel.GetSelectedElements().Any(predicate: element => element.Type == DirectoryElement.ElementType.File))
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_WarningNoItemSelected", fallback: "No Item selected.", icon: UiMessageIcon.Warning);
            return;
        }

        PasteWhatViewModel model = PasteWhatViewModel.ForCopyPool();
        if (await new PasteWhatWindow(viewModel: model).ShowDialog<bool>(owner: this))
        {
            await _viewModel.PasteGeoDataAsync(choice: model);
        }
    }

    private void OnSaveSelectedClick(object sender,
                                     RoutedEventArgs e)
    {
        _ = _viewModel.SaveAsync(selectedOnly: true);
    }

    private async void OnGetAllFromWebClick(object sender,
                                            RoutedEventArgs e)
    {
        _ = await _viewModel.GetToponomyForSelectionAsync();
    }

    private void OnImportGpxClick(object sender,
                                  RoutedEventArgs e)
    {
        _ = ShowGpxDialogAsync(tab: GpxDialogTab.Import);
    }

    private void OnExportGpxClick(object sender,
                                  RoutedEventArgs e)
    {
        _ = ShowGpxDialogAsync(tab: GpxDialogTab.Export);
    }

    /// <summary>Opens the Import/Export GPX dialog on the given tab and carries out what it asks for.</summary>
    private async Task ShowGpxDialogAsync(GpxDialogTab tab)
    {
        // As in WinForms: not while the metadata is still being read, and a warning in Flat Mode, where the track logic cannot
        // tell identically named files in different folders apart.
        if (HelperVariables.DirectoryElements.IsHydrating)
        {
            ShowOpenMessage(key: "mbx_FrmMainApp_WarningDataParseStillInProgress", fallback: "The data is still being read. Please wait.", icon: UiMessageIcon.Warning);
            return;
        }

        if (_viewModel.FlatMode &&
            UiServices.ShowMessageBoxWithResult(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_QuestionRunImportExportInFlatMode",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: UiMessageIcon.Question,
                buttons: UiMessageButtons.YesNo) != UiDialogResult.Yes)
        {
            return;
        }

        GpxDialogRequest request = await GpxImportExportWindow.AskAsync(owner: this, viewModel: await _viewModel.NewGpxViewModelAsync(), tab: tab);
        if (request != null)
        {
            await _viewModel.RunGpxRequestAsync(request: request);
        }
    }

    private async void OnRemoveGeoDataClick(object sender,
                                            RoutedEventArgs e)
    {
        await _viewModel.RemoveLocationDataFromSelectionAsync();
    }

    private void OnFeedbackClick(object sender,
                                 RoutedEventArgs e)
    {
        OpenUrl(url: "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=feature_request.md");
    }

    private void OnBugReportClick(object sender,
                                  RoutedEventArgs e)
    {
        OpenUrl(url: "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=bug_report.md");
    }

    private void OnDonateClick(object sender,
                               RoutedEventArgs e)
    {
        OpenUrl(url: "https://buymeacoffee.com/nemethv");
    }

    private void OnHelpClick(object sender,
                             RoutedEventArgs e)
    {
        HelpWindow.ShowOrActivate(owner: this, topicId: HelpContent.DefaultTopicId);
    }

    private void OnAboutClick(object sender,
                              RoutedEventArgs e)
    {
        AboutWindow.ShowOver(owner: this);
    }

    private void OnDonatePayPalClick(object sender,
                                     RoutedEventArgs e)
    {
        OpenUrl(url: "https://www.paypal.com/donate/?hosted_button_id=R5GSBXW8A5NNN");
    }

    private void OnDonateRevolutClick(object sender,
                                      RoutedEventArgs e)
    {
        RevolutQrWindow.ShowOver(owner: this);
    }

    /// <summary>Opens a web page in the default browser.</summary>
    private static void OpenUrl(string url)
    {
        _ = System.Diagnostics.Process.Start(startInfo: new System.Diagnostics.ProcessStartInfo(fileName: url) { UseShellExecute = true });
    }

    private void OnSaveAllClick(object sender,
                                RoutedEventArgs e)
    {
        _ = _viewModel.SaveAsync(selectedOnly: false);
    }

    /// <summary>
    ///     "Apply position": stages the position last picked on the map on the selected files. Like the WinForms app it
    ///     asks whether to look up the place names too, and, for files where none is found, whether to blank the old ones.
    /// </summary>
    /// <summary>The Map / Exif tab strip: shows one panel and hides the other (the native map window is kept, never rebuilt).</summary>
    private void OnRightTabChanged(object sender,
                                   SelectionChangedEventArgs e)
    {
        if (MapPanel == null || ExifPanel == null)
        {
            return;
        }

        bool exif = RightTabs.SelectedIndex == 1;
        MapPanel.IsVisible = !exif;
        ExifPanel.IsVisible = exif;
    }

    /// <summary>The grid's column headers are plain strings: set from the language (and again when it changes).</summary>
    private void ApplyExifColumnHeaders()
    {
        ExifGrid.Columns[index: 0].Header = _viewModel.Exif.TagCaption;
        ExifGrid.Columns[index: 1].Header = _viewModel.Exif.OriginalCaption;
        ExifGrid.Columns[index: 2].Header = _viewModel.Exif.ModifiedCaption;
    }

    /// <summary>Ctrl+C in the Exif list copies the selected lines (all of them when none is selected), tab-separated.</summary>
    private async void OnExifGridKeyDown(object sender,
                                         KeyEventArgs e)
    {
        if (e.Key != Key.C || !e.KeyModifiers.HasFlag(flag: KeyModifiers.Control))
        {
            return;
        }

        e.Handled = true;
        IEnumerable<ExifRowViewModel> rows = ExifGrid.SelectedItems.Count > 0
            ? ExifGrid.SelectedItems.OfType<ExifRowViewModel>()
            : _viewModel.Exif.Rows;
        string text = ExifRows.ToClipboardText(rows: rows.Select(selector: r => new ExifRow(Tag: r.Tag, Original: r.Original, Modified: r.Modified, Changed: r.Changed)));
        if (text.Length > 0 && Clipboard != null)
        {
            await ClipboardExtensions.SetTextAsync(clipboard: Clipboard, text: text);
        }
    }

    /// <summary>The position in the boxes, or false after telling the user there is none (instead of 0,0, as WinForms used).</summary>
    private bool TryGetBoxedPosition(out string latitude,
                                     out string longitude)
    {
        latitude = longitude = null;
        if (!_viewModel.Map.TryGetPosition(latitude: out double lat, longitude: out double lng))
        {
            _viewModel.StatusText = Caption(key: "lbl_EnterPositionFirst", fallback: "Enter a latitude (-90 to 90) and a longitude first, or click the map.", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
            return false;
        }

        latitude = MapPosition.Format(value: lat);
        longitude = MapPosition.Format(value: lng);
        return true;
    }

    private void OnShowOnMapClick(object sender,
                                  RoutedEventArgs e)
    {
        if (!_viewModel.Map.ShowTyped())
        {
            _viewModel.StatusText = Caption(key: "lbl_EnterPositionFirst", fallback: "Enter a latitude (-90 to 90) and a longitude first, or click the map.", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
        }
    }

    /// <summary>Enter in either position box does "Show on Map" (WinForms only did it in the longitude box).</summary>
    private void OnPositionBoxKeyDown(object sender,
                                      KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return)
        {
            // after the box has taken what was typed
            Dispatcher.UIThread.Post(action: () => OnShowOnMapClick(sender: sender, e: e), priority: DispatcherPriority.Input);
        }
    }

    private async void OnApplyPositionClick(object sender,
                                            RoutedEventArgs e)
    {
        await SavePositionToFilesAsync();
    }

    /// <summary>The answer to "look up the place names too?" and whether the user ticked "Don't ask again" (kept until the app closes).</summary>
    private bool _lookUpChoice;

    private bool _rememberLookUpChoice;

    /// <summary>"Save to File(s)": stages the position in the boxes on the selected files, asking about place names.</summary>
    private async Task SavePositionToFilesAsync()
    {
        if (!TryGetBoxedPosition(latitude: out string lat, longitude: out string lng))
        {
            return;
        }

        if (!_rememberLookUpChoice)
        {
            // "Don't ask again" keeps the answer, yes or no, until the app closes (as in WinForms).
            (UiDialogResult answer, bool remember) = await MessageBoxWindow.ShowWithCheckBoxAsync(
                owner: this,
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "lbl_QuestionAddToponomy",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label),
                caption: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: HelperControlAndMessageBoxHandling.MessageBoxCaption.Question.ToString(),
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBoxCaption),
                buttons: UiMessageButtons.YesNo,
                icon: UiMessageIcon.Question,
                checkBoxText: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "ckb_QuestionDontAskAgain",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox));
            _lookUpChoice = answer == UiDialogResult.Yes;
            _rememberLookUpChoice = remember;
        }

        bool lookUp = _lookUpChoice;

        IReadOnlyList<DirectoryElement> noPlace = await _viewModel.ApplyPositionToSelectionAsync(
            latitude: lat, longitude: lng, lookUpPlace: lookUp);
        if (noPlace.Count > 0 &&
            UiServices.ShowMessageBoxWithResult(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_QuestionNoRowsFromAPI",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: UiMessageIcon.Question,
                buttons: UiMessageButtons.YesNo) == UiDialogResult.Yes)
        {
            _viewModel.ClearPlaceNames(files: noPlace);
        }
    }

    private async void OnApplyDestinationClick(object sender,
                                               RoutedEventArgs e)
    {
        if (TryGetBoxedPosition(latitude: out string lat, longitude: out string lng))
        {
            await _viewModel.ApplyDestinationToSelectionAsync(latitude: lat, longitude: lng);
        }
    }

    /// <summary>
    ///     The user clicked the map or dropped the marker. A click only fills the boxes (done by the view model); a
    ///     dropped marker asks whether to put the position on the selected files. The question is posted to the UI
    ///     thread so it does not block the browser's own message handler, as WinForms' modal box did.
    /// </summary>
    private void OnMapPositionPicked(double latitude,
                                     double longitude,
                                     bool isDragged)
    {
        if (!isDragged || !_viewModel.HasSelectedFiles)
        {
            return;
        }

        Dispatcher.UIThread.Post(action: async () =>
        {
            if (UiServices.ShowMessageBoxWithResult(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_FrmMainApp_QuestionAddDraggedDataPointToFiles",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: UiMessageIcon.Question,
                    buttons: UiMessageButtons.YesNo) == UiDialogResult.Yes)
            {
                await SavePositionToFilesAsync();
            }
        });
    }

    /// <summary>The wait box, while one is open.</summary>
    private PleaseWaitWindow _waitWindow;

    /// <summary>
    ///     Opens the "please wait" box while a folder is scanned, like WinForms. It only appears if the scan takes more
    ///     than a moment, so small folders don't flash it. It is modal, so the window behind can't be used meanwhile.
    /// </summary>
    private async void OnScanningChanged(bool isScanning)
    {
        if (!isScanning)
        {
            _waitWindow?.Close();
            _waitWindow = null;
            return;
        }

        await Task.Delay(millisecondsDelay: 400);
        if (_viewModel.IsScanning && _waitWindow == null)
        {
            _waitWindow = new PleaseWaitWindow(viewModel: _viewModel);
            _ = _waitWindow.ShowDialog(owner: this);
        }
    }

    private bool _closeConfirmed;

    /// <summary>
    ///     Closing with edits that were never written asks first (save, discard or stay). The window is held open while
    ///     the question and any save run, then closed again once the answer allows it.
    /// </summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || e.Cancel)
        {
            return;
        }

        e.Cancel = true;
        _ = ConfirmCloseAsync();
    }

    private async Task ConfirmCloseAsync()
    {
        if (await _viewModel.CanLeaveFolderAsync(appClosing: true))
        {
            SaveColumnLayout();
            SavePanelSizes();
            _viewModel.Map.SaveLastPosition();
            _viewModel.SaveLastFolder();
            _viewModel.SaveThumbnailSize();
            _closeConfirmed = true;
            global::GeoTagNinja.Helpers.Startup.AppShutdown.Run();
            Close();
        }
    }

    private void OnExitClick(object sender,
                             RoutedEventArgs e)
    {
        Close();
    }

    private void OnUpClick(object sender,
                           RoutedEventArgs e)
    {
        string parent = _viewModel.GetParentFolder();
        if (parent != null)
        {
            _ = _viewModel.OpenFolderAsync(folder: parent);
        }
    }

    private void OnGoClick(object sender,
                           RoutedEventArgs e)
    {
        if (!_viewModel.IsCollectionMode)
        {
            _ = _viewModel.OpenFolderAsync(folder: FolderBox.Text);
        }
    }

    /// <summary>Enter in the address bar opens the typed folder.</summary>
    private void OnFolderBoxKeyDown(object sender,
                                    KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_viewModel.IsCollectionMode)
        {
            _ = _viewModel.OpenFolderAsync(folder: FolderBox.Text);
            e.Handled = true;
        }
    }

    private void OnGridDoubleTapped(object sender,
                                    TappedEventArgs e)
    {
        // (A double-click on a column divider is handled earlier, in OnGridPointerPressedTunnel.)
        if ((e.Source as global::Avalonia.Visual)?.FindAncestorOfType<DataGridColumnHeader>(includeSelf: true) != null)
        {
            return;
        }

        // Only a double-click on a row counts (not on a header or scroll bar); the row is the one under the pointer.
        DataGridRow rowControl = (e.Source as global::Avalonia.Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true);
        if (rowControl?.DataContext is not FileRowViewModel row)
        {
            return;
        }

        OpenRowOrEdit(row: row);
    }

    /// <summary>
    ///     A double-click on the divider between two column headers fits that column to its content, as in a spreadsheet.
    ///     It is caught on the way down (the divider is a drag handle that captures the pointer, so a Tapped event never
    ///     reaches the grid).
    /// </summary>
    private void OnGridPointerPressedTunnel(object sender,
                                            PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2 || e.Source is not global::Avalonia.Visual source || source.FindAncestorOfType<DataGridColumnHeader>(includeSelf: true) is not { } header)
        {
            return;
        }

        // The divider is not a control of its own: it is the last few pixels of a header (the grid resizes from there).
        const double edge = 6;
        double x = e.GetPosition(relativeTo: header).X;
        bool rightEdge = x >= header.Bounds.Width - edge;
        bool leftEdge = x <= edge;
        if (!rightEdge && !leftEdge)
        {
            return;
        }

        // in a right-to-left window the header's right edge is the divider of the column after it
        bool dividerBelongsToPrevious = (leftEdge && FlowDirection == global::Avalonia.Media.FlowDirection.LeftToRight) ||
                                        (rightEdge && FlowDirection == global::Avalonia.Media.FlowDirection.RightToLeft);
        AutoSizeColumnOf(header: header, leftGripper: dividerBelongsToPrevious);
        e.Handled = true;
    }

    /// <summary>
    ///     Sets the width of the column whose header divider was double-clicked to what its header and its widest cell need
    ///     (the left divider of a header belongs to the column on its left). The width is then saved like any other the
    ///     user sets.
    /// </summary>
    private void AutoSizeColumnOf(DataGridColumnHeader header,
                                  bool leftGripper)
    {
        string caption = header.Content?.ToString();
        DataGridColumn column = FileGrid.Columns.FirstOrDefault(predicate: c => c.IsVisible && string.Equals(a: c.Header?.ToString(), b: caption, comparisonType: StringComparison.Ordinal));
        if (column != null && leftGripper)
        {
            column = FileGrid.Columns.Where(predicate: c => c.IsVisible).OrderBy(keySelector: c => c.DisplayIndex).LastOrDefault(predicate: c => c.DisplayIndex < column.DisplayIndex);
        }

        string key = column == null ? null : _columnsByKey.FirstOrDefault(predicate: pair => pair.Value == column).Key;
        if (key == null)
        {
            return;
        }

        global::Avalonia.Media.Typeface typeface = new(fontFamily: FileGrid.FontFamily, style: FileGrid.FontStyle, weight: FileGrid.FontWeight);
        double Measure(string text)
        {
            return string.IsNullOrEmpty(value: text)
                ? 0
                : new global::Avalonia.Media.FormattedText(textToFormat: text, culture: System.Globalization.CultureInfo.CurrentCulture, flowDirection: FlowDirection,
                    typeface: typeface, emSize: FileGrid.FontSize, foreground: null).Width;
        }

        // header: text plus padding and room for the sort arrow; cells: text plus padding (the name column also holds an icon)
        double width = Measure(text: caption) + 44;
        double extra = key == FileListColumnCatalogue.FileName ? 40 : 24;
        foreach (FileRowViewModel row in _viewModel.Rows)
        {
            width = Math.Max(val1: width, val2: Measure(text: row[key: key]) + extra);
        }

        column.Width = new DataGridLength(value: Math.Clamp(value: Math.Ceiling(a: width), min: 40, max: 800));
    }

    /// <summary>Keeps the view model's selection in step with the grid's.</summary>
    private void OnGridSelectionChanged(object sender,
                                        SelectionChangedEventArgs e)
    {
        if (!_mirroringSelection)
        {
            _viewModel.SetSelection(rows: FileGrid.SelectedItems.OfType<FileRowViewModel>().ToList());
        }
    }

    /// <summary>Makes the grid show the view model's selection (after it was changed from the tiles).</summary>
    private void MirrorSelectionToGrid()
    {
        _mirroringSelection = true;
        try
        {
            FileGrid.SelectedItems.Clear();
            foreach (FileRowViewModel row in _viewModel.SelectedRows)
            {
                FileGrid.SelectedItems.Add(row);
            }
        }
        finally
        {
            _mirroringSelection = false;
        }
    }

    /// <summary>Edit | Select All: every file (the same as the context menu).</summary>
    private void OnSelectAllClick(object sender,
                                  RoutedEventArgs e)
    {
        _viewModel.SelectAllFiles();
    }

    /// <summary>Edit | Select None.</summary>
    private void OnSelectNoneClick(object sender,
                                   RoutedEventArgs e)
    {
        _viewModel.SelectNoFiles();
    }

    /// <summary>Edit | Invert Selection.</summary>
    private void OnInvertSelectionClick(object sender,
                                        RoutedEventArgs e)
    {
        _viewModel.InvertSelection();
    }

    private void OnShowDetailsClick(object sender,
                                    RoutedEventArgs e)
    {
        _viewModel.ThumbnailsVisible = false;
        MirrorSelectionToGrid();
    }

    private void OnShowThumbnailsClick(object sender,
                                       RoutedEventArgs e)
    {
        _viewModel.ThumbnailsVisible = true;
    }

    /// <summary>A tile was created for a row that came into view: show its thumbnail and ask for the visible ones first.</summary>
    /// <summary>Right-click on a folder in the tree: add it to the favourites or remove it (as WinForms did).</summary>
    private void OnFolderTreeContextRequested(object sender,
                                              ContextRequestedEventArgs e)
    {
        FolderNodeViewModel node = (e.Source as global::Avalonia.Visual)?.GetSelfAndVisualAncestors()
                                                       .OfType<global::Avalonia.StyledElement>()
                                                       .Select(selector: element => element.DataContext)
                                                       .OfType<FolderNodeViewModel>()
                                                       .FirstOrDefault();
        if (node == null || node.IsPlaceholder || string.IsNullOrEmpty(value: node.FullPath))
        {
            return;
        }

        FolderTreeViewModel tree = _viewModel.FolderTree;
        string path = node.FullPath;
        bool isFavourite = tree.IsFavourite(path: path);
        MenuItem toggle = new() { Header = isFavourite ? tree.Captions.RemoveThis : tree.Captions.AddThis };
        toggle.Click += (_,
                         _) =>
        {
            if (isFavourite)
            {
                tree.RemoveFavourite(path: path);
            }
            else
            {
                tree.AddFavourite(path: path);
            }
        };
        // From the mouse the menu opens at the pointer; from the keyboard (menu key, Shift+F10) there is no pointer, so it
        // opens beside the folder instead of in the corner of the screen.
        Control row = (e.Source as global::Avalonia.Visual)?.GetSelfAndVisualAncestors().OfType<TreeViewItem>().FirstOrDefault();
        bool fromPointer = e.TryGetPosition(relativeTo: FolderTreeView, point: out _);
        new MenuFlyout { Items = { toggle } }.ShowAt(placementTarget: fromPointer || row == null ? FolderTreeView : row, showAtPointer: fromPointer);
        e.Handled = true;
    }

    /// <summary>The size step of the menu items, the keys and the mouse wheel.</summary>
    private const int ThumbnailStep = 16;

    private void ChangeThumbnailSize(int delta)
    {
        if (_viewModel.ThumbnailsVisible)
        {
            _viewModel.ThumbnailDisplaySize += delta;
        }
    }

    private void OnTileWheel(object sender,
                             PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            ChangeThumbnailSize(delta: e.Delta.Y > 0 ? ThumbnailStep : -ThumbnailStep);
            e.Handled = true;
        }
    }

    private void OnSmallerThumbnailsClick(object sender,
                                          RoutedEventArgs e) => ChangeThumbnailSize(delta: -ThumbnailStep);

    private void OnLargerThumbnailsClick(object sender,
                                         RoutedEventArgs e) => ChangeThumbnailSize(delta: ThumbnailStep);

    private void OnThumbnailPresetClick(object sender,
                                        RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && int.TryParse(s: tag, result: out int size))
        {
            _viewModel.ThumbnailDisplaySize = size;
        }
    }

    /// <summary>Ticks the preset (Small ... Extra Large) that matches the size in use, if any.</summary>
    private void OnThumbnailSizeMenuOpened(object sender,
                                           RoutedEventArgs e)
    {
        foreach (MenuItem item in new[] { SizeSmallMenuItem, SizeMediumMenuItem, SizeLargeMenuItem, SizeExtraLargeMenuItem })
        {
            item.Icon = item.Tag is string tag && tag == _viewModel.ThumbnailDisplaySize.ToString(provider: System.Globalization.CultureInfo.InvariantCulture)
                ? new TextBlock { Text = "✓" }
                : null;
        }
    }

    /// <summary>Sizes the tiles (picture, and the grid cell around it) to the chosen thumbnail size.</summary>
    private void ApplyTileSize()
    {
        int size = _viewModel.ThumbnailDisplaySize;
        Resources["ThumbnailPictureSize"] = (double)size;
        if (TileRepeater.Layout is global::Avalonia.Layout.UniformGridLayout layout)
        {
            layout.MinItemWidth = size + 22;
            layout.MinItemHeight = size + 42;
        }
    }

    private void OnTilePrepared(object sender,
                                ItemsRepeaterElementPreparedEventArgs e)
    {
        if (e.Element.DataContext is FileRowViewModel row)
        {
            _visibleTiles[row] = e.Index;
            _viewModel.TileShown(row: row);
            QueuePrioritise();
        }
    }

    /// <summary>A tile scrolled out of view: its decoded picture is freed.</summary>
    private void OnTileClearing(object sender,
                                ItemsRepeaterElementClearingEventArgs e)
    {
        if (e.Element.DataContext is FileRowViewModel row)
        {
            _ = _visibleTiles.Remove(key: row);
            _viewModel.TileHidden(row: row);
        }
    }

    /// <summary>
    ///     Passes the on-screen files to the thumbnail worker, once per burst of scrolling (many tiles are prepared in
    ///     one layout pass).
    /// </summary>
    private void QueuePrioritise()
    {
        if (_prioritiseQueued)
        {
            return;
        }

        _prioritiseQueued = true;
        Dispatcher.UIThread.Post(action: () =>
        {
            _prioritiseQueued = false;
            _viewModel.PrioritiseThumbnails(visibleRows: _visibleTiles.OrderBy(keySelector: pair => pair.Value).Select(selector: pair => pair.Key));
        }, priority: DispatcherPriority.Background);
    }

    /// <summary>
    ///     Tile selection as in a file manager: click selects only that tile, Ctrl+click toggles it, Shift+click selects
    ///     the range from the last click.
    /// </summary>
    private void OnTilePointerPressed(object sender,
                                      PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: FileRowViewModel row })
        {
            return;
        }

        if (e.GetCurrentPoint(relativeTo: this).Properties.IsRightButtonPressed)
        {
            // right-click: like Windows lists, a click on an unselected tile selects it alone; the menu is the shared one
            if (!row.IsSelected)
            {
                _viewModel.SetSelectionFromCode(rows: [row]);
            }

            return;
        }

        if (!e.GetCurrentPoint(relativeTo: this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        int index = _viewModel.Rows.IndexOf(item: row);
        List<FileRowViewModel> selection;
        if (e.KeyModifiers.HasFlag(flag: KeyModifiers.Shift))
        {
            int from = Math.Min(val1: _selectionAnchor, val2: index);
            int to = Math.Max(val1: _selectionAnchor, val2: index);
            selection = _viewModel.Rows.Skip(count: from).Take(count: to - from + 1).ToList();
        }
        else if (e.KeyModifiers.HasFlag(flag: KeyModifiers.Control))
        {
            selection = [.. _viewModel.SelectedRows];
            if (!selection.Remove(item: row))
            {
                selection.Add(item: row);
            }

            _selectionAnchor = index;
        }
        else
        {
            selection = [row];
            _selectionAnchor = index;
        }

        _viewModel.SetSelectionFromCode(rows: selection);
    }

    private void OnTileDoubleTapped(object sender,
                                    TappedEventArgs e)
    {
        if (sender is Control { DataContext: FileRowViewModel row })
        {
            OpenRowOrEdit(row: row);
        }
    }

    /// <summary>
    ///     The part of start-up that needs the window on screen, then the first folder. Called by <see cref="App" />
    ///     once the shared start-up (database, settings, ExifTool; see <see cref="Startup.StartupRunner.RunAsync" />)
    ///     has run behind the splash screen and the window has been shown.
    /// </summary>
    /// <param name="launch">What the command line asked for (a folder, a collection file, or neither).</param>
    /// <param name="startupError">The exception the shared start-up ended with, or null.</param>
    internal async Task StartAsync(global::GeoTagNinja.Helpers.Startup.StartupArguments launch,
                                   Exception startupError = null)
    {
        if (startupError != null)
        {
            _viewModel.StatusText = MainViewModel.Status(key: "lbl_Status_StartupFailed", fallback: "Start-up failed: {0}", arg0: startupError.Message);
            return;
        }

        _viewModel.LoadStoredThumbnailSize();

        // The columns need the saved layout, the folder tree the favourites and width: both come from the settings database.
        BuildColumns();
        BuildSortMenu();
        await _viewModel.FolderTree.InitialiseAsync();
        _viewModel.ReloadFavourites();
        ApplyLanguage();
        WireContextMenus();
        ApplyFolderTreeWidth();
        ApplyPanelSizes();

        // The page needs the settings (map colours, search language) that the start-up has just loaded. A map that
        // can't be built must not stop the folder from opening.
        try
        {
            _viewModel.Map.RestoreLastPosition();
            MapHost.NavigateToString(html: _viewModel.Map.BuildPage());
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Error(exception: ex, message: "The map page could not be built");
            _viewModel.Map.OnUnavailable(exception: ex);
        }

        if (launch.IsCollection)
        {
            await _viewModel.OpenCollectionAsync(collectionFile: launch.CollectionFile);
        }
        else
        {
            await _viewModel.OpenFolderAsync(folder: Startup.StartupRunner.GetStartFolder(folderToLaunchIn: launch.Folder));
        }

        // The main window is up: now the one-off "this changed" messages and, after an update, what's new (the changelog
        // window). They are modal, so they wait for the folder to be shown first.
        try
        {
            global::GeoTagNinja.Helpers.Startup.UpgradeNotices.ShowPendingNotices();
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Warn(exception: ex, message: "The upgrade notices could not be shown");
        }

        // then the online check and, if a newer version is out, the offer to update
        await Services.UpdateService.CheckAsync(window: this);
    }
}
