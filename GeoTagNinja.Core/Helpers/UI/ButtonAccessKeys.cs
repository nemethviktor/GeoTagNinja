using System;
using System.Collections.Generic;
using System.Text;

namespace GeoTagNinja.Helpers.UI;

/// <summary>
///     Picks the access key of each button of a message box, the way a Windows message box does: the first letter of the
///     caption that no earlier button already uses (Yes = Y, No = N; Ja = J, Nein = N). Only letters of a cased script
///     (Latin, Cyrillic, Greek...) get one: typing a Japanese or Arabic caption's first character is not a key press.
/// </summary>
internal static class ButtonAccessKeys
{
    /// <summary>One button: the caption with the access key marked for Avalonia ("_Yes"), and the key (lower case), or null.</summary>
    internal readonly record struct Assignment(string Text, char? Key);

    /// <summary>Gives every caption its access key; a caption whose letters are all taken, or has none, gets no key.</summary>
    internal static IReadOnlyList<Assignment> Assign(IReadOnlyList<string> labels)
    {
        HashSet<char> used = [];
        List<Assignment> result = new(capacity: labels.Count);
        foreach (string label in labels)
        {
            string text = label ?? string.Empty;
            int at = -1;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[index: i];
                if (char.IsLetter(c: c) && char.ToUpperInvariant(c: c) != char.ToLowerInvariant(c: c) && used.Add(item: char.ToLowerInvariant(c: c)))
                {
                    at = i;
                    break;
                }
            }

            result.Add(item: at < 0
                           ? new Assignment(Text: Escape(text: text), Key: null)
                           : new Assignment(Text: Escape(text: text[..at]) + "_" + text[at] + Escape(text: text[(at + 1)..]),
                               Key: char.ToLowerInvariant(c: text[index: at])));
        }

        return result;
    }

    /// <summary>A literal underscore is written "__" in Avalonia's access text.</summary>
    private static string Escape(string text)
    {
        return text.Replace(oldValue: "_", newValue: "__", comparisonType: StringComparison.Ordinal);
    }
}
