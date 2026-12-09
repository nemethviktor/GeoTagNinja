using GeoTagNinja.Helpers.Geo;
using NUnit.Framework;
using System.Globalization;
using System.Threading;

namespace GeoTagNinja.Tests;

/// <summary>
///     The range and text rules for the map's position boxes, under every culture in <see cref="Cultures.All" />. A
///     comma-decimal PC must read "47.5" and "47,5" alike and never turn a typed position into something else.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class MapPositionTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public MapPositionTests(string cultureName)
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

    [TestCase(190.0, -170.0)]
    [TestCase(-190.0, 170.0)]
    [TestCase(180.0, 180.0)]
    [TestCase(-180.0, -180.0)]
    [TestCase(540.0, 180.0)]
    [TestCase(360.0, 0.0)]
    [TestCase(-360.0, 0.0)]
    [TestCase(12.3456789, 12.345679)]
    public void WrapLongitude_GoesRoundTheWorld(double input,
                                                double expected)
    {
        Assert.That(MapPosition.WrapLongitude(longitude: input), Is.EqualTo(expected));
    }

    [TestCase(95.0, 90.0)]
    [TestCase(-95.0, -90.0)]
    [TestCase(47.5071234, 47.507123)]
    public void ClampLatitude_StopsAtThePoles(double input,
                                               double expected)
    {
        Assert.That(MapPosition.ClampLatitude(latitude: input), Is.EqualTo(expected));
    }

    [TestCase("47.5071", "19.0456", true, 47.5071, 19.0456)]
    [TestCase("47,5071", "19,0456", true, 47.5071, 19.0456)]
    [TestCase(" -33.85 ", "151.2", true, -33.85, 151.2)]
    [TestCase("47.5", "200", true, 47.5, -160.0)] // a longitude wraps
    [TestCase("95", "10", false, 0.0, 0.0)] // a latitude does not
    [TestCase("abc", "10", false, 0.0, 0.0)]
    [TestCase("", "10", false, 0.0, 0.0)]
    [TestCase("10", null, false, 0.0, 0.0)]
    [TestCase("NaN", "10", false, 0.0, 0.0)]
    public void TryParse_ReadsTypedText_WhateverTheCulture(string lat,
                                                            string lng,
                                                            bool ok,
                                                            double expectedLat,
                                                            double expectedLng)
    {
        bool result = MapPosition.TryParse(latitudeText: lat, longitudeText: lng, latitude: out double la, longitude: out double lo);

        Assert.That(result, Is.EqualTo(ok));
        if (ok)
        {
            Assert.That(la, Is.EqualTo(expectedLat));
            Assert.That(lo, Is.EqualTo(expectedLng));
        }
    }

    [Test]
    public void Format_IsInvariant()
    {
        Assert.That(MapPosition.Format(value: 47.5071), Is.EqualTo("47.5071"));
        Assert.That(MapPosition.Format(value: -0.5), Is.EqualTo("-0.5"));
    }

    [TestCase(null, null, false)]
    [TestCase(0.0, 0.0, false)]
    [TestCase(95.0, 10.0, false)]
    [TestCase(0.0, 10.0, true)]
    [TestCase(47.5, 19.0, true)]
    public void IsUsable_RejectsMissingAndZeroZero(double? lat,
                                                   double? lng,
                                                   bool expected)
    {
        Assert.That(MapPosition.IsUsable(latitude: lat, longitude: lng), Is.EqualTo(expected));
    }
}
