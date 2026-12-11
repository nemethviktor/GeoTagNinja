using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;
using System.ComponentModel;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The Manage Favourites dialog (see <see cref="FavouritesViewModel" />): closes with true on OK. Closing any other
///     way (Cancel, the window's X) asks first when something would be lost.
/// </summary>
public partial class ManageFavouritesWindow : Window
{
    private readonly FavouritesViewModel _viewModel;
    private bool _closingConfirmed;

    public ManageFavouritesWindow()
    {
        InitializeComponent();
        HelpWindow.Attach(window: this, topicId: "favourites");
    }

    internal ManageFavouritesWindow(FavouritesViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.NameFocusRequested += (_,
                                         _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        if (_viewModel.TryCommit())
        {
            _closingConfirmed = true;
            Close(true);
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close(false);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closingConfirmed || _viewModel == null || !_viewModel.HasUnsavedChanges)
        {
            return;
        }

        // ask synchronously (a nested message loop), so the close can be cancelled right here.
        if (UiServices.ShowMessageBoxWithResult(message: FavouritesViewModel.DiscardQuestion, buttons: UiMessageButtons.YesNo,
                icon: UiMessageIcon.Question) != UiDialogResult.Yes)
        {
            e.Cancel = true;
        }
    }

    private void OnKeywordKeyDown(object sender,
                                  KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _viewModel.AddKeywordCommand.Execute(parameter: null);
        }
    }

    private void OnKeywordListKeyDown(object sender,
                                      KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            _viewModel.RemoveKeywordCommand.Execute(parameter: null);
        }
    }
}
