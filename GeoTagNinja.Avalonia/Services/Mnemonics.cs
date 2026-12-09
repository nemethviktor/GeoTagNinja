using System.Text.RegularExpressions;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     WinForms captions mark an access key with "&amp;" in front of a letter ("&amp;File") and write a real ampersand as
///     "&amp;&amp;". Avalonia has no such markers in plain text, so they are removed here. Some localised strings carry a
///     plain ampersand between spaces ("Date &amp; Time"), which is not a marker and stays.
/// </summary>
internal static class Mnemonics
{
    private const string Escaped = "";
    private static readonly Regex Marker = new(pattern: @"&(?=\S)", options: RegexOptions.Compiled);

    /// <summary>Removes the access-key markers, and turns each "&amp;&amp;" into one "&amp;".</summary>
    internal static string Strip(string caption)
    {
        return caption == null
            ? null
            : Marker.Replace(input: caption.Replace(oldValue: "&&", newValue: Escaped), replacement: string.Empty).Replace(oldValue: Escaped, newValue: "&");
    }
}
