using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using NUnit.Framework;
using System.Globalization;
using System.Linq;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     What the Exif tab shows: the value in the file beside the unsaved one, under every culture in
///     <see cref="Cultures.All" /> (the values are drawn for a person, so a number must follow the culture).
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class ExifRowsTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public ExifRowsTests(string cultureName)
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

    private static DirectoryElement File()
    {
        return new DirectoryElement(itemNameWithoutPath: "a.jpg", type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\photos\a.jpg");
    }

    private static void Set(DirectoryElement de,
                            ElementAttribute attribute,
                            string value,
                            DirectoryElement.AttributeVersion version,
                            bool delete = false)
    {
        de.SetAttributeValueAnyType(attribute: attribute, value: value, version: version, isMarkedForDeletion: delete,
            context: ValueFormatContext.RoundTrip);
    }

    private static ExifRow Row(DirectoryElement de,
                               ElementAttribute attribute,
                               bool changedOnly = false)
    {
        return ExifRows.Build(file: de, changedOnly: changedOnly)
                       .SingleOrDefault(predicate: r => r.Tag == GetElementAttributesName(attributeToFind: attribute));
    }

    [Test]
    public void Folder_Null_HaveNoRows()
    {
        DirectoryElement folder = new(itemNameWithoutPath: "d", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\d");
        Assert.That(ExifRows.Build(file: folder), Is.Empty);
        Assert.That(ExifRows.Build(file: null), Is.Empty);
    }

    [Test]
    public void OnlyTheOriginal_IsNotChanged()
    {
        DirectoryElement de = File();
        Set(de: de, attribute: ElementAttribute.City, value: "Budapest", version: DirectoryElement.AttributeVersion.Original);

        ExifRow row = Row(de: de, attribute: ElementAttribute.City);

        Assert.That(row, Is.Not.Null);
        Assert.That(row.Original, Is.EqualTo("Budapest"));
        Assert.That(row.Modified, Is.Empty);
        Assert.That(row.Changed, Is.False);
    }

    [Test]
    public void APendingValue_IsShownBesideTheOriginal_AndFlaggedChanged()
    {
        DirectoryElement de = File();
        Set(de: de, attribute: ElementAttribute.City, value: "Budapest", version: DirectoryElement.AttributeVersion.Original);
        Set(de: de, attribute: ElementAttribute.City, value: "Vienna", version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite);

        ExifRow row = Row(de: de, attribute: ElementAttribute.City);

        Assert.That(row.Original, Is.EqualTo("Budapest"));
        Assert.That(row.Modified, Is.EqualTo("Vienna"));
        Assert.That(row.Changed, Is.True);
        Assert.That(ExifRows.Build(file: de, changedOnly: true).Select(selector: r => r.Tag),
            Does.Contain(GetElementAttributesName(attributeToFind: ElementAttribute.City)));
    }

    [Test]
    public void APendingValueEqualToTheOriginal_IsNotAChange()
    {
        DirectoryElement de = File();
        Set(de: de, attribute: ElementAttribute.City, value: "Budapest", version: DirectoryElement.AttributeVersion.Original);
        Set(de: de, attribute: ElementAttribute.City, value: "Budapest", version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite);

        Assert.That(Row(de: de, attribute: ElementAttribute.City).Changed, Is.False);
        Assert.That(Row(de: de, attribute: ElementAttribute.City, changedOnly: true), Is.Null);
    }

    [Test]
    public void ATagMarkedForRemoval_ShowsTheBlankMarker_AsAChange()
    {
        DirectoryElement de = File();
        Set(de: de, attribute: ElementAttribute.City, value: "Budapest", version: DirectoryElement.AttributeVersion.Original);
        Set(de: de, attribute: ElementAttribute.City, value: "", version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite, delete: true);

        ExifRow row = Row(de: de, attribute: ElementAttribute.City);

        Assert.That(row.Modified, Is.EqualTo(NullEquivalents.StringGeneric));
        Assert.That(row.Changed, Is.True);
    }

    [Test]
    public void ClipboardText_IsTabSeparatedColumns_AndEmptyForNothing()
    {
        Assert.That(ExifRows.ToClipboardText(rows: []), Is.Empty);

        string text = ExifRows.ToClipboardText(rows: [new ExifRow(Tag: "City", Original: "Buda\tpest", Modified: "Vienna\r\nAT", Changed: true)]);

        Assert.That(text, Is.EqualTo("City\tBuda pest\tVienna AT\r\n"));
    }
}
