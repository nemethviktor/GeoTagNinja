using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     Editing the favourites list, importing GeoSetter's favourites and using a favourite on a photo, under every
///     culture in <see cref="Cultures.All" />. A wrong answer here saves a favourite in the wrong place or wipes what the
///     user typed, and the numbers are text ("47.5071"), so a comma-decimal locale is the risk.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class FavouriteEditingTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;
    private HashSet<Favourite> _originalFavourites;

    public FavouriteEditingTests(string cultureName)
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

    // ---- name lookup ------------------------------------------------------------------------------------------

    [Test]
    public void Lookup_ByName_IgnoresCase()
    {
        Favourite paris = Fav(name: "Paris");
        _ = HelperVariables.Favourites.Add(item: paris);

        Assert.That(Favourites.GetFavouriteByName(favouriteName: "pARIS"), Is.SameAs(paris));
        Assert.That(Favourites.GetFavouriteByName(favouriteName: "  Paris "), Is.SameAs(paris));
        Assert.That(Favourites.GetFavouriteByName(favouriteName: "Rome"), Is.Null);
        Assert.That(Favourites.GetFavouriteByName(favouriteName: null), Is.Null);

        Favourites.RemoveFavouriteByName(favouriteName: "PARIS");
        Assert.That(HelperVariables.Favourites, Is.Empty);
    }

    [Test]
    public void Lookup_TurkishCapitalI_IsStillOrdinal()
    {
        // under a Turkish culture "I".ToLower() is dotless, so a culture-sensitive match would miss "Istanbul".
        _ = HelperVariables.Favourites.Add(item: Fav(name: "Istanbul"));
        Assert.That(Favourites.GetFavouriteByName(favouriteName: "istanbul"), Is.Not.Null);
    }

    // ---- accepting an edit ------------------------------------------------------------------------------------

    [Test]
    public void TryAccept_BlankOrTakenName_IsRefusedAndChangesNothing()
    {
        Favourite a = Fav(name: "Paris");
        Favourite b = Fav(name: "Rome");
        List<Favourite> all = [a, b];

        FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: b);
        draft.Name = "   ";
        Assert.That(FavouriteEditing.TryAccept(target: b, draft: draft, all: all), Is.EqualTo(FavouriteProblem.NameBlank));

        draft.Name = "pARIS";
        draft.City = "ignored";
        Assert.That(FavouriteEditing.TryAccept(target: b, draft: draft, all: all), Is.EqualTo(FavouriteProblem.NameTaken));
        Assert.That(b.FavouriteName, Is.EqualTo("Rome"));
        Assert.That(b.City, Is.Null.Or.Empty);

        // keeping its own name, in another case, is fine
        draft.Name = "ROME";
        Assert.That(FavouriteEditing.TryAccept(target: b, draft: draft, all: all), Is.EqualTo(FavouriteProblem.None));
        Assert.That(b.FavouriteName, Is.EqualTo("ROME"));
    }

    [TestCase("12.5", "Above Sea Level")]
    [TestCase("0", "Above Sea Level")]
    [TestCase("-5", "Below Sea Level")]
    public void TryAccept_NewAltitude_SetsTheSeaLevelReference(string typed,
                                                              string expectedRef)
    {
        Favourite favourite = Fav(name: "x", altitude: "100", altitudeRef: "Above Sea Level");
        FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: favourite);
        draft.Altitude = typed;

        Assert.That(FavouriteEditing.TryAccept(target: favourite, draft: draft, all: [favourite]), Is.EqualTo(FavouriteProblem.None));
        Assert.That(favourite.GPSAltitudeRef, Is.EqualTo(expectedRef));
        Assert.That(double.Parse(s: favourite.GPSAltitude, provider: CultureInfo.InvariantCulture),
            Is.EqualTo(double.Parse(s: typed, provider: CultureInfo.InvariantCulture)));
    }

    [Test]
    public void TryAccept_UnchangedAltitude_KeepsTheReference_AndBlankClearsBoth()
    {
        // a below-sea-level favourite saved without touching the altitude must stay below sea level
        Favourite favourite = Fav(name: "Dead Sea", altitude: "-430", altitudeRef: "Below Sea Level");
        FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: favourite);
        Assert.That(FavouriteEditing.TryAccept(target: favourite, draft: draft, all: [favourite]), Is.EqualTo(FavouriteProblem.None));
        Assert.That(favourite.GPSAltitudeRef, Is.EqualTo("Below Sea Level"));
        Assert.That(favourite.GPSAltitude, Is.EqualTo("-430"));

        draft.Altitude = "";
        Assert.That(FavouriteEditing.TryAccept(target: favourite, draft: draft, all: [favourite]), Is.EqualTo(FavouriteProblem.None));
        Assert.That(favourite.GPSAltitude, Is.Empty);
        Assert.That(favourite.GPSAltitudeRef, Is.Empty);
    }

    [Test]
    public void TryAccept_AltitudeThatIsNotANumber_IsRefused()
    {
        Favourite favourite = Fav(name: "x", altitude: "10", altitudeRef: "Above Sea Level");
        FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: favourite);
        draft.Altitude = "high";
        draft.City = "Nowhere";

        Assert.That(FavouriteEditing.TryAccept(target: favourite, draft: draft, all: [favourite]), Is.EqualTo(FavouriteProblem.AltitudeInvalid));
        Assert.That(favourite.City, Is.Null.Or.Empty);
        Assert.That(favourite.GPSAltitude, Is.EqualTo("10"));
    }

    [Test]
    public void TryAccept_SnapNeedsAutoAssign_NegativeRadiusIsZero_KeywordsAreTidied()
    {
        Favourite favourite = Fav(name: "x");
        FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: favourite);
        draft.Snap = true;
        draft.AutoAssign = false;
        draft.Radius = -4;
        draft.Keywords = ["Park", " Park ", "river", ""];

        _ = FavouriteEditing.TryAccept(target: favourite, draft: draft, all: [favourite]);

        Assert.That(favourite.Snap, Is.False);
        Assert.That(favourite.Radius, Is.Zero);
        Assert.That(favourite.Keywords, Is.EquivalentTo(new[] { "Park", "river" }).IgnoreCase);
    }

    [Test]
    public void Duplicate_GetsAFreeName_AndCopiesKeywordsApart()
    {
        Favourite original = Fav(name: "Paris");
        original.Keywords = ["a"];
        List<Favourite> all = [original];

        Favourite copy = FavouriteEditing.Duplicate(source: original, all: all);
        all.Add(item: copy);
        Favourite third = FavouriteEditing.Duplicate(source: original, all: all);

        Assert.That(copy.FavouriteName, Is.EqualTo("Paris (2)"));
        Assert.That(third.FavouriteName, Is.EqualTo("Paris (3)"));
        copy.Keywords.Add(item: "b");
        Assert.That(original.Keywords, Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void DescribePosition_IsInvariant_WhateverTheCulture()
    {
        Assert.That(FavouriteEditing.DescribePosition(favourite: Fav(name: "x")), Is.EqualTo("47.5071; 19.0456"));
        Assert.That(FavouriteEditing.DescribePosition(favourite: null), Is.Empty);
    }

    // ---- saving the list --------------------------------------------------------------------------------------

    [Test]
    public void Commit_ReplacesTheLiveSet_AndPutsItBackWhenSavingFails()
    {
        Favourite old = Fav(name: "Old");
        _ = HelperVariables.Favourites.Add(item: old);
        List<Favourite> working = [Fav(name: "New1"), Fav(name: "New2")];

        FavouriteEditing.Commit(live: HelperVariables.Favourites, working: working, persist: () => { });
        Assert.That(HelperVariables.Favourites.Select(selector: f => f.FavouriteName), Is.EquivalentTo(new[] { "New1", "New2" }));

        _ = Assert.Throws<InvalidOperationException>(code: () => FavouriteEditing.Commit(live: HelperVariables.Favourites,
            working: [Fav(name: "Never")], persist: () => throw new InvalidOperationException()));
        Assert.That(HelperVariables.Favourites.Select(selector: f => f.FavouriteName), Is.EquivalentTo(new[] { "New1", "New2" }));
    }

    // ---- GeoSetter import -------------------------------------------------------------------------------------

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

    // ---- using a favourite on a photo ------------------------------------------------------------------------

    private static DirectoryElement File(string name = "a.jpg")
    {
        return new DirectoryElement(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\photos\" + name);
    }

    private static void Set(DirectoryElement de,
                            ElementAttribute attribute,
                            string value)
    {
        de.SetAttributeValueAnyType(attribute: attribute, value: value, version: DirectoryElement.AttributeVersion.Original,
            isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
    }

    private static string Staged(DirectoryElement de,
                                 ElementAttribute attribute)
    {
        return de.HasSpecificAttributeWithVersion(attribute: attribute, version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite)
            ? de.GetAttributeValueAsString(attribute: attribute, notFoundValue: "<none>", context: ValueFormatContext.RoundTrip)
            : "<none>";
    }

    [Test]
    public void FromPhoto_FolderOrPhotoWithoutPosition_IsNull_AndAPhotoGetsAUniqueName()
    {
        DirectoryElement folder = new(itemNameWithoutPath: "d", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\d");
        Assert.That(FavouriteEditing.FromPhoto(directoryElement: folder, all: []), Is.Null);
        Assert.That(FavouriteEditing.FromPhoto(directoryElement: File(), all: []), Is.Null);

        DirectoryElement photo = File(name: "pic.jpg");
        Set(de: photo, attribute: ElementAttribute.GPSLatitude, value: "47.5071");
        Set(de: photo, attribute: ElementAttribute.GPSLatitudeRef, value: "North");
        Set(de: photo, attribute: ElementAttribute.GPSLongitude, value: "19.0456");
        Set(de: photo, attribute: ElementAttribute.GPSLongitudeRef, value: "East");
        Set(de: photo, attribute: ElementAttribute.City, value: "Budapest");

        Favourite one = FavouriteEditing.FromPhoto(directoryElement: photo, all: [Fav(name: "budapest")]);
        Assert.That(one, Is.Not.Null);
        Assert.That(one.FavouriteName, Is.EqualTo("Budapest (2)"));
        Assert.That(one.GPSLatitude, Is.EqualTo("47.5071"));
    }

    [Test]
    public void SaveFromPhoto_KeepsWhatAPhotoCannotTell_AndRefusesFolders()
    {
        DirectoryElement photo = File(name: "pic.jpg");
        Set(de: photo, attribute: ElementAttribute.GPSLatitude, value: "10.5");
        Set(de: photo, attribute: ElementAttribute.GPSLatitudeRef, value: "North");
        Set(de: photo, attribute: ElementAttribute.GPSLongitude, value: "20.25");
        Set(de: photo, attribute: ElementAttribute.GPSLongitudeRef, value: "East");

        Favourite existing = Fav(name: "Home");
        existing.Radius = 300;
        existing.AutoAssign = true;
        existing.Snap = true;
        existing.TimeZoneId = "Europe/Budapest";
        existing.Keywords = ["family"];

        Favourite saved = FavouriteEditing.SaveFromPhoto(directoryElement: photo, name: " Home ", existing: existing);
        Assert.That(saved.FavouriteName, Is.EqualTo("Home"));
        Assert.That(saved.GPSLatitude, Is.EqualTo("10.5")); // the photo's position, not the old one
        Assert.That(saved.Radius, Is.EqualTo(300));
        Assert.That(saved.AutoAssign && saved.Snap, Is.True);
        Assert.That(saved.TimeZoneId, Is.EqualTo("Europe/Budapest"));
        Assert.That(saved.Keywords, Is.EqualTo(new[] { "family" }));
        saved.Keywords.Add(item: "x");
        Assert.That(existing.Keywords, Is.EqualTo(new[] { "family" })); // a copy, not shared

        DirectoryElement folder = new(itemNameWithoutPath: "d", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\d");
        Assert.That(FavouriteEditing.SaveFromPhoto(directoryElement: folder, name: "x", existing: null), Is.Null);
    }

    [Test]
    public void ApplyToElement_StagesPositionAndNames_AndLeavesFoldersAlone()
    {
        Favourite fav = Fav(name: "Budapest", altitude: "120", altitudeRef: "Above Sea Level");
        fav.City = "Budapest";
        fav.CountryCode = "HUN";

        DirectoryElement photo = File();
        Assert.That(FavouriteEditing.ApplyToElement(favourite: fav, directoryElement: photo), Is.True);
        Assert.That(Staged(de: photo, attribute: ElementAttribute.GPSLatitude), Is.EqualTo("47.5071"));
        Assert.That(Staged(de: photo, attribute: ElementAttribute.GPSLongitudeRef), Is.EqualTo("East"));
        Assert.That(Staged(de: photo, attribute: ElementAttribute.GPSAltitude), Is.EqualTo("120"));
        Assert.That(Staged(de: photo, attribute: ElementAttribute.City), Is.EqualTo("Budapest"));

        DirectoryElement folder = new(itemNameWithoutPath: "d", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\d");
        Assert.That(FavouriteEditing.ApplyToElement(favourite: fav, directoryElement: folder), Is.False);
        Assert.That(FavouriteEditing.ApplyToElement(favourite: Fav(name: "broken").Also(action: f => f.GPSLatitude = "abc"), directoryElement: File(name: "b.jpg")), Is.False);
    }

    [Test]
    public void ApplyToElement_NoAltitude_DoesNotStageOne()
    {
        DirectoryElement photo = File();
        Assert.That(FavouriteEditing.ApplyToElement(favourite: Fav(name: "x"), directoryElement: photo), Is.True);
        Assert.That(Staged(de: photo, attribute: ElementAttribute.GPSAltitude), Is.EqualTo("<none>"));
    }

    [Test]
    public void AutoAssign_StagesOnlyInsideTheRadius_AndOnlyWhenTheFileHasNoEditsOfItsOwn()
    {
        Favourite fav = Fav(name: "Parliament");
        fav.Radius = 500;
        fav.AutoAssign = true;
        fav.City = "Budapest";

        DirectoryElement inside = File(name: "in.jpg");
        Set(de: inside, attribute: ElementAttribute.GPSLatitude, value: "47.5072");
        Set(de: inside, attribute: ElementAttribute.GPSLatitudeRef, value: "North");
        Set(de: inside, attribute: ElementAttribute.GPSLongitude, value: "19.0457");
        Set(de: inside, attribute: ElementAttribute.GPSLongitudeRef, value: "East");

        DirectoryElement outside = File(name: "out.jpg");
        Set(de: outside, attribute: ElementAttribute.GPSLatitude, value: "48.8566");
        Set(de: outside, attribute: ElementAttribute.GPSLatitudeRef, value: "North");
        Set(de: outside, attribute: ElementAttribute.GPSLongitude, value: "2.3522");
        Set(de: outside, attribute: ElementAttribute.GPSLongitudeRef, value: "East");

        Assert.That(FavouriteAutoAssign.TryApply(directoryElement: inside, favourites: [fav]), Is.True);
        Assert.That(Staged(de: inside, attribute: ElementAttribute.City), Is.EqualTo("Budapest"));
        Assert.That(Staged(de: inside, attribute: ElementAttribute.GPSLatitude), Is.EqualTo("<none>")); // Snap is off

        Assert.That(FavouriteAutoAssign.TryApply(directoryElement: outside, favourites: [fav]), Is.False);

        // a second run changes nothing, and a file the user has edited is left alone
        Assert.That(FavouriteAutoAssign.TryApply(directoryElement: inside, favourites: [fav]), Is.False);
    }
}

internal static class FavouriteTestExtensions
{
    internal static T Also<T>(this T value,
                              Action<T> action)
    {
        action(value);
        return value;
    }
}
