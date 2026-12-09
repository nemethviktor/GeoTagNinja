using Avalonia.Controls;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>The template dialog (see <see cref="EditTemplateViewModel" />): closes with true on OK, false otherwise.</summary>
public partial class EditTemplateWindow : Window
{
    private readonly EditTemplateViewModel _viewModel;

    public EditTemplateWindow()
    {
        InitializeComponent();
    }

    internal EditTemplateWindow(EditTemplateViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void OnOkClick(object sender,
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
}
