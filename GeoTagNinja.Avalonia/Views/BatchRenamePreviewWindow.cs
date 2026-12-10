using Avalonia.Controls;
using Avalonia.Data;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.Localisation;
using System.Collections.Generic;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>Batch Rename's "Preview All": every file's current name, new name and a note (the problem, or "unchanged").</summary>
internal sealed class BatchRenamePreviewWindow : Window
{
    internal BatchRenamePreviewWindow(IReadOnlyList<BatchRenamePreviewLine> lines)
    {
        Title = BatchRenameText.Get(key: "frm_BatchRename_Preview");
        Width = 900;
        Height = 520;
        MinWidth = 500;
        MinHeight = 300;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        DataGrid grid = new()
        {
            ItemsSource = lines,
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserResizeColumns = true,
            GridLinesVisibility = DataGridGridLinesVisibility.None,
            Margin = new global::Avalonia.Thickness(uniformLength: 12)
        };
        grid.Columns.Add(item: Column(header: BatchRenameText.Get(key: "lbl_BatchRename_CurrentFilename"), path: nameof(BatchRenamePreviewLine.Current), width: 300));
        grid.Columns.Add(item: Column(header: BatchRenameText.Get(key: "lbl_BatchRename_NewFilename"), path: nameof(BatchRenamePreviewLine.New), width: 300));
        grid.Columns.Add(item: Column(header: BatchRenameText.Get(key: "lbl_BatchRename_Note"), path: nameof(BatchRenamePreviewLine.Note), width: 260));
        Content = grid;
    }

    private static DataGridTextColumn Column(string header,
                                             string path,
                                             double width)
    {
        return new DataGridTextColumn
        {
            Header = header,
            Binding = new Binding(path: path),
            Width = new DataGridLength(value: width)
        };
    }
}
