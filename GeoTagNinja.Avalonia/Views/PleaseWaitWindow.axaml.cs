using Avalonia.Controls;
using Avalonia.Interactivity;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;
using System.ComponentModel;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The "please wait while the folder loads" box. It follows <see cref="MainViewModel" />: the wording changes with
///     the stage (scanning, parsing), the status line shows the file being scanned, and Cancel stops the scan (files
///     found so far are still read). The texts are the WinForms box's localised ones.
/// </summary>
public partial class PleaseWaitWindow : Window
{
    private readonly MainViewModel _viewModel;

    public PleaseWaitWindow()
    {
        InitializeComponent();
    }

    internal PleaseWaitWindow(MainViewModel viewModel) : this()
    {
        _viewModel = viewModel;
        Title = Text(name: "frm_FrmPleaseWaitBox", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Undefined);
        CancelButton.Content = Text(name: "btn_Cancel", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
        HintText.Text = Text(name: "lbl_PressCancelToStop", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
        viewModel.PropertyChanged += OnViewModelChanged;
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelChanged;
        Refresh();
    }

    private static string Text(string name,
                               HelperControlAndMessageBoxHandling.FakeControlTypes type)
    {
        // WinForms texts write a literal "&" as "&&" (its mnemonic escape); Avalonia shows it as is.
        return HelperControlAndMessageBoxHandling.ReturnControlText(controlName: name, fakeControlType: type).Replace(oldValue: "&&", newValue: "&");
    }

    private void OnViewModelChanged(object sender,
                                    PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.StatusText) or nameof(MainViewModel.IsParsing) or nameof(MainViewModel.CancelRequested))
        {
            Refresh();
        }
    }

    /// <summary>Shows the wording of the current stage and the latest progress text; after Cancel, the "stopped" note.</summary>
    private void Refresh()
    {
        MessageText.Text = _viewModel.IsParsing
            ? Text(name: "lbl_ParsingFolders", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label)
            : Text(name: "frm_FrmPleaseWaitBox", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Undefined);
        ProgressText.Text = _viewModel.StatusText;
        if (_viewModel.CancelRequested)
        {
            HintText.Text = Text(name: "lbl_CancelPressed", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
            CancelButton.IsEnabled = false;
        }
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        _viewModel.CancelLoad();
    }
}
