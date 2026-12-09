using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>One line of the Exif tab: a tag, what the file holds, and what is waiting to be written.</summary>
/// <param name="Tag">The tag's name as the app knows it (GTN's internal name).</param>
/// <param name="Original">The value read from the file; blank when the file has none.</param>
/// <param name="Modified">The unsaved value; blank when nothing is pending, "-" when the tag is marked for removal.</param>
/// <param name="Changed">True when something is pending that differs from the file.</param>
internal sealed record ExifRow(string Tag,
                               string Original,
                               string Modified,
                               bool Changed);

/// <summary>
///     What the Exif tab next to the map shows for a file: every attribute the app tracks, as the value read from the
///     file beside the value waiting to be saved. It reads the in-memory <see cref="DirectoryElement" /> only; no
///     ExifTool call is made, so it is as fresh as the last read or edit.
/// </summary>
internal static class ExifRows
{
    // The attributes the list shows, in the file list's own column order. Computed once: the answer does not change.
    private static readonly Lazy<IReadOnlyList<(ElementAttribute attribute, string name)>> Shown = new(valueFactory: () =>
        Enum.GetValues(enumType: typeof(ElementAttribute))
            .Cast<ElementAttribute>()
            .Select(selector: attribute => (attribute, order: GetElementAttributesOrderID(attributeToFind: attribute)))
            // the Folder column is a file-list column (the path), not a tag worth listing
            .Where(predicate: x => x.order > 0 && x.attribute != ElementAttribute.Folder)
            .OrderBy(keySelector: x => x.order)
            .Select(selector: x => (x.attribute, GetElementAttributesName(attributeToFind: x.attribute)))
            .ToList());

    /// <summary>The rows for one file (a folder has none worth showing, so it gets an empty list).</summary>
    /// <param name="file">The file, or null.</param>
    /// <param name="changedOnly">Leave out the rows with nothing pending.</param>
    internal static List<ExifRow> Build(DirectoryElement file,
                                        bool changedOnly = false)
    {
        List<ExifRow> rows = [];
        if (file is not { Type: DirectoryElement.ElementType.File })
        {
            return rows;
        }

        foreach ((ElementAttribute attribute, string name) in Shown.Value)
        {
            string original = file.GetAttributeValueAsString(attribute: attribute, version: DirectoryElement.AttributeVersion.Original,
                notFoundValue: "", context: ValueFormatContext.Display);
            string pending = file.GetAttributeValueAsString(attribute: attribute, version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite,
                notFoundValue: null, context: ValueFormatContext.Display);

            bool changed = pending != null && pending != original;
            if (changedOnly && !changed)
            {
                continue;
            }

            rows.Add(item: new ExifRow(Tag: name, Original: original, Modified: pending ?? "", Changed: changed));
        }

        return rows;
    }

    /// <summary>
    ///     Text for the clipboard: one line per row, the three columns separated by tabs (so it pastes into a
    ///     spreadsheet as columns). The WinForms list put every cell on its own line and threw when nothing was selected.
    /// </summary>
    internal static string ToClipboardText(IEnumerable<ExifRow> rows)
    {
        StringBuilder text = new();
        foreach (ExifRow row in rows)
        {
            _ = text.Append(value: Clean(text: row.Tag)).Append(value: '\t').Append(value: Clean(text: row.Original)).Append(value: '\t')
                    .Append(value: Clean(text: row.Modified)).Append(value: "\r\n");
        }

        return text.ToString();

        // a value with a line break or a tab would break the columns
        static string Clean(string text)
        {
            return (text ?? "").Replace(oldValue: "\r\n", newValue: " ").Replace(oldChar: '\n', newChar: ' ').Replace(oldChar: '\t', newChar: ' ');
        }
    }
}
