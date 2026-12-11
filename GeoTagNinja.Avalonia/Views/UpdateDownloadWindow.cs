using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using GeoTagNinja.Helpers.Update;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     "Downloading the update": a progress bar and Cancel while <see cref="AppUpdater.DownloadAsync" /> runs. The
///     window closes itself when the download is done (or has failed, after saying so).
/// </summary>
public sealed class UpdateDownloadWindow : Window
{
    private readonly CancellationTokenSource _cancel = new();
    private readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 100, IsIndeterminate = true };

    private UpdateDownloadWindow()
    {
        Title = "GeoTagNinja - Updating";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Button cancel = new() { Content = "Cancel", MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right };
        cancel.Click += (_,
                         _) => _cancel.Cancel();
        Closing += (_,
                    _) => _cancel.Cancel();
        Content = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(uniformLength: 20),
            Children = { new TextBlock { Text = "Downloading the new version..." }, _bar, cancel }
        };
    }

    /// <summary>
    ///     Downloads the installer behind a progress window. Null when cancelled or when it failed (the user has been
    ///     told in that case).
    /// </summary>
    internal static async Task<string> RunAsync(Window owner,
                                                UpdateOffer offer)
    {
        UpdateDownloadWindow window = new();
        string path = null;
        Exception error = null;
        window.Opened += async (_,
                                _) =>
        {
            Progress<double> progress = new(handler: fraction =>
            {
                window._bar.IsIndeterminate = false;
                window._bar.Value = fraction * 100;
            });
            try
            {
                path = await AppUpdater.DownloadAsync(offer: offer, progress: progress, cancellationToken: window._cancel.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                error = ex;
            }

            window.Close();
        };
        await window.ShowDialog(owner: owner);

        if (error != null)
        {
            await MessageBoxWindow.ShowAsync(owner: owner,
                message: $"The update could not be downloaded: {error.Message}", caption: "GeoTagNinja",
                buttons: GeoTagNinja.Helpers.UI.UiMessageButtons.OK);
        }

        return path;
    }
}
