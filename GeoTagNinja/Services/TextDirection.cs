using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Localisation;

namespace GeoTagNinja.Services;

/// <summary>
///     The reading direction of the app language, for every window: App.axaml binds each <c>Window</c>'s
///     <c>FlowDirection</c> to <see cref="Direction" />, so Arabic, Persian and Urdu (the languages with a translation
///     that read right to left) get a mirrored layout, and <see cref="Refresh" /> after a language change flips the open
///     windows at once. Paths, numbers and coordinates stay left to right (style class <c>ltr</c>), as they are in
///     any right-to-left application.
/// </summary>
public sealed partial class TextDirection : ObservableObject
{
    public static TextDirection Instance { get; } = new();

    /// <summary>The flow direction the windows use.</summary>
    [ObservableProperty]
    private FlowDirection _direction = FlowDirection.LeftToRight;

    /// <summary>
    ///     Where left-to-right text (folder names) sits in a right-to-left row: against the end of the row, next to its
    ///     expander, instead of at the far left.
    /// </summary>
    [ObservableProperty]
    private TextAlignment _lineStart = TextAlignment.Left;

    /// <summary>Reads the current app language again (start-up, and after Settings changed it).</summary>
    internal void Refresh()
    {
        bool rightToLeft = LanguageManager.IsRightToLeft(code: HelperVariables.AppLanguage);
        Direction = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LineStart = rightToLeft ? TextAlignment.Right : TextAlignment.Left;
    }
}
