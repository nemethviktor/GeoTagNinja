using GeoTagNinja.Helpers.Map;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

[TestFixture]
public class MapTrackScriptTests
{
    [Test]
    public void Track_BecomesAPolylineWithInvariantNumbers()
    {
        string script = MapScripts.ShowTrack(points: [(47.5, 19.04), (47.51, 19.06)]);
        Assert.That(actual: script, expression: Does.Contain(expected: "[[47.5, 19.04], [47.51, 19.06]]"));
        Assert.That(actual: script, expression: Does.Contain(expected: "L.polyline"));
    }

    [Test]
    public void NoPoints_OnlyClearsTheLine()
    {
        string script = MapScripts.ShowTrack(points: []);
        Assert.That(actual: script, expression: Does.Contain(expected: "var points = [];"));
        Assert.That(actual: script, expression: Does.Contain(expected: "trackLayer.clearLayers()"));
    }
}
