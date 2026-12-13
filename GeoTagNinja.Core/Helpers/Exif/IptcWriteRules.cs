using System;
using System.Collections.Generic;
using System.Text;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     What the IPTC-IIM block of a file requires of the text written into it: a declared character set, and the
///     maximum length of each field.
/// </summary>
/// <remarks>
///     <para>
///         <b>Character set.</b> IIM text is only unambiguous with <c>IPTC:CodedCharacterSet</c> (1:90) set. Without it,
///         ExifTool run with <c>-charset iptc=utf8</c> (as the write path is) double-encodes non-ASCII text, so "Zürich"
///         was stored as the bytes of "ZÃ¼rich" and no reader could tell. Writing <c>CodedCharacterSet=UTF8</c> with the
///         text stores it correctly and says so (checked with ExifTool 13.68; see <c>tag-audit.md</c>).
///     </para>
///     <para>
///         <b>Length.</b> IIM fields have a maximum size in <i>bytes</i> (City 32, Category 3, Caption 2000, ...).
///         ExifTool truncates over-long text by default, but the write path passes <c>-ignoreMinorErrors</c>, which makes
///         it write the whole value instead, producing a field longer than the standard allows. The XMP copy of a value is
///         not limited, so only the IPTC copy is cut.
///     </para>
/// </remarks>
internal static class IptcWriteRules
{
    /// <summary>The line that declares the encoding of the IPTC text written in the same run.</summary>
    internal const string CodedCharacterSetLine = "-IPTC:CodedCharacterSet=UTF8";

    /// <summary>Maximum bytes per IIM field, by ExifTool tag name (the IPTC tag table).</summary>
    private static readonly Dictionary<string, int> MaxBytes = new(comparer: StringComparer.OrdinalIgnoreCase)
    {
        ["ObjectName"] = 64,
        ["Category"] = 3,
        ["SupplementalCategories"] = 32,
        ["Keywords"] = 64,
        ["Sub-location"] = 32,
        ["City"] = 32,
        ["Province-State"] = 32,
        ["Country-PrimaryLocationCode"] = 3,
        ["Country-PrimaryLocationName"] = 64,
        ["Credit"] = 32,
        ["Source"] = 32,
        ["Writer-Editor"] = 32,
        ["Headline"] = 256,
        ["SpecialInstructions"] = 256,
        ["Caption-Abstract"] = 2000,
        ["By-line"] = 32,
        ["By-lineTitle"] = 32,
        ["CopyrightNotice"] = 128
    };

    /// <summary>
    ///     Tags the mapping writes without a group. ExifTool puts these in IPTC (and, if present, XMP; the explicit XMP line
    ///     that follows each of them wins there), so the IPTC limit applies; the value is the IPTC tag name.
    /// </summary>
    private static readonly Dictionary<string, string> UnqualifiedToIptc = new(comparer: StringComparer.OrdinalIgnoreCase)
    {
        ["City"] = "City",
        ["State"] = "Province-State",
        ["Country"] = "Country-PrimaryLocationName",
        ["CountryCode"] = "Country-PrimaryLocationCode",
        ["Sub-location"] = "Sub-location"
    };

    /// <summary>True if writing <paramref name="tag" /> stores text in the IPTC block.</summary>
    internal static bool IsIptcTag(string tag)
    {
        return IptcName(tag: tag) != null;
    }

    /// <summary>
    ///     <paramref name="value" /> cut to the IIM limit of <paramref name="tag" />, at a character boundary; unchanged
    ///     for a tag that is not an IPTC one or has no limit.
    /// </summary>
    /// <param name="tag">The ExifTool tag as written to the argument file, e.g. <c>IPTC:City</c>, <c>City</c> or <c>XMP-photoshop:City</c>.</param>
    /// <param name="value">The text to write.</param>
    internal static string Limit(string tag,
                                 string value)
    {
        string iptcName = IptcName(tag: tag);
        if (string.IsNullOrEmpty(value: value) || iptcName == null || !MaxBytes.TryGetValue(key: iptcName, value: out int max))
        {
            return value;
        }

        if (Encoding.UTF8.GetByteCount(s: value) <= max)
        {
            return value;
        }

        int bytes = 0;
        int end = 0;
        while (end < value.Length)
        {
            int length = char.IsHighSurrogate(c: value[index: end]) && end + 1 < value.Length ? 2 : 1;
            int charBytes = Encoding.UTF8.GetByteCount(s: value.Substring(startIndex: end, length: length));
            if (bytes + charBytes > max)
            {
                break;
            }

            bytes += charBytes;
            end += length;
        }

        return value.Substring(startIndex: 0, length: end);
    }

    /// <summary>The IPTC tag name <paramref name="tag" /> writes to, or null when it does not write IPTC.</summary>
    private static string IptcName(string tag)
    {
        if (string.IsNullOrEmpty(value: tag))
        {
            return null;
        }

        int colon = tag.IndexOf(value: ':');
        if (colon < 0)
        {
            return UnqualifiedToIptc.TryGetValue(key: tag, value: out string mapped) ? mapped : null;
        }

        return string.Equals(a: tag.Substring(startIndex: 0, length: colon), b: "IPTC", comparisonType: StringComparison.OrdinalIgnoreCase)
            ? tag.Substring(startIndex: colon + 1)
            : null;
    }
}
