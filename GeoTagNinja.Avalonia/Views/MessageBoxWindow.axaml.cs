using Avalonia.Controls;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The Avalonia counterpart of a WinForms <c>MessageBox</c>: a message with a title and a set of buttons, closed
///     with the button's <see cref="UiDialogResult" />. (Avalonia ships no message box of its own.)
/// </summary>
public partial class MessageBoxWindow : Window
{
    /// <summary>What the user picked; <see cref="UiDialogResult.None" /> when the window was closed with the X.</summary>
    private UiDialogResult _result = UiDialogResult.None;

    /// <summary>Only for the designer and the XAML loader.</summary>
    public MessageBoxWindow()
    {
        InitializeComponent();
    }

    private MessageBoxWindow(string message,
                             string caption,
                             UiMessageButtons buttons) : this()
    {
        Title = caption;
        MessageText.Text = message;
        foreach ((string label, UiDialogResult result) in ButtonsFor(buttons: buttons))
        {
            Button button = new() { Content = label, MinWidth = 80, HorizontalContentAlignment = global::Avalonia.Layout.HorizontalAlignment.Center };
            button.Click += (_,
                             _) =>
            {
                _result = result;
                Close();
            };
            ButtonRow.Children.Add(item: button);
        }
    }

    /// <summary>
    ///     Shows the box modally over <paramref name="owner" /> (or on its own when there is no window yet) and returns
    ///     the button chosen. Must be called on the UI thread.
    /// </summary>
    internal static async Task<UiDialogResult> ShowAsync(Window owner,
                                                         string message,
                                                         string caption,
                                                         UiMessageButtons buttons)
    {
        MessageBoxWindow box = new(message: message, caption: caption, buttons: buttons);
        if (owner != null)
        {
            await box.ShowDialog(owner: owner);
        }
        else
        {
            TaskCompletionSource closed = new();
            box.Closed += (_,
                           _) => closed.TrySetResult();
            box.Show();
            await closed.Task;
        }

        return box._result;
    }

    /// <summary>The localised caption of a generic button (OK, Cancel, Yes, No); English only if the key is missing.</summary>
    private static string Generic(string key,
                                  string fallback)
    {
        string text = Mnemonics.Strip(caption: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key,
            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic));
        return string.IsNullOrWhiteSpace(value: text) || string.Equals(a: text, b: key, comparisonType: StringComparison.Ordinal)
            ? fallback
            : text;
    }

    /// <summary>
    ///     The captions and results of the buttons of each button set. OK, Cancel, Yes and No are localised; Retry, Abort
    ///     and Ignore have no translated captions yet and nothing asks for them.
    /// </summary>
    private static IEnumerable<(string Label, UiDialogResult Result)> ButtonsFor(UiMessageButtons buttons)
    {
        string ok = Generic(key: "Generic_OK", fallback: "OK");
        string cancel = Generic(key: "Generic_Cancel", fallback: "Cancel");
        string yes = Generic(key: "Generic_Yes", fallback: "Yes");
        string no = Generic(key: "Generic_No", fallback: "No");
        string retry = Generic(key: "Generic_Retry", fallback: "Retry");
        return buttons switch
        {
            UiMessageButtons.OKCancel => [(ok, UiDialogResult.OK), (cancel, UiDialogResult.Cancel)],
            UiMessageButtons.YesNo => [(yes, UiDialogResult.Yes), (no, UiDialogResult.No)],
            UiMessageButtons.YesNoCancel => [(yes, UiDialogResult.Yes), (no, UiDialogResult.No), (cancel, UiDialogResult.Cancel)],
            UiMessageButtons.RetryCancel => [(retry, UiDialogResult.Retry), (cancel, UiDialogResult.Cancel)],
            UiMessageButtons.AbortRetryIgnore =>
                [(Generic(key: "Generic_Abort", fallback: "Abort"), UiDialogResult.Abort), (retry, UiDialogResult.Retry), (Generic(key: "Generic_Ignore", fallback: "Ignore"), UiDialogResult.Ignore)],
            _ => [(ok, UiDialogResult.OK)]
        };
    }
}
