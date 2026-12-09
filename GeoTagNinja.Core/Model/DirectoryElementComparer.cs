using System;
using System.Collections.Generic;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Model;

/// <summary>
///     Orders list entries the way the file list does: ".." first, then drives, then sub-folders, then files, and that
///     grouping never flips with the sort direction. Within a group the entries are compared by one column, by the
///     <i>typed</i> value (so a date sorts as a date and 2 sorts before 12) of the newest version, so an edit that is
///     not written yet sorts by what the list shows. Empty values sort first. UI-free, so both front ends share it.
/// </summary>
internal sealed class DirectoryElementComparer : IComparer<DirectoryElement>
{
    private readonly ElementAttribute? _attribute;
    private readonly bool _ascending;
    private readonly Func<DirectoryElement, string> _nameOf;

    /// <param name="attribute">The column to sort by; null sorts by file name.</param>
    /// <param name="ascending">False reverses the order within each group.</param>
    /// <param name="nameOf">The text the name column sorts by (the name the list shows: in flat mode a relative path); null uses <see cref="DirectoryElement.DisplayName" />.</param>
    internal DirectoryElementComparer(ElementAttribute? attribute,
                                      bool ascending,
                                      Func<DirectoryElement, string> nameOf = null)
    {
        _nameOf = nameOf ?? (element => element.DisplayName);
        _attribute = attribute;
        _ascending = ascending;
    }

    public int Compare(DirectoryElement x,
                       DirectoryElement y)
    {
        int groupX = Group(element: x);
        int groupY = Group(element: y);
        if (groupX != groupY)
        {
            return groupX < groupY ? -1 : 1; // not subject to the sort direction
        }

        int result;
        try
        {
            result = CompareValues(x: x, y: y);
        }
        catch (Exception)
        {
            result = 0; // a value that can't be read doesn't break the sort
        }

        return _ascending ? result : -result;
    }

    private int CompareValues(DirectoryElement x,
                              DirectoryElement y)
    {
        if (_attribute == null)
        {
            return StringComparer.CurrentCultureIgnoreCase.Compare(x: _nameOf(arg: x), y: _nameOf(arg: y));
        }

        ElementAttribute attribute = _attribute.Value;

        // The position column shows latitude and longitude together: order by latitude, then longitude.
        if (attribute is ElementAttribute.Coordinates or ElementAttribute.DestCoordinates)
        {
            bool destination = attribute == ElementAttribute.DestCoordinates;
            ElementAttribute latitude = destination ? ElementAttribute.GPSDestLatitude : ElementAttribute.GPSLatitude;
            ElementAttribute longitude = destination ? ElementAttribute.GPSDestLongitude : ElementAttribute.GPSLongitude;
            int byLatitude = Nullable.Compare(n1: Newest<double>(element: x, attribute: latitude), n2: Newest<double>(element: y, attribute: latitude));
            return byLatitude != 0
                ? byLatitude
                : Nullable.Compare(n1: Newest<double>(element: x, attribute: longitude), n2: Newest<double>(element: y, attribute: longitude));
        }

        Type type = GetElementAttributesType(attributeToFind: attribute);
        if (type == typeof(double))
        {
            return Nullable.Compare(n1: Newest<double>(element: x, attribute: attribute), n2: Newest<double>(element: y, attribute: attribute));
        }

        if (type == typeof(int))
        {
            return Nullable.Compare(n1: Newest<int>(element: x, attribute: attribute), n2: Newest<int>(element: y, attribute: attribute));
        }

        if (type == typeof(DateTime))
        {
            return Nullable.Compare(n1: Newest<DateTime>(element: x, attribute: attribute), n2: Newest<DateTime>(element: y, attribute: attribute));
        }

        return StringComparer.CurrentCultureIgnoreCase.Compare(
            x: x.GetAttributeValueAsString(attribute: attribute, version: null, notFoundValue: null, context: ValueFormatContext.Display),
            y: y.GetAttributeValueAsString(attribute: attribute, version: null, notFoundValue: null, context: ValueFormatContext.Display));
    }

    private static T? Newest<T>(DirectoryElement element,
                                ElementAttribute attribute)
        where T : struct
    {
        return element.GetAttributeValue<T>(attribute: attribute, version: null);
    }

    /// <summary>Where an entry belongs: ".." 0, My Computer 1, drives 2, sub-folders 3, unknown 4, files 5.</summary>
    private static int Group(DirectoryElement element)
    {
        return element.Type switch
        {
            DirectoryElement.ElementType.ParentDirectory => 0,
            DirectoryElement.ElementType.MyComputer => 1,
            DirectoryElement.ElementType.Drive => 2,
            DirectoryElement.ElementType.SubDirectory => 3,
            DirectoryElement.ElementType.Unknown => 4,
            _ => 5
        };
    }
}
