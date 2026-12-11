using GeoTagNinja.Helpers.API;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

[TestFixture]
public class GeoNamesStatusMessageTests
{
    [Test]
    public void ErrorReply_YieldsGeoNamesOwnMessage()
    {
        Assert.That(actual: GeoNamesToponomyExtractor.StatusMessageOf(content: "{\"status\":{\"message\":\"user does not exist.\",\"value\":10}}"),
                    expression: Is.EqualTo(expected: "user does not exist."));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("<html>not json</html>")]
    [TestCase("{\"geonames\":[]}")]
    public void NotAnErrorReply_YieldsNull(string content)
    {
        Assert.That(actual: GeoNamesToponomyExtractor.StatusMessageOf(content: content), expression: Is.Null);
    }
}
