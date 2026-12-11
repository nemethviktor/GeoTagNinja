using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using GeoTagNinja.Avalonia.Controls;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.Help;
using System.Linq;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The Help (<c>F1</c>): a list of topics on the left and the selected one on the right. The text is
///     <c>help.md</c> in Core (the same one the WinForms Help shows), drawn by <see cref="MarkdownBlock" />, so it follows the
///     theme and the text size and needs no web view. Only one Help window exists; asking again brings it to the front,
///     on the requested topic.
/// </summary>
public sealed class HelpWindow : Window
{
    private static HelpWindow _instance;

    private readonly ListBox _topicList = new();
    private readonly TextBlock _heading = new() { FontSize = 22, FontWeight = global::Avalonia.Media.FontWeight.SemiBold, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
    private readonly MarkdownBlock _body = new();

    private HelpWindow()
    {
        Title = $"GeoTagNinja - {MainViewModel.Status(key: "tmi_Help", fallback: "Help")}";
        Width = 960;
        Height = 640;
        MinWidth = 560;
        MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        _topicList.ItemsSource = HelpContent.Topics;
        _topicList.ItemTemplate = new FuncDataTemplate<HelpTopic>(build: (topic,
                                                                         _) => new TextBlock { Text = topic.Title, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(left: 4, top: 3, right: 4, bottom: 3) });
        _topicList.SelectionChanged += (_,
                                        _) =>
        {
            if (_topicList.SelectedItem is HelpTopic topic)
            {
                _heading.Text = topic.Title;
                _body.Markdown = topic.Body;
            }
        };

        StackPanel text = new() { Spacing = 10, Margin = new Thickness(left: 20, top: 16, right: 20, bottom: 16) };
        text.Children.Add(item: _heading);
        text.Children.Add(item: _body);
        ScrollViewer reader = new() { Content = text, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        Grid layout = new() { ColumnDefinitions = ColumnDefinitions.Parse(s: "230,*") };
        Grid.SetColumn(element: reader, value: 1);
        layout.Children.Add(item: _topicList);
        layout.Children.Add(item: reader);
        Content = layout;

        // F1 inside the Help would only reopen it; Escape closes it.
        KeyDown += (_,
                    e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.F1)
            {
                e.Handled = true;
            }
        };
        Closed += (_,
                   _) => _instance = null;
    }

    /// <summary>Opens the Help (or brings the open one forward) on the topic, falling back to the first topic.</summary>
    /// <param name="owner">The window it opens over.</param>
    /// <param name="topicId">A topic id from <c>help.md</c>; <see cref="HelpContent.DefaultTopicId" /> opens the start page.</param>
    internal static void ShowOrActivate(Window owner,
                                        string topicId)
    {
        HelpTopic topic = HelpContent.Find(id: topicId);
        if (_instance == null)
        {
            _instance = new HelpWindow();
            _instance.SelectTopic(topic: topic);
            _instance.Show(owner: owner);
            return;
        }

        _instance.SelectTopic(topic: topic);
        if (_instance.WindowState == WindowState.Minimized)
        {
            _instance.WindowState = WindowState.Normal;
        }

        _instance.Activate();
    }

    /// <summary>Makes <c>F1</c> in a dialog open the Help at the topic that explains it.</summary>
    internal static void Attach(Window window,
                                string topicId)
    {
        window.KeyDown += (_,
                           e) =>
        {
            if (e.Key == Key.F1)
            {
                e.Handled = true;
                ShowOrActivate(owner: window, topicId: topicId);
            }
        };
    }

    private void SelectTopic(HelpTopic topic)
    {
        _topicList.SelectedItem = HelpContent.Topics.FirstOrDefault(predicate: candidate => candidate.Id == topic?.Id) ?? HelpContent.Topics.FirstOrDefault();
    }
}
