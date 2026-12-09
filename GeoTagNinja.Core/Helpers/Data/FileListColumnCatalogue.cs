using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Data;

/// <summary>One column of the file list: its key (the attribute name, or "FileName"), where it sits by default, and what it shows.</summary>
/// <param name="Key">"FileName" for the name column, else the name of the attribute it shows.</param>
/// <param name="Attribute">The attribute the column shows; null for the name column.</param>
/// <param name="DefaultOrder">The column's place when the user has not moved it.</param>
internal sealed record FileListColumn(string Key,
                                      ElementAttribute? Attribute,
                                      int DefaultOrder);

/// <summary>Where a column is and how wide: width 0 means the user has hidden it (as in WinForms).</summary>
/// <param name="Key">The column key.</param>
/// <param name="Index">Position, 0 first.</param>
/// <param name="Width">Width in pixels; 0 hides the column.</param>
internal sealed record FileListColumnPlacement(string Key,
                                               int Index,
                                               int Width);

/// <summary>
///     The columns the file list can show, their captions and cell texts, and the user's choice of which to show, in what
///     order and how wide. UI-free: both front ends use it, and both keep the choice in the same settings rows
///     (<c>applayout</c>, <c>lvw_FileList_clh_&lt;Key&gt;_index</c> and <c>_width</c>), so it carries over between them.
/// </summary>
internal static class FileListColumnCatalogue
{
    /// <summary>The name column's key.</summary>
    internal const string FileName = FileListColumns.FILENAME;

    private const string SettingTabPage = "lvw_FileList";
    private const string ListName = "lvw_FileList";

    /// <summary>Shown in a cell that has no value, for a file / for a folder entry.</summary>
    private const string NoValueFile = "-";

    private static List<FileListColumn> _all;

    /// <summary>Every column, the name column first, then every attribute that has a place in the list, in default order.</summary>
    internal static IReadOnlyList<FileListColumn> All()
    {
        return _all ??=
        [
            new FileListColumn(Key: FileName, Attribute: null, DefaultOrder: 0),
            .. Enum.GetValues(enumType: typeof(ElementAttribute))
                   .Cast<ElementAttribute>()
                   .Where(predicate: attribute => GetElementAttributesOrderID(attributeToFind: attribute) > 0)
                   .Select(selector: attribute => new FileListColumn(
                        Key: GetElementAttributesName(attributeToFind: attribute),
                        Attribute: attribute,
                        DefaultOrder: GetElementAttributesOrderID(attributeToFind: attribute)))
                   .OrderBy(keySelector: column => column.DefaultOrder)
        ];
    }

    /// <summary>The column's header text in the app's language (the key when the translation is missing).</summary>
    internal static string Caption(string key)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: HelperVariables.COL_NAME_PREFIX + key,
            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.ColumnHeader);
        return string.IsNullOrWhiteSpace(value: text) ? key : text.Replace(oldValue: "&&", newValue: "&");
    }

    /// <summary>
    ///     The text a cell shows for an element and column (not the name column, which the front end draws itself with
    ///     its icon). Position columns combine latitude and longitude; multi-line values show on one line.
    /// </summary>
    internal static string CellText(DirectoryElement element,
                                    string key)
    {
        // Folders, drives and ".." have no metadata: their cells are empty, as in WinForms.
        if (element.Type != DirectoryElement.ElementType.File)
        {
            return string.Empty;
        }

        string notFound = NoValueFile;

        if (key is FileListColumns.COORDINATES or FileListColumns.DEST_COORDINATES)
        {
            bool destination = key == FileListColumns.DEST_COORDINATES;
            string lat = element.GetAttributeValueAsString(
                attribute: destination ? ElementAttribute.GPSDestLatitude : ElementAttribute.GPSLatitude,
                notFoundValue: notFound, context: ValueFormatContext.Display);
            string lng = element.GetAttributeValueAsString(
                attribute: destination ? ElementAttribute.GPSDestLongitude : ElementAttribute.GPSLongitude,
                notFoundValue: notFound, context: ValueFormatContext.Display);
            return $"{lat};{lng}";
        }

        return Enum.TryParse(value: key, result: out ElementAttribute attribute)
            ? (element.GetAttributeValueAsString(attribute: attribute, notFoundValue: notFound, context: ValueFormatContext.Display) ?? notFound)
             .Replace(oldValue: "\n", newValue: ", ")
            : notFound;
    }

    /// <summary>
    ///     The user's saved layout, for every column, in display order. A column with no saved place keeps its default
    ///     place; one with no saved width is shown at <paramref name="defaultWidth" />.
    /// </summary>
    internal static IReadOnlyList<FileListColumnPlacement> ReadLayout(int defaultWidth = 100)
    {
        List<FileListColumnPlacement> layout = [];
        foreach (FileListColumn column in All())
        {
            string index = Read(key: column.Key, suffix: "index");
            string width = Read(key: column.Key, suffix: "width");
            layout.Add(item: new FileListColumnPlacement(
                Key: column.Key,
                Index: int.TryParse(s: index, result: out int i) && i != 0 ? i : column.DefaultOrder,
                Width: int.TryParse(s: width, result: out int wd) ? wd : defaultWidth));
        }

        return layout.OrderBy(keySelector: placement => placement.Index).ToList();
    }

    /// <summary>Saves the layout (position in the list given = its index).</summary>
    internal static void WriteLayout(IEnumerable<FileListColumnPlacement> layout)
    {
        List<AppSettingContainer> settings = [];
        foreach (FileListColumnPlacement placement in layout)
        {
            settings.Add(item: Setting(key: placement.Key, suffix: "index", value: placement.Index));
            settings.Add(item: Setting(key: placement.Key, suffix: "width", value: placement.Width));
        }

        ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite: settings);
    }

    private static string Read(string key,
                               string suffix)
    {
        return ApplicationSettings.DataReadSQLiteSettings(
            dataTable: HelperVariables.DtHelperDataApplicationLayout,
            settingTabPage: SettingTabPage,
            settingId: $"{ListName}_{HelperVariables.COL_NAME_PREFIX}{key}_{suffix}");
    }

    private static AppSettingContainer Setting(string key,
                                               string suffix,
                                               int value)
    {
        return new AppSettingContainer
        {
            TableName = "applayout",
            SettingTabPage = SettingTabPage,
            SettingId = $"{ListName}_{HelperVariables.COL_NAME_PREFIX}{key}_{suffix}",
            SettingValue = value.ToString()
        };
    }
}
