using Avalonia.Controls;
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

    private async void OnGetPlaceClick(object sender,
                                       RoutedEventArgs e)
    {
        await _viewModel.GetPlaceFromWebAsync();
    }
}
