using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using GeoTagNinja.Avalonia.Controls;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Helpers.Update;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The "what has changed" window, shown before an update (<c>Update now</c> / <c>Later</c>) and after one
///     (<c>Close</c> and a "don't show this again" box). One scrolling page with a heading and the notes of each
///     release (<see cref="ChangelogSection" />, drawn by <see cref="MarkdownBlock" /> so it follows the theme and
///     the text size). The captions are localised; the release notes themselves are English, as written in the changelog.
/// </summary>
public sealed class ChangelogWindow : Window
{
    private readonly CheckBox _doNotShowAgain = new()
    {
        Content = MainViewModel.Status(key: "ckb_Changelog_DoNotShowAgain", fallback: "Don't show this after updates (can be turned back on in Settings)"),
        VerticalAlignment = VerticalAlignment.Center
    };

    private UiDialogResult _result = UiDialogResult.None;

    private ChangelogWindow(bool beforeUpdate,
                            string intro,
                            IReadOnlyList<ChangelogSection> sections)
    {
        Title = beforeUpdate
            ? MainViewModel.Status(key: "lbl_Changelog_TitleUpdate", fallback: "GeoTagNinja - Update available")
            : MainViewModel.Status(key: "lbl_Changelog_TitleWhatsNew", fallback: "GeoTagNinja - What's new");
        Width = 760;
        Height = 620;
        MinWidth = 480;
        MinHeight = 320;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        StackPanel notes = new() { Spacing = 8, Margin = new Thickness(left: 20, top: 12, right: 20, bottom: 12) };
        foreach (ChangelogSection section in sections)
        {
            notes.Children.Add(item: new TextBlock
            {
                Text = section.Heading,
                FontSize = 16,
                FontWeight = global::Avalonia.Media.FontWeight.SemiBold,
                Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 0),
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
            });
            notes.Children.Add(item: new MarkdownBlock { Markdown = section.Body });
        }

        ScrollViewer scroller = new()
        {
            Content = notes,
            HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        TextBlock introText = new()
        {
            Text = intro,
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            Margin = new Thickness(left: 20, top: 16, right: 20, bottom: 4)
        };

        StackPanel buttons = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        if (beforeUpdate)
        {
            Button yes = MakeButton(caption: MainViewModel.Status(key: "btn_Changelog_UpdateNow", fallback: "Update now"), result: UiDialogResult.Yes, isDefault: true);
            buttons.Children.Add(item: yes);
            buttons.Children.Add(item: MakeButton(caption: MainViewModel.Status(key: "btn_Changelog_Later", fallback: "Later"), result: UiDialogResult.No, isDefault: false));
        }
        else
        {
            buttons.Children.Add(item: MakeButton(caption: MainViewModel.Status(key: "Generic_Close", fallback: "Close"), result: UiDialogResult.OK, isDefault: true));
        }

        DockPanel footer = new() { Margin = new Thickness(left: 20, top: 8, right: 20, bottom: 14), LastChildFill = false };
        if (!beforeUpdate)
        {
            DockPanel.SetDock(control: _doNotShowAgain, value: Dock.Left);
            footer.Children.Add(item: _doNotShowAgain);
        }

        DockPanel.SetDock(control: buttons, value: Dock.Right);
        footer.Children.Add(item: buttons);

        DockPanel layout = new();
        DockPanel.SetDock(control: introText, value: Dock.Top);
        DockPanel.SetDock(control: footer, value: Dock.Bottom);
        layout.Children.Add(item: introText);
        layout.Children.Add(item: footer);
        layout.Children.Add(item: scroller);
        Content = layout;

        KeyDown += (_,
                    e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    private Button MakeButton(string caption,
                              UiDialogResult result,
                              bool isDefault)
    {
        Button button = new() { Content = caption, MinWidth = 96, IsDefault = isDefault };
        button.Click += (_,
                         _) =>
        {
            _result = result;
            Close();
        };
        return button;
    }

    /// <summary>
    ///     Shows the window over <paramref name="owner" /> and waits. Closing it any other way (X, Escape) counts as
    ///     No before an update and as OK after one.
    /// </summary>
    internal static async Task<(UiDialogResult Result, bool DoNotShowAgain)> ShowAsync(Window owner,
                                                                                         bool beforeUpdate,
                                                                                         string intro,
                                                                                         IReadOnlyList<ChangelogSection> sections)
    {
        ChangelogWindow window = new(beforeUpdate: beforeUpdate, intro: intro, sections: sections);
        if (owner != null)
        {
            await window.ShowDialog(owner: owner);
        }
        else
        {
            window.Show();
            TaskCompletionSource closed = new();
            window.Closed += (_,
                              _) => closed.TrySetResult();
            await closed.Task;
        }

        UiDialogResult result = window._result != UiDialogResult.None
            ? window._result
            : beforeUpdate
                ? UiDialogResult.No
                : UiDialogResult.OK;
        return (result, window._doNotShowAgain.IsChecked == true);
    }
}
