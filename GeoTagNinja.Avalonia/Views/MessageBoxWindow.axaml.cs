using Avalonia.Controls;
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

    /// <summary>
    ///     The captions and results of the buttons of each button set. The captions are English for now: they move to
    ///     the shared resource strings with the localisation phase.
    /// </summary>
    private static IEnumerable<(string Label, UiDialogResult Result)> ButtonsFor(UiMessageButtons buttons)
    {
        return buttons switch
        {
            UiMessageButtons.OKCancel => [("OK", UiDialogResult.OK), ("Cancel", UiDialogResult.Cancel)],
            UiMessageButtons.YesNo => [("Yes", UiDialogResult.Yes), ("No", UiDialogResult.No)],
            UiMessageButtons.YesNoCancel =>
                [("Yes", UiDialogResult.Yes), ("No", UiDialogResult.No), ("Cancel", UiDialogResult.Cancel)],
            UiMessageButtons.RetryCancel => [("Retry", UiDialogResult.Retry), ("Cancel", UiDialogResult.Cancel)],
            UiMessageButtons.AbortRetryIgnore =>
                [("Abort", UiDialogResult.Abort), ("Retry", UiDialogResult.Retry), ("Ignore", UiDialogResult.Ignore)],
            _ => [("OK", UiDialogResult.OK)]
        };
    }
}
