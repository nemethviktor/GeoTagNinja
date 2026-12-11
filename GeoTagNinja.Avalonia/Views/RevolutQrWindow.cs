using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.UI;
using System;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>The QR code to donate through Revolut (the Help menu's Donate > Revolut), the same picture the WinForms box shows.</summary>
public sealed class RevolutQrWindow : Window
{
    private RevolutQrWindow()
    {
        Title = "Revolut";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        StackPanel content = new() { Margin = new Thickness(uniformLength: 18), Spacing = 12 };
        using (System.IO.Stream stream = AssetLoader.Open(uri: new Uri(uriString: "avares://GeoTagNinja.Avalonia/Assets/RevolutQR.png")))
        {
            content.Children.Add(item: new Image { Source = new Bitmap(stream: stream), Width = 360, Height = 360, Stretch = global::Avalonia.Media.Stretch.Uniform });
        }

        Button ok = new()
        {
            Content = EditFieldViewModel.LocalisedOr(controlName: "Generic_OK", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic, fallback: "OK"),
            MinWidth = 80,
            IsDefault = true,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        ok.Click += (_,
                     _) => Close();
        content.Children.Add(item: ok);
        Content = content;
    }

    /// <summary>Shows the QR code over the window.</summary>
    internal static void ShowOver(Window owner)
    {
        RevolutQrWindow window = new();
        window.ShowDialog(owner: owner).ConfigureAwait(continueOnCapturedContext: false);
    }
}
