using GeoTagNinja.Helpers.Exif;
using NUnit.Framework;
using System.Globalization;
using System.Threading;

namespace GeoTagNinja.Tests;

/// <summary>
///     The extras of the edit dialog's Location tab under every culture: the compass and pasting a latitude/longitude
///     pair, which must read the pair however the user's culture writes decimals and separates lists (and the invariant
///     form too, since coordinates are usually copied from the web).
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class EditLocationTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public EditLocationTests(string cultureName)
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

    [TestCase(0.0, 0)]
    [TestCase(90.0, 4)]
    [TestCase(180.0, 8)]
    [TestCase(270.0, 12)]
    [TestCase(359.0, 0)]
    [TestCase(360.0, 0)]
    [TestCase(11.0, 0)]
    [TestCase(12.0, 1)]
    public void CompassPointIsTheNearestOfSixteen(double degrees,
                                                  int expected)
    {
        Assert.That(actual: EditLocation.CompassIndexFor(degrees: degrees), expression: Is.EqualTo(expected: expected));
    }

    [Test]
    public void CompassDegreesRoundTrip()
    {
        for (int index = 0; index < EditLocation.CompassPoints.Count; index++)
        {
            Assert.That(actual: EditLocation.CompassIndexFor(degrees: EditLocation.DegreesFor(compassIndex: index)), expression: Is.EqualTo(expected: index));
        }
    }

    [Test]
    public void InvariantPairIsReadInEveryCulture()
    {
        Assert.That(actual: EditLocation.TryParseCoordinatePair(text: "51.5,-0.12", latitude: out decimal lat, longitude: out decimal lng), expression: Is.True);
        Assert.That(actual: (lat, lng), expression: Is.EqualTo(expected: (51.5m, -0.12m)));
    }

    [Test]
    public void PairWrittenInTheUsersCultureIsRead()
    {
        // The pair as this culture would write it: its decimal separator, joined by its list separator.
        string separator = CultureInfo.CurrentCulture.TextInfo.ListSeparator;
        string text = 51.5m.ToString(provider: CultureInfo.CurrentCulture) + separator + " " + (-0.125m).ToString(provider: CultureInfo.CurrentCulture);

        Assert.That(actual: EditLocation.TryParseCoordinatePair(text: text, latitude: out decimal lat, longitude: out decimal lng), expression: Is.True, message: text);
        Assert.That(actual: (lat, lng), expression: Is.EqualTo(expected: (51.5m, -0.125m)), message: text);
    }

    [TestCase("")]
    [TestCase("hello")]
    [TestCase("12.5")]
    [TestCase("91,10")]
    [TestCase("10,181")]
    [TestCase("1,2,3")]
    public void NonsenseOrOutOfRangeIsNotAPair(string text)
    {
        Assert.That(actual: EditLocation.TryParseCoordinatePair(text: text, latitude: out _, longitude: out _), expression: Is.False);
    }
}
