using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The splash screen shown while the start-up steps run (the WinForms app has one too): the logo with a progress bar
///     under it. It stays up for at least <see cref="MinimumVisible" /> once shown, "so that things don't look totally
///     stupid" when start-up finishes in a blink. Code-only: there is nothing here worth a XAML file.
/// </summary>
internal sealed class SplashWindow : Window
{
    private static readonly TimeSpan MinimumVisible = TimeSpan.FromMilliseconds(value: 1200);
    private readonly ProgressBar _progress;
    private readonly Stopwatch _shownFor = new();

    internal SplashWindow()
    {
        Width = 308;
        Height = 450;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.BorderOnly;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Title = "GeoTagNinja";
        Background = Brushes.Black;

        _progress = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Height = 8,
            Margin = new Thickness(left: 12, top: 0, right: 12, bottom: 12),
            VerticalAlignment = VerticalAlignment.Bottom
        };

        Grid root = new();
        try
        {
            using System.IO.Stream stream = AssetLoader.Open(uri: new Uri(uriString: "avares://GeoTagNinja.Avalonia/Assets/Splash.png"));
            root.Children.Add(item: new Image { Source = new Bitmap(stream: stream), Stretch = Stretch.Uniform });
        }
        catch (Exception)
        {
            // No picture is no reason not to start: the progress bar alone will do.
        }

        root.Children.Add(item: _progress);
        Content = root;
        Opened += (_,
                   _) => _shownFor.Start();
    }

    /// <summary>Moves the bar to a percentage; safe to call from any thread.</summary>
    internal void SetProgress(int percent)
    {
        Dispatcher.UIThread.Post(action: () => _progress.Value = Math.Clamp(value: percent, min: 0, max: 100));
    }

    /// <summary>Waits out the rest of the minimum time the splash is to stay up.</summary>
    internal async Task WaitMinimumAsync()
    {
        TimeSpan remaining = MinimumVisible - _shownFor.Elapsed;
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(delay: remaining);
        }

        _progress.Value = 100;
    }
}
