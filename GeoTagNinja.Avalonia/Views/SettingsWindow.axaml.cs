using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.Themes;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The Settings dialog (see <see cref="SettingsViewModel" />). OK validates and writes; Cancel, Escape and the
///     window's X discard (after asking, if something was changed). Opened by <see cref="MainWindow" />, which reads the
///     view model afterwards (language changed, and so on).
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly ThemeService _themeService;
    private bool _mayClose;

    public SettingsWindow()
    {
        InitializeComponent();
        HelpWindow.Attach(window: this, topicId: "settings");
    }

    internal SettingsWindow(SettingsViewModel viewModel,
                            ThemeService themeService) : this()
    {
        _viewModel = viewModel;
        _themeService = themeService;
        viewModel.SetCurrentTheme(themeId: themeService.Current.Id);
        viewModel.SetCurrentTextSize(textSizeId: TextSizeService.Instance?.Current.Id ?? TextSizeScale.DefaultId);
        DataContext = viewModel;
        Title = Mnemonics.Strip(caption: viewModel.Captions["tmi_Settings_Settings"]);
        SetGridHeaders();

        viewModel.VideoTicked += (_,
                                  _) => _ = ShowAsync(message: Msg(key: "mbx_Helper_WarningVideoExperimental"), buttons: UiMessageButtons.OK);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateFfmpegColour();
    }

    private void SetGridHeaders()
    {
        IReadOnlyDictionary<string, string> c = _viewModel.Captions;
        CityGrid.Columns[0].Header = c["Generic_Country"];
        CityGrid.Columns[1].Header = c["clh_TargetPointNameCustomCityLogic"];
        RulesGrid.Columns[0].Header = c["Generic_Country"];
        RulesGrid.Columns[1].Header = c["clh_DataPointName"];
        RulesGrid.Columns[2].Header = c["clh_DataPointConditionType"];
        RulesGrid.Columns[3].Header = c["clh_DataPointConditionValue"];
        RulesGrid.Columns[4].Header = c["clh_TargetPointName"];
        RulesGrid.Columns[5].Header = c["clh_TargetPointOutcome"];
        RulesGrid.Columns[6].Header = c["clh_TargetPointOutcomeCustom"];
    }

    private void OnViewModelPropertyChanged(object sender,
                                            PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.FfmpegPathIsBad))
        {
            UpdateFfmpegColour();
        }
    }

    // A path that is set but does not lead to ffmpeg is shown in red (a hint: whether it works is only known when a video needs a picture).
    private void UpdateFfmpegColour()
    {
        FfmpegBox.Foreground = _viewModel.FfmpegPathIsBad ? Brushes.Firebrick : null;
    }

    private static string Msg(string key) =>
        HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);

    private Task<UiDialogResult> ShowAsync(string message,
                                           UiMessageButtons buttons = UiMessageButtons.OK)
    {
        return MessageBoxWindow.ShowAsync(owner: this, message: message, caption: "GeoTagNinja", buttons: buttons);
    }

    #region OK / Cancel

    private async void OnOkClick(object sender,
                                 RoutedEventArgs e)
    {
        SettingsViewModel.Refusal refusal = _viewModel.Validate();
        if (refusal != null)
        {
            // stay open on the rules, with the offending row selected
            Tabs.SelectedIndex = 4;
            RulesGrid.SelectedItem = refusal.Row;
            RulesGrid.ScrollIntoView(item: refusal.Row, column: null);
            _ = await ShowAsync(message: refusal.Message);
            return;
        }

        bool restart = _viewModel.NeedsRestart;
        try
        {
            _viewModel.Apply(themeService: _themeService);
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Error(exception: ex, message: "The settings could not be saved");
            _ = await ShowAsync(message: Msg(key: "mbx_FrmMainApp_ErrorCantWriteSQLiteDB") + Environment.NewLine + ex.Message);
            return;
        }

        if (restart)
        {
            _ = await ShowAsync(message: Msg(key: "mbx_FrmSettings_PleaseRestartApp"));
        }

        _mayClose = true;
        Close(true);
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close(false);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e: e);
        if (_mayClose || !_viewModel.IsChanged)
        {
            return;
        }

        // Cancel, Escape and the X all land here: ask before throwing a changed dialog away.
        e.Cancel = true;
        UiDialogResult answer = await ShowAsync(message: Msg(key: "mbx_FrmSettings_QuestionDiscardChanges"), buttons: UiMessageButtons.YesNo);
        if (answer == UiDialogResult.Yes)
        {
            _mayClose = true;
            Close(false);
        }
    }

    #endregion

    #region Pickers

    private async void OnBrowseStartupFolderClick(object sender,
                                                  RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
            options: new FolderPickerOpenOptions { AllowMultiple = false, Title = _viewModel.Captions["rbt_SetStartup_Folder"] });
        string path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.StartupFolder = path;
        }
    }

    private async void OnBrowseFfmpegClick(object sender,
                                           RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(
            options: new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = _viewModel.Captions["lbl_FfmpegPath"],
                FileTypeFilter = [new FilePickerFileType(name: "ffmpeg") { Patterns = ["ffmpeg.exe"] }, new FilePickerFileType(name: "*.exe") { Patterns = ["*.exe"] }]
            });
        string path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.FfmpegPath = path;
        }
    }

    #endregion

    #region Rules

    private async void OnResetCityLogicClick(object sender,
                                             RoutedEventArgs e)
    {
        _viewModel.ResetCityLogic();
        _ = await ShowAsync(message: Msg(key: "Generic_Done"));
    }

    private void OnAddRuleClick(object sender,
                                RoutedEventArgs e)
    {
        RuleRowViewModel row = _viewModel.AddRule();
        RulesGrid.SelectedItem = row;
        RulesGrid.ScrollIntoView(item: row, column: null);
    }

    private void OnDeleteRuleClick(object sender,
                                   RoutedEventArgs e)
    {
        _viewModel.DeleteRule(rule: RulesGrid.SelectedItem as RuleRowViewModel);
    }

    private void OnMoveRuleUpClick(object sender,
                                   RoutedEventArgs e) => MoveSelected(delta: -1);

    private void OnMoveRuleDownClick(object sender,
                                     RoutedEventArgs e) => MoveSelected(delta: 1);

    private void MoveSelected(int delta)
    {
        if (RulesGrid.SelectedItem is RuleRowViewModel row)
        {
            _viewModel.MoveRule(rule: row, delta: delta);
            RulesGrid.SelectedItem = row;
        }
    }

    #endregion

    #region Export / import

    private async void OnExportClick(object sender,
                                     RoutedEventArgs e)
    {
        List<string> groups = await SettingsGroupsWindow.AskAsync(owner: this, question: Msg(key: "mbx_FrmSettings_QuestionWhatToExport"));
        if (groups == null)
        {
            return;
        }

        IStorageFile target = await StorageProvider.SaveFilePickerAsync(options: new FilePickerSaveOptions
        {
            SuggestedFileName = $"GeoTagNinja_Settings_Export_{DateTime.Now:yyyyMMdd_HHmm}",
            DefaultExtension = "db",
            FileTypeChoices = [new FilePickerFileType(name: "SQLite database") { Patterns = ["*.db"] }]
        });

        // Cancelling the save dialog now cancels the export (WinForms exported to the suggested name regardless).
        string path = target?.TryGetLocalPath();
        if (path == null)
        {
            return;
        }

        try
        {
            File.Copy(sourceFileName: HelperVariables.SettingsDatabaseFilePath, destFileName: path, overwrite: true);
            SettingsExport.DataExportSettings(settingsToExportList: groups, exportFilePath: path);
        }
        catch (Exception ex)
        {
            NLog.LogManager.GetCurrentClassLogger().Error(exception: ex, message: "Exporting the settings failed");
            _ = await ShowAsync(message: Msg(key: "mbx_FrmSettings_ErrorExportFailed") + ex.Message);
        }
    }

    private async void OnImportClick(object sender,
                                     RoutedEventArgs e)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(options: new FilePickerOpenOptions
        {
            AllowMultiple = false,
            Title = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "ofd_Settings_GetDatabaseFileToImport_SelectDatabaseFile",
                                                                          fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.OpenFileDialog),
            FileTypeFilter = [new FilePickerFileType(name: "SQLite database") { Patterns = ["*.db"] }]
        });
        string path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path == null)
        {
            return;
        }

        List<string> groups = await SettingsGroupsWindow.AskAsync(owner: this, question: Msg(key: "mbx_FrmSettings_QuestionWhatToImport"));
        if (groups == null)
        {
            return;
        }

        bool imported = false;
        try
        {
            imported = SettingsImport.DataImportSettings(settingsToImportList: groups, importFilePath: path);
        }
        catch (Exception ex)
        {
            // the import rolls itself back, so the settings database is whatever it was beforehand
            NLog.LogManager.GetCurrentClassLogger().Error(exception: ex, message: "Importing the settings failed");
            _ = await ShowAsync(message: Msg(key: "mbx_FrmSettings_ErrorImportFailed") + ex.Message);
        }

        if (imported)
        {
            // The database has been replaced under this dialog's copy, so the dialog is done: close without saving it
            // over the import (the old dialog did this with a static flag that also skipped later OK saves).
            _ = await ShowAsync(message: Msg(key: "mbx_FrmSettings_PleaseRestartApp"));
            _mayClose = true;
            Close(false);
        }
    }

    #endregion
}
