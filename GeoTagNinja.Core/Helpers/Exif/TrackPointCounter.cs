using System;
using System.IO;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>How many points a track file this app exported holds (a GPX <c>trkpt</c> or a KML <c>gx:coord</c> each).</summary>
internal static class TrackPointCounter
{
    /// <summary>The number of points in the file; 0 when it is missing or holds none.</summary>
    internal static int Count(string trackFilePath)
    {
        if (string.IsNullOrWhiteSpace(value: trackFilePath) || !File.Exists(path: trackFilePath))
        {
            return 0;
        }

        string text = File.ReadAllText(path: trackFilePath);
        return Occurrences(text: text, token: "<trkpt") + Occurrences(text: text, token: "<gx:coord>");
    }

    private static int Occurrences(string text,
                                   string token)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value: token, startIndex: index, comparisonType: StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }
}
