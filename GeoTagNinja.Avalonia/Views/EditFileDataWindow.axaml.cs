using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The "Edit file data" dialog: tabs of fields for the selected files, edited one file at a time. All logic is in
///     <see cref="EditFileViewModel" />; this class only wires the buttons. Closing any other way than OK counts as Cancel.
/// </summary>
public partial class EditFileDataWindow : Window
{
    private readonly EditFileViewModel _viewModel;
    private bool _committed;

    public EditFileDataWindow()
    {
        InitializeComponent();
    }

    internal EditFileDataWindow(EditFileViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        string title = HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: "FrmEditFileData", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Form);
        Title = string.IsNullOrWhiteSpace(value: title) ? "Edit file data" : title;
        // Ctrl+V anywhere: a latitude/longitude pair on the clipboard fills both boxes (anything else pastes as usual).
        AddHandler(routedEvent: KeyDownEvent, handler: OnWindowKeyDown, routes: RoutingStrategies.Tunnel);
        Closing += (_, _) =>
        {
            if (!_committed)
            {
                _viewModel.Cancel(); // the window was closed (Esc, close button): drop the edits
            }
        };
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        if (_viewModel.Commit())
        {
            _committed = true;
            Close();
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close();
    }

    private void OnNextClick(object sender,
                             RoutedEventArgs e)
    {
        _viewModel.SelectNext();
    }

    private async void OnWindowKeyDown(object sender,
                                       KeyEventArgs e)
    {
        if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control && Clipboard != null)
        {
            string text = await ClipboardExtensions.TryGetTextAsync(clipboard: Clipboard);
            _ = _viewModel?.PasteCoordinates(clipboardText: text);
        }
    }

    /// <summary>The selection of the file list changed: the view model needs all selected files (Remove geo data acts on them).</summary>
    private void OnFilesSelectionChanged(object sender,
                                         SelectionChangedEventArgs e)
    {
        if (sender is ListBox list && _viewModel != null)
        {
            _viewModel.SetSelectedIndices(indices: list.Selection.SelectedIndexes);
        }
    }

    private void OnSexagesimalLostFocus(object sender,
                                        RoutedEventArgs e)
    {
        (sender as Control)?.DataContext.AsField()?.CommitSexagesimal();
    }

    private void OnSexagesimalKeyDown(object sender,
                                      KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            (sender as Control)?.DataContext.AsField()?.CommitSexagesimal();
        }
    }
}

file static class EditFieldContext
{
    internal static EditFieldViewModel AsField(this object context)
    {
        return context as EditFieldViewModel;
    }
}
