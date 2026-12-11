using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using GeoTagNinja.Avalonia.ViewModels;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     The question asked once a track import has matched positions to photos: "N positions have been found." with
///     Cancel, Review and Apply. Review makes the window bigger and shows what Apply would do as a grid (photo, where it
///     is now, where the track puts it) and, below it, what ExifTool had to say as a second grid (type, photo, message),
///     both sortable, instead of the one block of text the WinForms version showed.
/// </summary>
public sealed class TrackImportWindow : Window
{
    private readonly Control _reviewPanel;
    private readonly Button _reviewButton;
    private bool _apply;

    private TrackImportWindow(int positionCount,
                              IReadOnlyList<TrackImportRow> rows,
                              IReadOnlyList<TrackImportNote> notes)
    {
        const HelperControlAndMessageBoxHandling.FakeControlTypes generic = HelperControlAndMessageBoxHandling.FakeControlTypes.Generic;
        static string Text(string key,
                           string fallback) => EditFieldViewModel.LocalisedOr(controlName: key, type: generic, fallback: fallback);

        Title = Text(key: "Generic_ImportTrack", fallback: "Import track");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
        Background = global::Avalonia.Media.Brushes.Transparent;

        TextBlock message = new()
        {
            Text = string.Format(
                format: EditFieldViewModel.LocalisedOr(controlName: "mbx_FrmImportExportGpx_PositionsFound",
                    type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: "{0} positions have been found."),
                arg0: positionCount),
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap
        };

        Button apply = new() { Content = Text(key: "Generic_Apply", fallback: "Apply"), MinWidth = 80, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button cancel = new() { Content = Text(key: "Generic_Cancel", fallback: "Cancel"), MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        _reviewButton = new Button { Content = Text(key: "Generic_Review", fallback: "Review"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        apply.Click += (_, _) =>
        {
            _apply = true;
            Close();
        };
        cancel.Click += (_, _) => Close();
        _reviewButton.Click += (_, _) => ShowReview();

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(item: cancel);
        buttons.Children.Add(item: _reviewButton);
        buttons.Children.Add(item: apply);

        _reviewPanel = BuildReviewPanel(rows: rows, notes: notes);
        _reviewPanel.IsVisible = false;

        // The buttons sit at the bottom (docked) so they stay in place when the review grows the window.
        DockPanel root = new() { Margin = new Thickness(uniformLength: 16), LastChildFill = true };
        buttons.Margin = new Thickness(left: 0, top: 12, right: 0, bottom: 0);
        DockPanel.SetDock(control: buttons, value: Dock.Bottom);
        message.Margin = new Thickness(left: 0, top: 0, right: 0, bottom: 8);
        DockPanel.SetDock(control: message, value: Dock.Top);
        root.Children.Add(item: buttons);
        root.Children.Add(item: message);
        root.Children.Add(item: _reviewPanel);
        Content = root;
    }

    /// <summary>Makes room and shows the grids; the Review button has done its job.</summary>
    private void ShowReview()
    {
        _reviewPanel.IsVisible = true;
        _reviewButton.IsEnabled = false;
        CanResize = true;
        SizeToContent = SizeToContent.Manual;
        MinWidth = 520;
        MinHeight = 360;

        // Grow around the centre and stay inside the screen: the small box was centred on the owner,
        // so a plain resize would push the bottom edge (and the buttons) off the display.
        global::Avalonia.Platform.Screen screen = Screens.ScreenFromWindow(window: this) ?? Screens.Primary;
        double scaling = screen?.Scaling ?? 1;
        double maxWidth = screen == null ? 900 : (screen.WorkingArea.Width / scaling) - 40;
        double maxHeight = screen == null ? 620 : (screen.WorkingArea.Height / scaling) - 40;
        Width = Math.Min(val1: 1000, val2: maxWidth);
        Height = Math.Min(val1: 680, val2: maxHeight);
        if (screen != null)
        {
            int x = screen.WorkingArea.X + (int)((screen.WorkingArea.Width - (Width * scaling)) / 2);
            int y = screen.WorkingArea.Y + (int)((screen.WorkingArea.Height - (Height * scaling)) / 2);
            // Posted: a Position set in the same pass as the resize is overwritten by the centring of the small box.
            global::Avalonia.Threading.Dispatcher.UIThread.Post(action: () => Position = new PixelPoint(x: x, y: y),
                priority: global::Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private static Control BuildReviewPanel(IReadOnlyList<TrackImportRow> rows,
                                            IReadOnlyList<TrackImportNote> notes)
    {
        const HelperControlAndMessageBoxHandling.FakeControlTypes generic = HelperControlAndMessageBoxHandling.FakeControlTypes.Generic;
        static string Text(string key,
                           string fallback) => EditFieldViewModel.LocalisedOr(controlName: key, type: generic, fallback: fallback);

        DataGrid positions = NewGrid(items: rows,
            columns:
            [
                (Text(key: "Generic_FileName", fallback: "File name"), nameof(TrackImportRow.FileName), new DataGridLength(value: 4, type: DataGridLengthUnitType.Star)),
                (Text(key: "Generic_TrackReviewPrevious", fallback: "Previous position"), nameof(TrackImportRow.PreviousPosition), new DataGridLength(value: 1.5, type: DataGridLengthUnitType.Star)),
                (Text(key: "Generic_GPSLatitude", fallback: "Latitude"), nameof(TrackImportRow.Latitude), new DataGridLength(value: 1, type: DataGridLengthUnitType.Star)),
                (Text(key: "Generic_GPSLongitude", fallback: "Longitude"), nameof(TrackImportRow.Longitude), new DataGridLength(value: 1, type: DataGridLengthUnitType.Star)),
                (Text(key: "Generic_GPSAltitude", fallback: "Altitude"), nameof(TrackImportRow.Altitude), new DataGridLength(value: 1, type: DataGridLengthUnitType.Star))
            ]);

        Grid layout = new() { RowDefinitions = RowDefinitions.Parse(s: notes.Count > 0 ? "*,Auto,*" : "*") };
        layout.Children.Add(item: positions);
        if (notes.Count > 0)
        {
            // The type is shown in the user's language; the parser keeps the invariant words.
            List<TrackImportNote> shownNotes = [];
            foreach (TrackImportNote note in notes)
            {
                string severity = note.Severity switch
                {
                    TrackImportReview.Error => Text(key: "Generic_TrackReviewError", fallback: "Error"),
                    TrackImportReview.Warning => Text(key: "Generic_TrackReviewWarning", fallback: "Warning"),
                    _ => Text(key: "Generic_TrackReviewInfo", fallback: "Info")
                };
                shownNotes.Add(item: note with { Severity = severity });
            }

            DataGrid problems = NewGrid(items: shownNotes,
                columns:
                [
                    (Text(key: "Generic_TrackReviewType", fallback: "Type"), nameof(TrackImportNote.Severity), new DataGridLength(value: 90)),
                    (Text(key: "Generic_FileName", fallback: "File name"), nameof(TrackImportNote.FileName), new DataGridLength(value: 1, type: DataGridLengthUnitType.Star)),
                    (Text(key: "Generic_TrackReviewMessage", fallback: "Message"), nameof(TrackImportNote.Message), new DataGridLength(value: 3, type: DataGridLengthUnitType.Star))
                ]);
            TextBlock heading = new()
            {
                Text = Text(key: "Generic_TrackReviewNotes", fallback: "Messages from ExifTool"),
                Margin = new Thickness(left: 0, top: 12, right: 0, bottom: 4),
                FontWeight = global::Avalonia.Media.FontWeight.SemiBold
            };
            Grid.SetRow(element: heading, value: 1);
            Grid.SetRow(element: problems, value: 2);
            layout.Children.Add(item: heading);
            layout.Children.Add(item: problems);
        }

        return layout;
    }

    private static DataGrid NewGrid<T>(IReadOnlyList<T> items,
                                       (string Header, string Property, DataGridLength Width)[] columns)
    {
        DataGrid grid = new()
        {
            ItemsSource = items,
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserSortColumns = true,
            CanUserResizeColumns = true,
            GridLinesVisibility = DataGridGridLinesVisibility.All,
            HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        foreach ((string header, string property, DataGridLength width) in columns)
        {
            grid.Columns.Add(item: new DataGridTextColumn
            {
                Header = header,
                Binding = new Binding(path: property) { Mode = BindingMode.OneWay },
                Width = width
            });
        }

        return grid;
    }

    /// <summary>Shows the question over <paramref name="owner" />; true when the user chose Apply. UI thread only.</summary>
    internal static async Task<bool> AskAsync(Window owner,
                                              int positionCount,
                                              IReadOnlyList<TrackImportRow> rows,
                                              IReadOnlyList<TrackImportNote> notes)
    {
        TrackImportWindow window = new(positionCount: positionCount, rows: rows, notes: notes);
        if (owner != null)
        {
            await window.ShowDialog(owner: owner);
        }
        else
        {
            TaskCompletionSource closed = new();
            window.Closed += (_,
                              _) => closed.TrySetResult();
            window.Show();
            await closed.Task;
        }

        return window._apply;
    }
}
