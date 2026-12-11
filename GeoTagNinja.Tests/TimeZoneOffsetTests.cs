using GeoTagNinja.Helpers.Localisation;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

/// <summary>The track import takes its time offset out of the time zone drop-down's text.</summary>
[TestFixture]
public class TimeZoneOffsetTests
{
    [TestCase(arg1: "(+01:00/+02:00) # (UTC+01:00) Berlin", arg2: false, ExpectedResult = "+01:00")]
    [TestCase(arg1: "(+01:00/+02:00) # (UTC+01:00) Berlin", arg2: true, ExpectedResult = "+02:00")]
    [TestCase(arg1: "(-05:00/-04:00) # Eastern", arg2: true, ExpectedResult = "-04:00")]
    [TestCase(arg1: "(+05:30/+05:30) # India", arg2: false, ExpectedResult = "+05:30")]
    [TestCase(arg1: "", arg2: false, ExpectedResult = "")]
    [TestCase(arg1: null, arg2: true, ExpectedResult = "")]
    [TestCase(arg1: "Europe/London", arg2: false, ExpectedResult = "")]
    public string OffsetFromChoice_ReadsTheStandardOrDaylightOffset(string arg1,
                                                                    bool arg2)
    {
        return TimeZones.OffsetFromChoice(choice: arg1, useDaylightSaving: arg2);
    }

    [Test]
    public void EveryEntryTheAppBuildsHasAnOffset()
    {
        foreach (string entry in TimeZones.GetTimeZones())
        {
            if (entry.Length == 0)
            {
                continue;
            }

            Assert.That(actual: TimeZones.OffsetFromChoice(choice: entry, useDaylightSaving: false), Does.Match(@"^[+-]\d\d:\d\d$"), message: entry);
            Assert.That(actual: TimeZones.OffsetFromChoice(choice: entry, useDaylightSaving: true), Does.Match(@"^[+-]\d\d:\d\d$"), message: entry);
        }
    }
}
