using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The Import/Export GPX dialog (see <see cref="GpxImportExportViewModel" />). It only collects and checks the
///     answers: with OK it closes with a <see cref="GpxDialogRequest" /> that the main window carries out.
/// </summary>
public partial class GpxImportExportWindow : Window
{
    private readonly GpxImportExportViewModel _viewModel;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(value: 1) };
    private string _oneFilePrompt;
    private string _anotherFolderPrompt;

    public GpxImportExportWindow()
    {
        InitializeComponent();
        HelpWindow.Attach(window: this, topicId: "gpx");
    }

    internal GpxImportExportWindow(GpxImportExportViewModel viewModel,
                                   GpxDialogTab tab) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        ApplyCaptions();
        Tabs.SelectedIndex = tab == GpxDialogTab.Export ? 1 : 0;
        ShowPaths();
        viewModel.PropertyChanged += (_,
                                      e) =>
        {
            if (e.PropertyName is nameof(GpxImportExportViewModel.OneFilePath) or nameof(GpxImportExportViewModel.AnotherFolderPath))
            {
                ShowPaths();
            }
        };
        _clock.Tick += (_,
                        _) => viewModel.Tick();
        Opened += (_,
                   _) => _clock.Start();
        Closed += (_,
                   _) => _clock.Stop();
    }

    private static string T(string key,
                            HelperControlAndMessageBoxHandling.FakeControlTypes type = HelperControlAndMessageBoxHandling.FakeControlTypes.Label)
    {
        return Mnemonics.Strip(caption: EditFieldViewModel.LocalisedOr(controlName: key, type: type, fallback: key));
    }

    private void ApplyCaptions()
    {
        const HelperControlAndMessageBoxHandling.FakeControlTypes button = HelperControlAndMessageBoxHandling.FakeControlTypes.Button;
        const HelperControlAndMessageBoxHandling.FakeControlTypes check = HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox;
        const HelperControlAndMessageBoxHandling.FakeControlTypes radio = HelperControlAndMessageBoxHandling.FakeControlTypes.RadioButton;
        Title = T(key: "FrmImportExportGpx", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Form);
        ImportTab.Header = T(key: "tpg_ImportExport_Import");
        ExportTab.Header = T(key: "tpg_ImportExport_Export");
        SourceHeading.Text = T(key: "gbx_ImportExportGpxSource");
        OneFileRadio.Content = T(key: "rbt_importOneFile", type: radio);
        CurrentFolderRadio.Content = T(key: "rbt_importFromCurrentFolder", type: radio);
        AnotherFolderRadio.Content = T(key: "rbt_importFromAnotherFolder", type: radio);
        _oneFilePrompt = T(key: "lbl_importOneFile");
        _anotherFolderPrompt = T(key: "lbl_importFromAnotherFolder");
        TimeHeading.Text = T(key: "gbx_ImportExportGpxTimeSetting");
        TimeAgainstLabel.Text = T(key: "lbl_ImportTimeAgainst");
        ShiftLabel.Text = T(key: "lbl_ShiftTrackTimeBy");
        DaysLabel.Text = T(key: "lbl_ImportGPXDays");
        HoursLabel.Text = T(key: "lbl_ImportGPXHours");
        MinutesLabel.Text = T(key: "lbl_ImportGPXMinutes");
        SecondsLabel.Text = T(key: "lbl_ImportGPXSeconds");
        PullShiftButton.Content = T(key: "btn_PullMostRecentTrackSyncShift", type: button);
        CameraTimeLabel.Text = T(key: "lbl_CameraTime");
        CameraTimeNote.Text = T(key: "lbl_CameraTimeNote");
        UseTimeZoneBox.Content = T(key: "ckb_UseTimeZone", type: check);
        UseDstBox.Content = T(key: "ckb_UseDST", type: check);
        TzTimeLabel.Text = T(key: "lbl_TZTime");
        TzNote.Text = T(key: "lbl_TZNote");
        MaxIntLabel.Text = T(key: "lbl_GeoMaxIntSecs");
        MaxExtLabel.Text = T(key: "lbl_GeoMaxExtSecs");
        OtherHeading.Text = T(key: "gbx_OtherSettings");
        LoadOnMapBox.Content = T(key: "ckb_LoadTrackOntoMap", type: check);
        OverlaySelectedBox.Content = T(key: "ckb_OverlayGPXForSelectedDatesOnly", type: check);
        DoNotQueryBox.Content = T(key: "ckb_DoNotQueryAPI", type: check);
        ExportHeading.Text = T(key: "gbx_SaveTrackTo");
        SaveToLabel.Text = T(key: "lbl_SaveTrackTo");
        TimeStampLabel.Text = T(key: "lbl_ExportTrackTimeStampType");
        TimeStampNote.Text = T(key: "lbl_ExportTrackTimeStampTypeNote");
        IncludeAltitudeBox.Content = T(key: "ckb_ExportTrackIncludeAltitude", type: check);
        SaveDefaultsButton.Content = T(key: "btn_SaveDefaults", type: button);
        ToolTip.SetTip(element: SaveDefaultsButton, value: T(key: "ttp_FrmImportExport_SaveDefaults", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolTip));
        OkButton.Content = T(key: "Generic_OK", type: button);
        CancelButton.Content = T(key: "Generic_Cancel", type: button);
    }

    /// <summary>Shows the chosen file or folder, or the "click there" prompt while none is chosen.</summary>
    private void ShowPaths()
    {
        OneFileText.Text = string.IsNullOrWhiteSpace(value: _viewModel.OneFilePath) ? _oneFilePrompt : _viewModel.OneFilePath;
        AnotherFolderText.Text = string.IsNullOrWhiteSpace(value: _viewModel.AnotherFolderPath) ? _anotherFolderPrompt : _viewModel.AnotherFolderPath;
    }

    private void OnTabChanged(object sender,
                              SelectionChangedEventArgs e)
    {
        // The defaults are those of the import side only.
        if (SaveDefaultsButton != null)
        {
            SaveDefaultsButton.IsEnabled = Tabs.SelectedIndex == 0;
        }
    }

    private async void OnBrowseOneFileClick(object sender,
                                            RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(options: new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(name: "Track Files") { Patterns = SupportedFileExtensions.GpxExtensions().Select(selector: extension => $"*.{extension}").ToList() }
            ]
        });
        string path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.OneFilePath = path;
        }
    }

    private async void OnBrowseAnotherFolderClick(object sender,
                                                  RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(options: new FolderPickerOpenOptions { AllowMultiple = false });
        string path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.AnotherFolderPath = path;
        }
    }

    private async void OnBrowseSaveToClick(object sender,
                                           RoutedEventArgs e)
    {
        IStorageFile file = await StorageProvider.SaveFilePickerAsync(options: new FilePickerSaveOptions
        {
            DefaultExtension = "gpx",
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType(name: "GPX (*.gpx)") { Patterns = ["*.gpx"] },
                new FilePickerFileType(name: "KML (*.kml)") { Patterns = ["*.kml"] }
            ]
        });
        string path = file?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.SaveTrackTo = path;
        }
    }

    private void OnPullShiftClick(object sender,
                                  RoutedEventArgs e)
    {
        if (!_viewModel.PullMostRecentShift())
        {
            UiServices.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "mbx_FrmImportNoStoredShiftValues", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: UiMessageIcon.Error);
        }
    }

    private void OnSaveDefaultsClick(object sender,
                                     RoutedEventArgs e)
    {
        _viewModel.SaveDefaults();
        UiServices.ShowMessageBox(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "mbx_GenericDone", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: UiMessageIcon.Information);
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        GpxDialogRequest request;
        if (Tabs.SelectedIndex == 0)
        {
            if (!_viewModel.TryBuildImport(request: out request))
            {
                UiServices.ShowMessageBox(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "mbx_FrmImportExportGpx_FileOrFolderDoesntExist", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: UiMessageIcon.Error);
                return;
            }
        }
        else if (!_viewModel.TryBuildExport(request: out request))
        {
            UiServices.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "mbx_FrmImportExportGpx_NoFileSelected", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: UiMessageIcon.Error);
            return;
        }

        Close(request);
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close(null);
    }

    /// <summary>Shows the dialog over <paramref name="owner" />; the request to carry out, or null when cancelled.</summary>
    internal static Task<GpxDialogRequest> AskAsync(Window owner,
                                                    GpxImportExportViewModel viewModel,
                                                    GpxDialogTab tab)
    {
        return new GpxImportExportWindow(viewModel: viewModel, tab: tab).ShowDialog<GpxDialogRequest>(owner: owner);
    }
}
