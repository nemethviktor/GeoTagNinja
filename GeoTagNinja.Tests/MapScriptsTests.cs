using GeoTagNinja.Helpers.Map;
using NUnit.Framework;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace GeoTagNinja.Tests;

/// <summary>
///     The JavaScript the map page is sent (<see cref="MapScripts" />) and the page's own start-view line. Numbers go
///     into JavaScript source, so a culture that writes "47,9" instead of "47.9" would turn one coordinate into two
///     arguments and silently break the map; every locale must give the same text.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class MapScriptsTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public MapScriptsTests(string cultureName)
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

    [Test]
    public void ShowMarkers_WritesCoordinatesWithADecimalPoint_InEveryCulture()
    {
        string script = MapScripts.ShowMarkers(
            coordinates: [(47.91943, 106.917572), (-33.893217, 151.199341)],
            recenter: false,
            retainedZoom: null);

        Assert.That(script, Does.Contain(expected: "[47.91943, 106.917572], [-33.893217, 151.199341]"));
    }

    [Test]
    public void Recenter_FitsTheBoundsOfAllPositions_CappedAtZoom18()
    {
        string script = MapScripts.Recenter(
            coordinates: new List<(double lat, double lng)> { (10.5, 20.5), (12.5, 18.5) },
            retainedZoom: null);

        Assert.That(script, Is.EqualTo(expected: "map.fitBounds([[10.5, 18.5], [12.5, 20.5]], {padding: [50, 50], maxZoom: 18});"));
    }

    [Test]
    public void Recenter_KeepsTheRetainedZoom_AndPansToTheCentre()
    {
        string script = MapScripts.Recenter(
            coordinates: new List<(double lat, double lng)> { (10.5, 20.5), (12.5, 18.5) },
            retainedZoom: 7);

        Assert.That(script, Is.EqualTo(expected: "map.setView([11.5, 19.5], 7);"));
    }

    [Test]
    public void ShowMarkers_WithNoPositions_ClearsMarkersAndDoesNotMoveTheMap()
    {
        string script = MapScripts.ShowMarkers(coordinates: [], recenter: true, retainedZoom: null);

        Assert.That(script, Does.Contain(expected: "clearLayers"));
        Assert.That(script, Does.Not.Contain(expected: "fitBounds"));
        Assert.That(script, Does.Not.Contain(expected: "setView"));
    }
}
