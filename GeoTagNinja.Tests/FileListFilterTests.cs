using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     The file list's right-click filter (<see cref="FileListFilter" />), the web addresses of "Open coordinates in ..."
///     (<see cref="CoordinateLinks" />) and "Remove cached data" (<see cref="CachedDataRemover" />), under every culture.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class FileListFilterTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public FileListFilterTests(string cultureName)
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
                                         string city = null,
                                         string country = null,
                                         string latitude = null,
                                         string longitude = null)
    {
        DirectoryElement element = new(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\photos\" + name);
        void Set(ElementAttribute attribute,
                 string text)
        {
            if (text != null)
            {
                element.SetAttributeValueAnyType(attribute: attribute, value: text, version: DirectoryElement.AttributeVersion.Original, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
            }
        }

        Set(attribute: ElementAttribute.City, text: city);
        Set(attribute: ElementAttribute.Country, text: country);
        Set(attribute: ElementAttribute.GPSLatitude, text: latitude);
        Set(attribute: ElementAttribute.GPSLongitude, text: longitude);
        return element;
    }

    private static ColumnFilter City(FilterOperator op,
                                     string value = "")
    {
        return new ColumnFilter(Key: nameof(ElementAttribute.City), Operator: op, Value: value);
    }

    private static List<string> Names(IEnumerable<DirectoryElement> elements)
    {
        return elements.Select(selector: element => element.ItemNameWithoutPath).ToList();
    }

    [Test]
    public void IsEmptyAndIsNotEmpty_SplitTheListByWhetherTheCellHasAValue()
    {
        DirectoryElement[] list = [File(name: "a.jpg", city: "Paris"), File(name: "b.jpg"), File(name: "c.jpg", city: "Rome")];
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.IsEmpty)])), Is.EqualTo(new[] { "b.jpg" }));
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.IsNotEmpty)])), Is.EqualTo(new[] { "a.jpg", "c.jpg" }));
    }

    [Test]
    public void IsAndContains_IgnoreCaseAndSurroundingSpaces()
    {
        DirectoryElement[] list = [File(name: "a.jpg", city: "Paris"), File(name: "b.jpg", city: "Parma"), File(name: "c.jpg", city: "Rome")];
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.Is, value: "  PARIS ")])), Is.EqualTo(new[] { "a.jpg" }));
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.IsNot, value: "paris")])), Is.EqualTo(new[] { "b.jpg", "c.jpg" }));
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.Contains, value: "PAR")])), Is.EqualTo(new[] { "a.jpg", "b.jpg" }));
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.DoesNotContain, value: "par")])), Is.EqualTo(new[] { "c.jpg" }));
    }

    [Test]
    public void TheDashTheListShowsForNothing_CountsAsEmpty()
    {
        Assert.That(FileListFilter.IsBlank(text: "-"), Is.True);
        Assert.That(FileListFilter.IsBlank(text: "-;-"), Is.True);
        Assert.That(FileListFilter.IsBlank(text: "  "), Is.True);
        Assert.That(FileListFilter.IsBlank(text: "Paris"), Is.False);
    }

    [Test]
    public void FoldersAndTheParentEntry_AlwaysStay()
    {
        DirectoryElement folder = new(itemNameWithoutPath: "sub", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\photos\sub");
        DirectoryElement parent = new(itemNameWithoutPath: "..", type: DirectoryElement.ElementType.ParentDirectory, fileNameWithPath: @"C:\");
        DirectoryElement[] list = [parent, folder, File(name: "a.jpg", city: "Paris")];
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [City(op: FilterOperator.Is, value: "Rome")])), Is.EqualTo(new[] { "..", "sub" }));
    }

    [Test]
    public void SeveralFilters_MustAllMatch_AndANewOneOnTheSameColumnReplacesTheOld()
    {
        DirectoryElement[] list =
        [
            File(name: "a.jpg", city: "Paris", country: "France"),
            File(name: "b.jpg", city: "Paris", country: "Canada"),
            File(name: "c.jpg", city: "Rome", country: "Italy")
        ];
        ColumnFilter inParis = City(op: FilterOperator.Is, value: "Paris");
        ColumnFilter inFrance = new(Key: nameof(ElementAttribute.Country), Operator: FilterOperator.Is, Value: "France");
        List<ColumnFilter> both = FileListFilter.With(current: [inParis], added: inFrance);
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: both)), Is.EqualTo(new[] { "a.jpg" }));

        List<ColumnFilter> replaced = FileListFilter.With(current: both, added: City(op: FilterOperator.Is, value: "Rome"));
        Assert.That(replaced, Has.Count.EqualTo(2));
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: replaced)), Is.Empty); // Rome and France: none
    }

    [Test]
    public void TheNameColumn_FiltersOnTheNameShown()
    {
        DirectoryElement[] list = [File(name: "a.jpg"), File(name: "b.jpg")];
        ColumnFilter filter = new(Key: FileListColumnCatalogue.FileName, Operator: FilterOperator.Is, Value: @"sub\a.jpg");
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [filter], nameOf: element => @"sub\" + element.ItemNameWithoutPath)), Is.EqualTo(new[] { "a.jpg" }));
    }

    [Test]
    public void TheCoordinatesColumn_IsEmptyWhenThereIsNoPosition()
    {
        DirectoryElement[] list = [File(name: "a.jpg", latitude: "47.5", longitude: "19.04"), File(name: "b.jpg")];
        ColumnFilter noPosition = new(Key: nameof(ElementAttribute.Coordinates), Operator: FilterOperator.IsEmpty, Value: string.Empty);
        Assert.That(Names(elements: FileListFilter.Apply(elements: list, filters: [noPosition])), Is.EqualTo(new[] { "b.jpg" }));
    }

    [Test]
    public void CoordinateLinks_AlwaysUseTheDotAndTheGivenText()
    {
        Assert.That(CoordinateLinks.Build(link: CoordinateLink.Google, latitude: "47.5", longitude: "-19.04"), Is.EqualTo("https://www.google.com/maps/search/?api=1&query=47.5%2C-19.04"));
        Assert.That(CoordinateLinks.Build(link: CoordinateLink.Bing, latitude: "47.5", longitude: "-19.04"), Is.EqualTo("https://www.bing.com/maps/default.aspx?cp=47.5~-19.04&lvl=16&style=r"));
        Assert.That(CoordinateLinks.Build(link: CoordinateLink.GeoNamesMaps, latitude: "47.5", longitude: "-19.04"), Is.EqualTo("https://www.geonames.org/maps/google_47.5_-19.04.html"));
        Assert.That(CoordinateLinks.Build(link: CoordinateLink.WeGoHere, latitude: "47.5", longitude: "-19.04"), Is.EqualTo("https://wego.here.com/location/?map=47.5,-19.04,16"));
        Assert.That(CoordinateLinks.Build(link: CoordinateLink.OpenStreetMap, latitude: "47.5", longitude: "-19.04"), Is.EqualTo("https://www.openstreetmap.org/?mlat=47.5&mlon=-19.04#map=16/47.5/-19.04"));
        string api = CoordinateLinks.Build(link: CoordinateLink.GeoNamesApi, latitude: "47.5", longitude: "-19.04");
        Assert.That(api, Does.StartWith("http://api.geonames.org/findNearbyPlaceNameJSON?formatted=true&lat=47.5&lng=-19.04"));
        Assert.That(api, Does.EndWith("&password=any"));
    }

    [Test]
    public void RemoveCachedData_OnlyReportsRemovedWhenARowMatchedTheFilesPosition()
    {
        DataTable original = HelperVariables.DTToponomySessionData;
        try
        {
            DataTable session = new();
            session.Columns.Add(columnName: "lat");
            session.Columns.Add(columnName: "lng");
            _ = session.Rows.Add("10", "20");
            HelperVariables.DTToponomySessionData = session;

            DirectoryElement elsewhere = File(name: "a.jpg", latitude: "1", longitude: "2");
            Assert.That(CachedDataRemover.Remove(files: [elsewhere]), Is.False, message: "a table with rows is not the same as the file's rows being there");
            Assert.That(session.Rows, Has.Count.EqualTo(1));

            DirectoryElement matching = File(name: "b.jpg", latitude: "10", longitude: "20");
            Assert.That(CachedDataRemover.Remove(files: [matching]), Is.True);
            Assert.That(session.Rows, Has.Count.EqualTo(0));
        }
        finally
        {
            HelperVariables.DTToponomySessionData = original;
        }
    }

    [Test]
    public void TheComparerSortsTheNameColumnByTheNameShown()
    {
        DirectoryElement a = File(name: "a.jpg");
        DirectoryElement b = File(name: "b.jpg");
        DirectoryElementComparer byShown = new(attribute: null, ascending: true, nameOf: element => element.ItemNameWithoutPath == "a.jpg" ? @"z\a.jpg" : @"b.jpg");
        Assert.That(new[] { a, b }.OrderBy(keySelector: element => element, comparer: byShown).Select(selector: element => element.ItemNameWithoutPath), Is.EqualTo(new[] { "b.jpg", "a.jpg" }));
    }
}
