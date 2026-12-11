using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GeoTagNinja.ViewModels;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace GeoTagNinja.Views;

/// <summary>
///     The About box: the description, version and build date, rights, author and the links the WinForms About box had.
///     The build number is what the update check compares, so it is shown as the WinForms one was.
/// </summary>
public sealed class AboutWindow : Window
{
    private AboutWindow()
    {
        Assembly entry = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        Version version = entry.GetName().Version ?? new Version(major: 0, minor: 0);

        Title = $"GeoTagNinja - {MainViewModel.Status(key: "tmi_Help_About", fallback: "About")}";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        StackPanel content = new() { Margin = new Thickness(uniformLength: 22), Spacing = 6, Width = 460 };
        content.Children.Add(item: new TextBlock { Text = "GeoTagNinja", FontSize = 24, FontWeight = global::Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(item: new TextBlock
        {
            Text = Attribute<AssemblyDescriptionAttribute>(assembly: entry)?.Description ?? "",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 10)
        });

        string build = version.Build.ToString(provider: CultureInfo.InvariantCulture);
        string builtOn = BuildDate(version: version);
        content.Children.Add(item: Line(text: $"{MainViewModel.Status(key: "lbl_About_VersionBuild", fallback: "Version/Build:")} {version.Major}.{version.Minor}  /  {build}{builtOn}"));
        content.Children.Add(item: Line(text: $"{MainViewModel.Status(key: "lbl_About_Rights", fallback: "Rights:")} {Attribute<AssemblyCopyrightAttribute>(assembly: entry)?.Copyright}"));
        content.Children.Add(item: Line(text: $"{MainViewModel.Status(key: "lbl_About_WrittenBy", fallback: "Written by:")} {Attribute<AssemblyCompanyAttribute>(assembly: entry)?.Company}"));
        content.Children.Add(item: Link(label: "PayPal:", url: "https://paypal.me/NemethV"));
        content.Children.Add(item: Link(label: "GitHub:", url: "https://github.com/nemethviktor/GeoTagNinja"));
        content.Children.Add(item: Line(text: $"{MainViewModel.Status(key: "lbl_About_ExifToolVersion", fallback: "ExifTool version:")} {HelperVariables.CurrentExifToolVersionLocal.ToString(provider: CultureInfo.InvariantCulture)}"));

        Button ok = new()
        {
            Content = EditFieldViewModel.LocalisedOr(controlName: "Generic_OK", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic, fallback: "OK"),
            MinWidth = 80,
            IsDefault = true,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(left: 0, top: 14, right: 0, bottom: 0)
        };
        ok.Click += (_,
                     _) => Close();
        content.Children.Add(item: ok);

        // The alien bunny, as in the WinForms About box: picture on the left, text on the right.
        Image logo = new()
        {
            Height = 240,
            Margin = new Thickness(left: 22, top: 22, right: 0, bottom: 0),
            VerticalAlignment = VerticalAlignment.Top,
            Stretch = global::Avalonia.Media.Stretch.Uniform
        };
        using (System.IO.Stream stream = AssetLoader.Open(uri: new Uri(uriString: "avares://GeoTagNinja/Assets/AboutLogo.png")))
        {
            logo.Source = new Bitmap(stream: stream);
        }

        StackPanel row = new() { Orientation = Orientation.Horizontal };
        row.Children.Add(item: logo);
        row.Children.Add(item: content);
        Content = row;
    }

    /// <summary>Shows the About box over the window.</summary>
    internal static void ShowOver(Window owner)
    {
        AboutWindow window = new();
        window.ShowDialog(owner: owner).ConfigureAwait(continueOnCapturedContext: false);
    }

    private static TAttribute Attribute<TAttribute>(Assembly assembly)
        where TAttribute : Attribute
    {
        return assembly.GetCustomAttribute<TAttribute>();
    }

    private static TextBlock Line(string text)
    {
        return new TextBlock { Text = text, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
    }

    private static Control Link(string label,
                                string url)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
        row.Children.Add(item: new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(item: new HyperlinkButton { Content = url, NavigateUri = new Uri(uriString: url), Padding = new Thickness(uniformLength: 0) });
        return row;
    }

    /// <summary>
    ///     The build date the assembly version encodes (build = days since 1 January 2000, revision = half the seconds since
    ///     midnight) as " [yyyyMMdd:HHmm]"; empty for a version that is not stamped that way.
    /// </summary>
    internal static string BuildDate(Version version)
    {
        if (version.Build < 1000 || version.Revision < 0)
        {
            return "";
        }

        DateTime built = new DateTime(year: 2000, month: 1, day: 1).AddDays(value: version.Build).AddSeconds(value: 2d * version.Revision);
        return $" [{built:yyyyMMdd:HHmm}]";
    }
}
