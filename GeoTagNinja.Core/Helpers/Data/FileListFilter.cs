using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GeoTagNinja.Helpers.Data;

/// <summary>What a column filter compares the cell text with.</summary>
internal enum FilterOperator
{
    Is,
    IsNot,
    IsEmpty,
    IsNotEmpty,
    Contains,
    DoesNotContain
}

/// <summary>One filter of the file list: a column (<see cref="FileListColumnCatalogue" /> key), an operator and a text.</summary>
/// <param name="Key">The column the filter looks at.</param>
/// <param name="Operator">How the cell text is compared.</param>
/// <param name="Value">The text compared with (unused by the "empty" operators).</param>
internal sealed record ColumnFilter(string Key,
                                    FilterOperator Operator,
                                    string Value);

/// <summary>
///     The right-click "Filter" of the file list (the WinForms menu's per-column filter), UI-free. Compares the text the
///     list shows in the cell, trimmed and without regard to case. Folders, drives and ".." always stay in the list.
///     Several filters narrow the list together (all must match); a new filter on a column replaces that column's old one.
/// </summary>
internal static class FileListFilter
{
    /// <summary>The text of a column for an element, as the list shows it (the name column: the name shown, see <paramref name="nameOf" />).</summary>
    internal static string TextOf(DirectoryElement element,
                                  string key,
                                  Func<DirectoryElement, string> nameOf = null)
    {
        return key == FileListColumnCatalogue.FileName
            ? (nameOf != null ? nameOf(arg: element) : element.DisplayName) ?? string.Empty
            : FileListColumnCatalogue.CellText(element: element, key: key);
    }

    /// <summary>True for a cell with no value: nothing, or the "-" and "-;-" the list shows for a missing value.</summary>
    internal static bool IsBlank(string text)
    {
        string trimmed = (text ?? string.Empty).Trim();
        return trimmed.Length == 0 || trimmed == "-" || trimmed == "-;-";
    }

    /// <summary>True when the element passes the filter.</summary>
    internal static bool Matches(DirectoryElement element,
                                 ColumnFilter filter,
                                 Func<DirectoryElement, string> nameOf = null)
    {
        if (element.Type != DirectoryElement.ElementType.File)
        {
            return true;
        }

        string text = TextOf(element: element, key: filter.Key, nameOf: nameOf);
        string value = (text ?? string.Empty).Trim().ToLower(culture: CultureInfo.InvariantCulture);
        string search = (filter.Value ?? string.Empty).Trim().ToLower(culture: CultureInfo.InvariantCulture);
        return filter.Operator switch
        {
            FilterOperator.IsEmpty => IsBlank(text: text),
            FilterOperator.IsNotEmpty => !IsBlank(text: text),
            FilterOperator.Is => value == search,
            FilterOperator.IsNot => value != search,
            FilterOperator.Contains => value.Contains(value: search, comparisonType: StringComparison.Ordinal),
            FilterOperator.DoesNotContain => !value.Contains(value: search, comparisonType: StringComparison.Ordinal),
            _ => true
        };
    }

    /// <summary>The elements that pass every filter (all of them when there is none), in their order.</summary>
    internal static List<DirectoryElement> Apply(IEnumerable<DirectoryElement> elements,
                                                 IReadOnlyCollection<ColumnFilter> filters,
                                                 Func<DirectoryElement, string> nameOf = null)
    {
        return filters.Count == 0
            ? elements.ToList()
            : elements.Where(predicate: element => filters.All(predicate: filter => Matches(element: element, filter: filter, nameOf: nameOf))).ToList();
    }

    /// <summary>The filters with a new one added: it replaces the filter already on its column.</summary>
    internal static List<ColumnFilter> With(IEnumerable<ColumnFilter> current,
                                            ColumnFilter added)
    {
        List<ColumnFilter> result = current.Where(predicate: filter => filter.Key != added.Key).ToList();
        result.Add(item: added);
        return result;
    }
}
