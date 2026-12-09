using Avalonia.Data.Converters;

namespace GeoTagNinja.Avalonia.Views;

/// <summary>
///     How a time zone list entry reads in the drop-down. The list items are "(std/dst) # name" strings (the offsets in
///     them are what the offset box is filled from); Windows' own names already start with "(UTC+08:00)", so showing
///     the raw string repeats the offset and has a stray "#". Zones without daylight saving show just the name; the
///     others show "(+01:00/+02:00)" followed by the name without its own offset.
/// </summary>
public static class ZoneCaption
{
    public static readonly FuncValueConverter<string, string> Friendly = new(convert: Format);

    internal static string Format(string item)
    {
        if (string.IsNullOrEmpty(value: item))
        {
            return string.Empty;
        }

        int hash = item.IndexOf(value: " # ", comparisonType: System.StringComparison.Ordinal);
        if (hash < 0 || item.Length < 15)
        {
            return item;
        }

        string offsets = item[..hash];
        string name = item[(hash + 3)..];
        bool sameOffset = offsets.Length >= 14 && offsets.Substring(startIndex: 1, length: 6) == offsets.Substring(startIndex: 8, length: 6);
        int close = name.StartsWith(value: "(UTC", comparisonType: System.StringComparison.Ordinal) ? name.IndexOf(value: ')') : -1;
        string bare = close > 0 ? name[(close + 1)..].TrimStart() : name;
        return sameOffset ? name : $"{offsets} {bare}";
    }
}
