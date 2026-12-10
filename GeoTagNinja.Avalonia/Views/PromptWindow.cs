using Avalonia.Controls;
using Avalonia.Input;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     A small "type a text" box (the WinForms <c>InputBox</c> the file list's filter used): a prompt, a text box, OK and
///     Cancel. Avalonia ships none of its own.
/// </summary>
public sealed class PromptWindow : Window
{
    private readonly TextBox _input = new() { MinWidth = 280 };
    private string _result;

    private PromptWindow(string title,
                         string prompt,
                         string ok,
                         string cancel,
                         string initialText)
    {
        _input.Text = initialText ?? string.Empty;
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Button okButton = new() { Content = ok, MinWidth = 80, IsDefault = true, HorizontalContentAlignment = global::Avalonia.Layout.HorizontalAlignment.Center };
        Button cancelButton = new() { Content = cancel, MinWidth = 80, IsCancel = true, HorizontalContentAlignment = global::Avalonia.Layout.HorizontalAlignment.Center };
        okButton.Click += (_, _) =>
        {
            _result = _input.Text;
            Close();
        };
        cancelButton.Click += (_, _) => Close();

        StackPanel buttons = new() { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 8, HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right };
        buttons.Children.Add(item: okButton);
        buttons.Children.Add(item: cancelButton);
        StackPanel content = new() { Margin = new global::Avalonia.Thickness(uniformLength: 20), Spacing = 12 };
        content.Children.Add(item: new TextBlock { Text = prompt });
        content.Children.Add(item: _input);
        content.Children.Add(item: buttons);
        Content = content;
        Opened += (_, _) =>
        {
            _ = _input.Focus();
            _input.SelectAll();
        };
    }

    /// <summary>Asks for a text (optionally pre-filled and selected); returns null when the user cancelled (or closed the box).</summary>
    internal static async Task<string> AskAsync(Window owner,
                                                string title,
                                                string prompt,
                                                string ok,
                                                string cancel,
                                                string initialText = null)
    {
        PromptWindow window = new(title: title, prompt: prompt, ok: ok, cancel: cancel, initialText: initialText);
        await window.ShowDialog(owner: owner);
        return window._result;
    }
}
