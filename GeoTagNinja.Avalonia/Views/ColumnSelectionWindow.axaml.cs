using Avalonia.Controls;
using Avalonia.Interactivity;
using GeoTagNinja.Helpers.UI;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The "choose columns" dialog: a tick per column of the file list. <see cref="Result" /> holds the chosen visibility
///     of every column after OK, and stays null after Cancel. The texts are the WinForms dialog's localised ones.
/// </summary>
public partial class ColumnSelectionWindow : Window
{
    private readonly List<(string Key, CheckBox Box)> _boxes = [];
    private bool _settingAll;

    public ColumnSelectionWindow()
    {
        InitializeComponent();
    }

    /// <param name="entries">Each column's key, caption and whether it is shown now, in display order.</param>
    internal ColumnSelectionWindow(IReadOnlyList<(string Key, string Caption, bool Visible)> entries) : this()
    {
        Title = Text(name: "lbl_SelectColsTitle", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
        TitleText.Text = Title;
        AllBox.Content = Text(name: "ckb_DeSelectAll", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox);
        OkButton.Content = Text(name: "btn_OK", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
        CancelButton.Content = Text(name: "btn_Cancel", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
        foreach ((string key, string caption, bool visible) in entries)
        {
            CheckBox box = new() { Content = caption.Replace(oldValue: "_", newValue: "__"), IsChecked = visible };
            _boxes.Add(item: (key, box));
            ColumnList.Children.Add(item: box);
        }
    }

    /// <summary>The chosen visibility per column key (in the order shown), or null when the dialog was cancelled.</summary>
    internal IReadOnlyList<(string Key, bool Visible)> Result { get; private set; }

    private static string Text(string name,
                               HelperControlAndMessageBoxHandling.FakeControlTypes type)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: name, fakeControlType: type);
        return text.Replace(oldValue: "&&", newValue: "&").Replace(oldValue: "&", newValue: string.Empty);
    }

    private void OnAllChanged(object sender,
                              RoutedEventArgs e)
    {
        if (_settingAll)
        {
            return;
        }

        _settingAll = true;
        foreach ((string _, CheckBox box) in _boxes)
        {
            box.IsChecked = AllBox.IsChecked == true;
        }

        _settingAll = false;
    }

    private void OnOkClick(object sender,
                           RoutedEventArgs e)
    {
        Result = _boxes.Select(selector: entry => (entry.Key, entry.Box.IsChecked == true)).ToList();
        Close();
    }

    private void OnCancelClick(object sender,
                               RoutedEventArgs e)
    {
        Close();
    }
}
