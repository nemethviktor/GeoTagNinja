using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System;
using System.Linq;
using MdInline = Markdig.Syntax.Inlines.Inline;

namespace GeoTagNinja.Avalonia.Controls;

/// <summary>
///     Shows a short piece of Markdown (the explanatory texts of the Settings tabs and, later, the Help): paragraphs,
///     headings, bullet and numbered lists, **bold**, *italic*, `code`, and links. It parses with Markdig (which Core
///     already uses for the Help) and builds ordinary Avalonia controls, so it follows the theme and the text size and
///     needs no extra package. Links are <see cref="HyperlinkButton" />s inside the text (they open in the browser).
///     Not a full renderer: tables, images and raw HTML are ignored.
/// </summary>
public sealed class MarkdownBlock : StackPanel
{
    /// <summary>The Markdown text to show.</summary>
    public static readonly StyledProperty<string> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownBlock, string>(name: nameof(Markdown));

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAutoLinks().Build();

    static MarkdownBlock()
    {
        MarkdownProperty.Changed.AddClassHandler<MarkdownBlock>(action: (block,
                                                                         _) => block.Rebuild());
    }

    public MarkdownBlock()
    {
        Spacing = 6;
    }

    public string Markdown
    {
        get => GetValue(property: MarkdownProperty);
        set => SetValue(property: MarkdownProperty, value: value);
    }

    private void Rebuild()
    {
        Children.Clear();
        if (string.IsNullOrWhiteSpace(value: Markdown))
        {
            return;
        }

        MarkdownDocument document = Markdig.Markdown.Parse(markdown: Markdown, pipeline: Pipeline);
        foreach (Block block in document)
        {
            Control control = BuildBlock(block: block);
            if (control != null)
            {
                Children.Add(control);
            }
        }
    }

    private static Control BuildBlock(Block block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                TextBlock title = Text(inline: heading.Inline);
                // The size comes from the shared heading styles (App.axaml), so it follows the user's text size.
                title.Classes.Add(heading.Level <= 1 ? "heading" : "subheading");
                return title;
            case ParagraphBlock paragraph:
                return Text(inline: paragraph.Inline);
            case ListBlock list:
                return BuildList(list: list);
            case CodeBlock code:
                return new Border
                {
                    Background = new SolidColorBrush(color: Colors.Gray, opacity: 0.15),
                    CornerRadius = new CornerRadius(uniformRadius: 4),
                    Padding = new Thickness(uniformLength: 6),
                    Child = new SelectableTextBlock { Text = string.Join(separator: "\n", values: code.Lines.Lines.Take(count: code.Lines.Count).Select(selector: l => l.ToString())), FontFamily = new FontFamily(name: "Consolas, monospace") }
                };
            case ThematicBreakBlock:
                return new Border { Height = 1, Background = new SolidColorBrush(color: Colors.Gray, opacity: 0.4), Margin = new Thickness(left: 0, top: 4, right: 0, bottom: 4) };
            case QuoteBlock quote:
                StackPanel inner = new() { Spacing = 4 };
                foreach (Block child in quote)
                {
                    Control c = BuildBlock(block: child);
                    if (c != null)
                    {
                        inner.Children.Add(c);
                    }
                }

                return new Border { BorderBrush = new SolidColorBrush(color: Colors.Gray, opacity: 0.6), BorderThickness = new Thickness(left: 3, top: 0, right: 0, bottom: 0), Padding = new Thickness(left: 10, top: 0, right: 0, bottom: 0), Child = inner };
            default:
                return null;
        }
    }

    private static Control BuildList(ListBlock list)
    {
        StackPanel panel = new() { Spacing = 3 };
        int number = int.TryParse(s: list.OrderedStart, result: out int start) ? start : 1;
        foreach (Block item in list)
        {
            if (item is not ListItemBlock listItem)
            {
                continue;
            }

            StackPanel body = new() { Spacing = 3 };
            foreach (Block child in listItem)
            {
                Control c = BuildBlock(block: child);
                if (c != null)
                {
                    body.Children.Add(c);
                }
            }

            Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            TextBlock marker = new() { Text = list.IsOrdered ? $"{number++}." : "•", MinWidth = 22, VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(element: body, value: 1);
            row.Children.Add(marker);
            row.Children.Add(body);
            panel.Children.Add(row);
        }

        return panel;
    }

    private static TextBlock Text(ContainerInline inline)
    {
        SelectableTextBlock text = new() { TextWrapping = TextWrapping.Wrap };
        if (inline != null)
        {
            AddInlines(target: text.Inlines, container: inline, weight: FontWeight.Normal, style: FontStyle.Normal);
        }

        return text;
    }

    private static void AddInlines(InlineCollection target,
                                   ContainerInline container,
                                   FontWeight weight,
                                   FontStyle style)
    {
        foreach (MdInline inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    target.Add(new Run { Text = literal.Content.ToString(), FontWeight = weight, FontStyle = style });
                    break;
                case EmphasisInline emphasis:
                    AddInlines(target: target,
                               container: emphasis,
                               weight: emphasis.DelimiterCount >= 2 ? FontWeight.Bold : weight,
                               style: emphasis.DelimiterCount == 1 ? FontStyle.Italic : style);
                    break;
                case CodeInline code:
                    target.Add(new Run { Text = code.Content, FontFamily = new FontFamily(name: "Consolas, monospace"), Background = new SolidColorBrush(color: Colors.Gray, opacity: 0.2) });
                    break;
                case LineBreakInline lineBreak:
                    target.Add(lineBreak.IsHard ? new LineBreak() : new Run { Text = " " });
                    break;
                case AutolinkInline auto:
                    target.Add(Link(label: auto.Url, url: auto.Url));
                    break;
                case LinkInline link when !link.IsImage:
                    target.Add(Link(label: string.Concat(values: link.Select(selector: PlainText)), url: link.Url));
                    break;
                case ContainerInline nested:
                    AddInlines(target: target, container: nested, weight: weight, style: style);
                    break;
            }
        }
    }

    private static string PlainText(MdInline inline)
    {
        return inline switch
        {
            LiteralInline literal => literal.Content.ToString(),
            CodeInline code => code.Content,
            ContainerInline container => string.Concat(values: container.Select(selector: PlainText)),
            _ => ""
        };
    }

    private static InlineUIContainer Link(string label,
                                          string url)
    {
        HyperlinkButton button = new()
        {
            Content = label,
            Padding = new Thickness(uniformLength: 0),
            Margin = new Thickness(uniformLength: 0),
            VerticalAlignment = VerticalAlignment.Bottom
        };
        if (Uri.TryCreate(uriString: url, uriKind: UriKind.Absolute, result: out Uri uri))
        {
            button.NavigateUri = uri;
        }

        return new InlineUIContainer(child: button);
    }
}
