using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     How the file list is ordered, under every culture: folders stay above files whichever way the column sorts,
///     and values are compared as numbers and dates, not as text (where "12" would sort before "2").
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class DirectoryElementComparerTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public DirectoryElementComparerTests(string cultureName)
    {
        _culture = new CultureInfo(name: cultureName);
    }

    [SetUp]
    public void SetUp()
    {
        _originalCulture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = _culture;
    }

    [TearDown]
    public void TearDown()
    {
        Thread.CurrentThread.CurrentCulture = _originalCulture;
    }

    private static DirectoryElement File(string name,
                                         DateTime? taken = null)
    {
        DirectoryElement element = new(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\p\" + name);
        if (taken != null)
        {
            element.SetAttributeValueAnyType(attribute: ElementAttribute.CreateDate, value: taken.Value.ToString(provider: CultureInfo.CurrentCulture),
                version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite, isMarkedForDeletion: false);
        }

        return element;
    }

    private static DirectoryElement Folder(string name)
    {
        return new DirectoryElement(itemNameWithoutPath: name, type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\p\" + name);
    }

    private static List<string> Sorted(IEnumerable<DirectoryElement> items,
                                       ElementAttribute? attribute,
                                       bool ascending)
    {
        return items.OrderBy(keySelector: e => e, comparer: new DirectoryElementComparer(attribute: attribute, ascending: ascending))
                    .Select(selector: e => e.ItemNameWithoutPath)
                    .ToList();
    }

    [Test]
    public void Folders_StayAboveFiles_InBothDirections()
    {
        DirectoryElement[] items = [File(name: "b.jpg"), Folder(name: "zeta"), File(name: "a.jpg"), Folder(name: "alpha")];

        CollectionAssert.AreEqual(expected: new[] { "alpha", "zeta", "a.jpg", "b.jpg" }, actual: Sorted(items: items, attribute: null, ascending: true));
        CollectionAssert.AreEqual(expected: new[] { "zeta", "alpha", "b.jpg", "a.jpg" }, actual: Sorted(items: items, attribute: null, ascending: false));
    }

    [Test]
    public void Dates_SortAsDates_NotAsText()
    {
        // 6 July 2018 vs 5 August 2018: as text in a day-first culture "06/07" sorts after "05/08".
        DirectoryElement july = File(name: "july.jpg", taken: new DateTime(year: 2018, month: 7, day: 6));
        DirectoryElement august = File(name: "august.jpg", taken: new DateTime(year: 2018, month: 8, day: 5));
        DirectoryElement none = File(name: "none.jpg");

        CollectionAssert.AreEqual(expected: new[] { "none.jpg", "july.jpg", "august.jpg" },
            actual: Sorted(items: [august, none, july], attribute: ElementAttribute.CreateDate, ascending: true));
    }
}
