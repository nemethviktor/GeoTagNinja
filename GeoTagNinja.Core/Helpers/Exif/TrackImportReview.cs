using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     One line of the track import review: a photo and the position the track would give it.
/// </summary>
/// <param name="FileName">The photo's name (no path).</param>
/// <param name="PreviousPosition">What the photo has now as "latitude, longitude", or "-" when it has none.</param>
/// <param name="Latitude">The latitude the track would give it.</param>
/// <param name="Longitude">The longitude the track would give it.</param>
/// <param name="Altitude">The altitude the track would give it.</param>
internal sealed record TrackImportRow(string FileName,
                                      string PreviousPosition,
                                      string Latitude,
                                      string Longitude,
                                      string Altitude);

/// <summary>
///     One message ExifTool printed while matching the track to the photos, split into what the user wants to sort
///     and read by: how serious it is, which photo it is about, and what it says.
/// </summary>
/// <param name="Severity"><c>Error</c>, <c>Warning</c> or <c>Info</c>.</param>
/// <param name="FileName">The photo (or file) the message is about; empty when ExifTool did not say.</param>
/// <param name="Message">The message without its <c>Warning:</c> / <c>Error:</c> prefix and file suffix.</param>
internal sealed record TrackImportNote(string Severity,
                                       string FileName,
                                       string Message);

/// <summary>
///     Turns ExifTool's console output from a track import (one big text) into a list of <see cref="TrackImportNote" />s
///     that a grid can show, and builds a <see cref="TrackImportRow" /> position text.
/// </summary>
internal static partial class TrackImportReview
{
    internal const string Error = "Error";
    internal const string Warning = "Warning";
    internal const string Info = "Info";

    // "======== C:\photos\IMG_1.jpg" or "======== IMG_1.jpg [1/12]": ExifTool's header for the file that follows.
    [GeneratedRegex(pattern: @"^=+\s+(?<file>.+?)(?:\s+\[\d+/\d+\])?\s*$")]
    private static partial Regex FileHeader();

    // "    3 image files updated", "1 directories scanned": totals that say nothing about a single photo.
    [GeneratedRegex(pattern: @"^\s*\d+\s+(?:image\s+)?(?:files?|directories|directory|output\s+files?)\b.*$", options: RegexOptions.IgnoreCase)]
    private static partial Regex SummaryLine();

    // "Warning: Time is too far from the track - IMG_1.jpg": ExifTool appends " - file" to a problem with one file.
    [GeneratedRegex(pattern: @"^(?<text>.*\S)\s+-\s+(?<file>\S+\.[A-Za-z][A-Za-z0-9]{1,4})\s*$")]
    private static partial Regex FileSuffix();

    /// <summary>
    ///     Splits ExifTool's output into notes. Lines starting with <c>ERROR:</c> came from its error stream (the app
    ///     adds that marker); <c>Warning:</c> and <c>Error:</c> prefixes of its own set the severity; anything else is
    ///     information. File headers (<c>======== name</c>) tell which photo the lines after them are about, and
    ///     file totals are dropped.
    /// </summary>
    internal static List<TrackImportNote> ParseNotes(string exifToolOutput)
    {
        List<TrackImportNote> notes = [];
        if (string.IsNullOrWhiteSpace(value: exifToolOutput))
        {
            return notes;
        }

        string currentFile = string.Empty;
        foreach (string rawLine in exifToolOutput.Split(separator: ['\r', '\n'], options: StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            Match header = FileHeader().Match(input: line);
            if (header.Success)
            {
                currentFile = FileNameOf(path: header.Groups["file"].Value);
                continue;
            }

            if (SummaryLine().IsMatch(input: line))
            {
                continue;
            }

            bool fromErrorStream = line.StartsWith(value: "ERROR:", comparisonType: StringComparison.Ordinal);
            if (fromErrorStream)
            {
                line = line.Substring(startIndex: "ERROR:".Length).TrimStart();
            }

            string severity;
            if (line.StartsWith(value: "Warning:", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                severity = Warning;
                line = line.Substring(startIndex: "Warning:".Length).TrimStart();
            }
            else if (line.StartsWith(value: "Error:", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                severity = Error;
                line = line.Substring(startIndex: "Error:".Length).TrimStart();
            }
            else
            {
                severity = fromErrorStream ? Error : Info;
            }

            string file = currentFile;
            Match suffix = FileSuffix().Match(input: line);
            if (suffix.Success)
            {
                file = FileNameOf(path: suffix.Groups["file"].Value);
                line = suffix.Groups["text"].Value;
            }

            notes.Add(item: new TrackImportNote(Severity: severity, FileName: file, Message: line));
        }

        return notes;
    }

    /// <summary>"latitude, longitude" for a photo's current position, or "-" when it has neither.</summary>
    internal static string PositionText(string latitude,
                                        string longitude)
    {
        bool hasLatitude = !string.IsNullOrWhiteSpace(value: latitude) && latitude != "-";
        bool hasLongitude = !string.IsNullOrWhiteSpace(value: longitude) && longitude != "-";
        return hasLatitude && hasLongitude ? $"{latitude}, {longitude}" : "-";
    }

    private static string FileNameOf(string path)
    {
        int cut = path.LastIndexOfAny(anyOf: ['\\', '/']);
        return cut >= 0 ? path.Substring(startIndex: cut + 1) : path;
    }
}
