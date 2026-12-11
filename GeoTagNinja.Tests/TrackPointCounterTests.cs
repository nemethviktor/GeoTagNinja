using GeoTagNinja.Helpers.Exif;
using NUnit.Framework;
using System.IO;

namespace GeoTagNinja.Tests;

/// <summary>An export with no points must not be reported as completed.</summary>
[TestFixture]
public class TrackPointCounterTests
{
    private string _file;

    [SetUp]
    public void SetUp() => _file = Path.Combine(path1: Path.GetTempPath(), path2: "gtn_track_" + Path.GetRandomFileName());

    [TearDown]
    public void TearDown()
    {
        if (File.Exists(path: _file))
        {
            File.Delete(path: _file);
        }
    }

    [Test]
    public void MissingFile_IsZero() => Assert.That(TrackPointCounter.Count(trackFilePath: _file), Is.Zero);

    [Test]
    public void GpxWithoutPoints_IsZero()
    {
        File.WriteAllText(path: _file, contents: "<gpx><trk><trkseg>\n</trkseg></trk></gpx>");
        Assert.That(TrackPointCounter.Count(trackFilePath: _file), Is.Zero);
    }

    [Test]
    public void GpxPoints_AreCounted()
    {
        File.WriteAllText(path: _file, contents: "<trkseg><trkpt lat=\"1\" lon=\"2\"></trkpt><trkpt lat=\"3\" lon=\"4\"></trkpt></trkseg>");
        Assert.That(TrackPointCounter.Count(trackFilePath: _file), Is.EqualTo(expected: 2));
    }

    [Test]
    public void KmlPoints_AreCounted()
    {
        File.WriteAllText(path: _file, contents: "<gx:Track><when>a</when><gx:coord>1 2 0</gx:coord><gx:coord>3 4 0</gx:coord></gx:Track>");
        Assert.That(TrackPointCounter.Count(trackFilePath: _file), Is.EqualTo(expected: 2));
    }
}
