using Avalonia.Controls;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>The Paste What dialog (see <see cref="PasteWhatViewModel" />): closes with true on OK when something is ticked.</summary>
public partial class PasteWhatWindow : Window
{
    private readonly PasteWhatViewModel _viewModel;

    public PasteWhatWindow()
    {
        InitializeComponent();
    }

    internal PasteWhatWindow(PasteWhatViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        Title = EditFieldViewModel.LocalisedOr(controlName: "FrmPasteWhat", type: GeoTagNinja.Helpers.UI.HelperControlAndMessageBoxHandling.FakeControlTypes.Form, fallback: "Paste What");
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        if (_viewModel.AnyTicked)
        {
            _viewModel.Remember();
            Close(true);
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close(false);
    }
}
