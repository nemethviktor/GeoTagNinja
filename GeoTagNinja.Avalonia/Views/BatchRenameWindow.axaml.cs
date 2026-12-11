using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     Batch Rename (see <see cref="BatchRenameViewModel" />): closes with true when the user chose Rename and the
///     checks passed (the caller then runs <see cref="BatchRenameViewModel.ResultPlan" />), false otherwise.
/// </summary>
public partial class BatchRenameWindow : Window
{
    private readonly BatchRenameViewModel _viewModel;

    public BatchRenameWindow()
    {
        InitializeComponent();
        HelpWindow.Attach(window: this, topicId: "batch-rename");
    }

    internal BatchRenameWindow(BatchRenameViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        Closed += (_,
                   _) => viewModel.Close();
    }

    internal BatchRenameViewModel ViewModel => _viewModel;

    private void OnRenameClick(object sender,
                               RoutedEventArgs e)
    {
        if (_viewModel.TryAccept())
        {
            Close(true);
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close(false);
    }

    private async void OnPreviewAllClick(object sender,
                                         RoutedEventArgs e)
    {
        await new BatchRenamePreviewWindow(lines: _viewModel.PreviewLines()).ShowDialog(owner: this);
    }

    private async void OnBrowseClick(object sender,
                                     RoutedEventArgs e)
    {
        FolderPickerOpenOptions options = new() { AllowMultiple = false, Title = BatchRenameText.Get(key: "gbx_BatchRename_Destination") };
        if (_viewModel.DestinationFolder.Length > 0 &&
            System.IO.Directory.Exists(path: _viewModel.DestinationFolder))
        {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folderPath: _viewModel.DestinationFolder);
        }

        IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(options: options);
        string path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path != null)
        {
            _viewModel.DestinationFolder = path;
        }
    }

    private async void OnSavePresetClick(object sender,
                                         RoutedEventArgs e)
    {
        string name = (await PromptWindow.AskAsync(owner: this, title: BatchRenameText.Get(key: "frm_BatchRename"),
            prompt: BatchRenameText.Get(key: "mbx_BatchRename_PresetNamePrompt"),
            ok: _viewModel.Captions["Generic_OK"], cancel: _viewModel.Captions["Generic_Cancel"],
            initialText: _viewModel.LoadedPreset ?? string.Empty))?.Trim();
        if (string.IsNullOrEmpty(value: name))
        {
            return;
        }

        if (_viewModel.PresetExists(name: name) &&
            await MessageBoxWindow.ShowAsync(owner: this, message: BatchRenameText.Get(key: "mbx_BatchRename_PresetReplace", name),
                caption: BatchRenameText.Get(key: "frm_BatchRename"), buttons: UiMessageButtons.YesNo) != UiDialogResult.Yes)
        {
            return;
        }

        _ = _viewModel.SavePreset(name: name);
    }
}
