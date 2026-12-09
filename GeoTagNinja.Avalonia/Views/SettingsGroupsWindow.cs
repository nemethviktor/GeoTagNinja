using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The small "what to export / import" dialog of the Settings window: one tick box per group of settings
///     (<see cref="SettingsImportExportOptions" />) under the question, with OK and Cancel. Code-only, like
///     <see cref="PromptWindow" />. Replaces WinForms' <c>DialogWithOrWithoutCheckBox</c>.
/// </summary>
internal sealed class SettingsGroupsWindow : Window
{
    private readonly List<(CheckBox Box, string Name)> _boxes = [];
    private List<string> _result;

    private SettingsGroupsWindow(string question)
    {
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: HelperControlAndMessageBoxHandling.MessageBoxCaption.Question.ToString(), fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBoxCaption);

        StackPanel boxes = new() { Spacing = 4 };
        foreach (string name in Enum.GetNames(enumType: typeof(SettingsImportExportOptions)))
        {
            CheckBox box = new()
            {
                IsChecked = true,
                Content = EditFieldViewModelCaption(key: $"ckb_ImportExport_{name}", fallback: name)
            };
            _boxes.Add(item: (box, name));
            boxes.Children.Add(item: box);
        }

        Button ok = new() { Content = EditFieldViewModelCaption(key: "Generic_OK", fallback: "OK"), MinWidth = 80, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button cancel = new() { Content = EditFieldViewModelCaption(key: "Generic_Cancel", fallback: "Cancel"), MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_,
                     _) =>
        {
            _result = _boxes.Where(predicate: b => b.Box.IsChecked == true).Select(selector: b => b.Name).ToList();
            Close();
        };
        cancel.Click += (_,
                         _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(uniformLength: 12),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = question, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                boxes,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { ok, cancel } }
            }
        };
    }

    private static string EditFieldViewModelCaption(string key,
                                                    string fallback)
    {
        return ViewModels.EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox, fallback: fallback);
    }

    /// <summary>Asks which groups; null if cancelled or none is ticked.</summary>
    internal static async Task<List<string>> AskAsync(Window owner,
                                                      string question)
    {
        SettingsGroupsWindow window = new(question: question);
        await window.ShowDialog(owner: owner);
        return window._result is { Count: > 0 } ? window._result : null;
    }
}
