using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace GeoTagNinja.Tests;

/// <summary>
///     Importing GeoSetter's favourites and the case-insensitive name lookup, under every
///     culture in <see cref="Cultures.All" />. A wrong answer here saves a favourite in the wrong place or wipes what the
///     user typed, and the numbers are text ("47.5071"), so a comma-decimal locale is the risk.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class GeoSetterFavouriteTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;
    private HashSet<Favourite> _originalFavourites;

    public GeoSetterFavouriteTests(string cultureName)
    {
        _culture = new CultureInfo(name: cultureName);
    }

    [SetUp]
    public void SetUp()
    {
        _originalCulture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = _culture;
        _originalFavourites = HelperVariables.Favourites;
        HelperVariables.Favourites = [];
    }

    [TearDown]
    public void TearDown()
    {
        HelperVariables.Favourites = _originalFavourites;
        Thread.CurrentThread.CurrentCulture = _originalCulture;
    }

    private static Favourite Fav(string name,
                                 string altitude = "",
                                 string altitudeRef = "")
    {
        return new Favourite
        {
            FavouriteName = name, GPSLatitude = "47.5071", GPSLatitudeRef = "North", GPSLongitude = "19.0456",
            GPSLongitudeRef = "East", GPSAltitude = altitude, GPSAltitudeRef = altitudeRef, Coordinates = "47.5071;19.0456"
        };
    }

    [Test]
    public void NameLookup_IgnoresLetterCase()
    {
        HelperVariables.Favourites = [Fav(name: "Paris")];
        Assert.That(Favourites.GetFavouriteByName(favouriteName: "paris"), Is.Not.Null);
        Assert.That(Favourites.GetFavouriteByName(favouriteName: " PARIS "), Is.Not.Null);
        Assert.That(Favourites.GetFavouriteByName(favouriteName: "Rome"), Is.Null);
    }

    private static XDocument GeoSetter(params string[] elements)
    {
        return XDocument.Parse(text: "<?xml version=\"1.0\"?><favorites><geosetterpositions>" + string.Concat(values: elements) +
                                     "</geosetterpositions></favorites>");
    }

    [Test]
    public void GeoSetterImport_ReadsEverything_WithoutTheCulture()
    {
        XDocument doc = GeoSetter(
            "<pos name=\"Café München\" lat=\"-33.8567\" lng=\"151.2153\" alt=\"12.5\" radius=\"250\" autoassign=\"1\" snap=\"1\" tz=\"Australia/Sydney\" ctrycode=\"AUS\" ctry=\"Australia\" state=\"NSW\" city=\"Sydney\" subloc=\"Circular Quay\" />");

        Favourite f = Favourites.ParseGeoSetterFavourites(doc: doc, skipped: out int skipped).Single();

        Assert.That(skipped, Is.Zero);
        Assert.That(f.FavouriteName, Is.EqualTo("Café München")); // not re-encoded through the ANSI code page
        Assert.That(f.GPSLatitude, Is.EqualTo("-33.8567"));
        Assert.That(f.GPSLatitudeRef, Is.EqualTo("South"));
        Assert.That(f.GPSLongitude, Is.EqualTo("151.2153"));
        Assert.That(f.GPSLongitudeRef, Is.EqualTo("East"));
        Assert.That(f.Coordinates, Is.EqualTo("-33.8567;151.2153"));
        Assert.That(f.GPSAltitude, Is.EqualTo("12.5")); // decimals kept, it used to read as 0
        Assert.That(f.GPSAltitudeRef, Is.EqualTo("Above Sea Level"));
        Assert.That(f.Radius, Is.EqualTo(250));
        Assert.That(f.AutoAssign && f.Snap, Is.True);
        Assert.That(f.TimeZoneId, Is.EqualTo("Australia/Sydney"));
        Assert.That(f.City, Is.EqualTo("Sydney"));
    }

    [TestCase("0", "Above Sea Level")]
    [TestCase("-10", "Below Sea Level")]
    [TestCase("1", "Above Sea Level")]
    public void GeoSetterImport_AltitudeReference_IsRightAtSeaLevel(string alt,
                                                                    string expected)
    {
        Favourite f = Favourites.ParseGeoSetterFavourites(
            doc: GeoSetter($"<pos name=\"x\" lat=\"1\" lng=\"2\" alt=\"{alt}\" />"), skipped: out _).Single();
        Assert.That(f.GPSAltitudeRef, Is.EqualTo(expected));
    }

    [Test]
    public void GeoSetterImport_NoAltitude_StaysBlank_AndBadEntriesAreSkippedNotPutAtZeroZero()
    {
        XDocument doc = GeoSetter(
            "<pos name=\"NoAlt\" lat=\"1\" lng=\"2\" />",
            "<pos name=\"NoLat\" lng=\"2\" />",
            "<pos name=\"Garbage\" lat=\"abc\" lng=\"2\" />",
            "<pos name=\"Comma\" lat=\"47,5\" lng=\"19,0\" />",
            "<pos name=\"OutOfRange\" lat=\"95\" lng=\"2\" />",
            "<pos name=\"  \" lat=\"1\" lng=\"2\" />",
            "<pos lat=\"1\" lng=\"2\" />");

        List<Favourite> result = Favourites.ParseGeoSetterFavourites(doc: doc, skipped: out int skipped);

        Assert.That(result.Select(selector: f => f.FavouriteName), Is.EqualTo(new[] { "NoAlt" }));
        Assert.That(result[index: 0].GPSAltitude, Is.Empty);
        Assert.That(result[index: 0].GPSAltitudeRef, Is.Empty);
        Assert.That(skipped, Is.EqualTo(6));
    }

    [Test]
    public void GeoSetterImport_Merge_ReplacesSameNameCaseInsensitively_AndKeepsKeywords()
    {
        Favourite mine = Fav(name: "Paris");
        mine.Keywords = ["holiday"];
        Favourite other = Fav(name: "Rome");
        HashSet<Favourite> set = [mine, other];

        Favourite imported = Fav(name: "PARIS");
        imported.City = "Paris";
        Favourites.MergeImported(existing: set, imported: [imported, Fav(name: "Berlin")]);

        Assert.That(set.Select(selector: f => f.FavouriteName), Is.EquivalentTo(new[] { "PARIS", "Rome", "Berlin" }));
        Assert.That(set.Single(predicate: f => f.FavouriteName == "PARIS").Keywords, Is.EqualTo(new[] { "holiday" }));
    }
}
