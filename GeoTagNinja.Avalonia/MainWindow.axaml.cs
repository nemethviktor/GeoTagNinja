using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.Themes;
using GeoTagNinja.Avalonia.ViewModels;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia;

/// <summary>
///     The main window. It only wires events to <see cref="MainViewModel" /> (what to do) and builds the pieces that
///     need Avalonia types: the folder picker, the theme menu and the grid selection.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ThemeService _themeService;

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
        _viewModel.ScrollToRequested += ScrollToFile;
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "Ctrl+O"), Command = new RelayAction(action: () => _ = PickFolderAsync()) });
        KeyBindings.Add(new KeyBinding { Gesture = KeyGesture.Parse(gesture: "F5"), Command = new RelayAction(action: () => _ = _viewModel.RefreshAsync()) });
    }

    /// <summary>Adds one checkable entry per registered theme to View > Theme.</summary>
    private void BuildThemeMenu()
    {
        if (_themeService == null)
        {
            return;
        }

        foreach (ThemeDefinition theme in ThemeService.Themes)
        {
            MenuItem item = new()
            {
                Header = theme.DisplayName,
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
            options: new FolderPickerOpenOptions { AllowMultiple = false, Title = "Open folder" });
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
        _ = _viewModel.OpenFolderAsync(folder: FolderBox.Text);
    }

    /// <summary>Enter in the address bar opens the typed folder.</summary>
    private void OnFolderBoxKeyDown(object sender,
                                    KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _ = _viewModel.OpenFolderAsync(folder: FolderBox.Text);
            e.Handled = true;
        }
    }

    private void OnGridDoubleTapped(object sender,
                                    TappedEventArgs e)
    {
        _ = _viewModel.OpenRowAsync(row: FileGrid.SelectedItem as FileRowViewModel);
    }

    /// <summary>Keeps the view model's selection in step with the grid's.</summary>
    private void OnGridSelectionChanged(object sender,
                                        SelectionChangedEventArgs e)
    {
        _viewModel.SelectedRows = FileGrid.SelectedItems.OfType<FileRowViewModel>().ToList();
    }

    /// <summary>
    ///     Starts the shared start-up (database, settings, ExifTool) once the window is on screen and then opens the
    ///     first folder. Called by <see cref="App" /> after the window has been shown.
    /// </summary>
    /// <param name="folderToLaunchIn">The command-line folder, or null.</param>
    internal async Task StartAsync(string folderToLaunchIn)
    {
        try
        {
            await Task.Run(function: Startup.AvaloniaStartup.RunAsync);
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Start-up failed: {ex.Message}";
            return;
        }

        await _viewModel.OpenFolderAsync(folder: Startup.AvaloniaStartup.GetStartFolder(folderToLaunchIn: folderToLaunchIn));
    }
}
