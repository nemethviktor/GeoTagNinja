using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using GeoTagNinja.Services;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GeoTagNinja.Views;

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
                             UiMessageButtons buttons,
                             string checkBoxText = null,
                             UiMessageIcon icon = UiMessageIcon.None) : this()
    {
        // WinForms boxes showed the kind of message as their title when the caller gave none.
        Title = string.IsNullOrWhiteSpace(value: caption) ? DefaultCaption(icon: icon) : caption;
        MessageText.Text = message;
        IconHost.Content = BuildIcon(icon: icon);
        IconHost.IsVisible = IconHost.Content != null;
        if (checkBoxText != null)
        {
            RememberBox.Content = checkBoxText;
            RememberBox.IsVisible = true;
        }

        List<(string Label, UiDialogResult Result)> set = [.. ButtonsFor(buttons: buttons)];
        IReadOnlyList<ButtonAccessKeys.Assignment> keys = ButtonAccessKeys.Assign(labels: set.ConvertAll(converter: b => b.Label));
        for (int i = 0; i < set.Count; i++)
        {
            UiDialogResult result = set[index: i].Result;
            Button button = new()
            {
                Content = keys[index: i].Text,
                MinWidth = 80,
                HorizontalContentAlignment = global::Avalonia.Layout.HorizontalAlignment.Center,
                // Enter presses the first button; Esc presses Cancel, or the only button of an OK box (a Yes/No box has no Esc).
                IsDefault = i == 0,
                IsCancel = result == UiDialogResult.Cancel || (set.Count == 1 && result == UiDialogResult.OK)
            };
            Avalonia.Automation.AutomationProperties.SetName(element: button, value: set[index: i].Label);
            button.Click += (_,
                             _) =>
            {
                _result = result;
                Close();
            };
            ButtonRow.Children.Add(item: button);
            if (keys[index: i].Key is char key)
            {
                _keys[key: key] = button;
            }

            // A caption without a key of its own (Japanese, Arabic...) still answers to the English Y / N.
            else if (result == UiDialogResult.Yes && !_keys.ContainsKey(key: 'y'))
            {
                _keys['y'] = button;
            }
            else if (result == UiDialogResult.No && !_keys.ContainsKey(key: 'n'))
            {
                _keys['n'] = button;
            }
        }
    }

    /// <summary>The button each access key presses (lower case): a Windows message box takes the bare letter, without Alt.</summary>
    private readonly Dictionary<char, Button> _keys = [];

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e: e);
        if (!e.Handled && e.KeyModifiers == KeyModifiers.None && !string.IsNullOrEmpty(value: e.KeySymbol) && e.KeySymbol.Length == 1
            && _keys.TryGetValue(key: char.ToLowerInvariant(c: e.KeySymbol[index: 0]), value: out Button button))
        {
            e.Handled = true;
            button.RaiseEvent(e: new RoutedEventArgs(routedEvent: Button.ClickEvent));
        }
    }

    /// <summary>
    ///     Shows the box modally over <paramref name="owner" /> (or on its own when there is no window yet) and returns
    ///     the button chosen. Must be called on the UI thread.
    /// </summary>
    internal static async Task<UiDialogResult> ShowAsync(Window owner,
                                                         string message,
                                                         string caption,
                                                         UiMessageButtons buttons,
                                                         UiMessageIcon icon = UiMessageIcon.None)
    {
        MessageBoxWindow box = new(message: message, caption: caption, buttons: buttons, icon: icon);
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
    ///     Like <see cref="ShowAsync" /> with a check box under the message (WinForms' "Don't ask again"): returns the
    ///     button chosen and whether the box was ticked. Must be called on the UI thread.
    /// </summary>
    internal static async Task<(UiDialogResult Result, bool Checked)> ShowWithCheckBoxAsync(Window owner,
                                                                                            string message,
                                                                                            string caption,
                                                                                            UiMessageButtons buttons,
                                                                                            string checkBoxText,
                                                                                            UiMessageIcon icon = UiMessageIcon.None)
    {
        MessageBoxWindow box = new(message: message, caption: caption, buttons: buttons, checkBoxText: checkBoxText, icon: icon);
        await box.ShowDialog(owner: owner);
        return (box._result, box.RememberBox.IsChecked == true);
    }

    /// <summary>The localised title for a box without one: the kind of message (Question, Information, Warning, Error); empty for none.</summary>
    private static string DefaultCaption(UiMessageIcon icon)
    {
        HelperControlAndMessageBoxHandling.MessageBoxCaption? kind = icon switch
        {
            UiMessageIcon.Error => HelperControlAndMessageBoxHandling.MessageBoxCaption.Error,
            UiMessageIcon.Question => HelperControlAndMessageBoxHandling.MessageBoxCaption.Question,
            UiMessageIcon.Warning => HelperControlAndMessageBoxHandling.MessageBoxCaption.Warning,
            UiMessageIcon.Information => HelperControlAndMessageBoxHandling.MessageBoxCaption.Information,
            _ => null
        };
        return kind == null
            ? string.Empty
            : HelperControlAndMessageBoxHandling.ReturnControlText(controlName: kind.Value.ToString(),
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBoxCaption);
    }

    private static readonly IBrush White = Brushes.White;

    /// <summary>
    ///     The round "i", "?" or "x" and the triangular "!" that Windows message boxes have, drawn from shapes on a 16 x 16
    ///     canvas (so they stay sharp at any scale), or null for no icon.
    /// </summary>
    private static Control BuildIcon(UiMessageIcon icon)
    {
        if (icon == UiMessageIcon.None)
        {
            return null;
        }

        Canvas canvas = new() { Width = 16, Height = 16 };
        IBrush colour = new SolidColorBrush(color: icon switch
        {
            UiMessageIcon.Error => Color.Parse(s: "#D13438"),
            UiMessageIcon.Warning => Color.Parse(s: "#E8A200"),
            _ => Color.Parse(s: "#0F6CBD")
        });

        if (icon == UiMessageIcon.Warning)
        {
            canvas.Children.Add(item: new Polygon
            {
                Points = [new Point(x: 8, y: 1.6), new Point(x: 14.6, y: 13.8), new Point(x: 1.4, y: 13.8)],
                Fill = colour, Stroke = colour, StrokeThickness = 1.4, StrokeJoin = PenLineJoin.Round
            });
            canvas.Children.Add(item: Stroke(data: "M8 6 L8 9.6"));
            canvas.Children.Add(item: Dot(x: 8, y: 11.7));
        }
        else
        {
            canvas.Children.Add(item: new Ellipse { Width = 14, Height = 14, Fill = colour, [Canvas.LeftProperty] = 1d, [Canvas.TopProperty] = 1d });
            switch (icon)
            {
                case UiMessageIcon.Error:
                    canvas.Children.Add(item: Stroke(data: "M5.6 5.6 L10.4 10.4 M10.4 5.6 L5.6 10.4"));
                    break;
                case UiMessageIcon.Question:
                    canvas.Children.Add(item: Stroke(data: "M6.1 6.3 C6.1 5 7 4.3 8 4.3 C9 4.3 9.9 5 9.9 6.1 C9.9 7.4 8 7.5 8 9.1"));
                    canvas.Children.Add(item: Dot(x: 8, y: 11.4));
                    break;
                default: // information
                    canvas.Children.Add(item: Dot(x: 8, y: 5.1));
                    canvas.Children.Add(item: Stroke(data: "M8 7.3 L8 11.4"));
                    break;
            }
        }

        return new Viewbox { Child = canvas, Stretch = Stretch.Uniform };
    }

    private static Path Stroke(string data) => new()
    {
        Data = Geometry.Parse(s: data), Stroke = White, StrokeThickness = 1.5,
        StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round
    };

    private static Ellipse Dot(double x,
                               double y) => new()
    {
        Width = 1.8, Height = 1.8, Fill = White, [Canvas.LeftProperty] = x - 0.9, [Canvas.TopProperty] = y - 0.9
    };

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
