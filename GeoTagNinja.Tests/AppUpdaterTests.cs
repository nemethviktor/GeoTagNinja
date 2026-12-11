using GeoTagNinja.Helpers.Update;
using NUnit.Framework;
using System.IO;

namespace GeoTagNinja.Tests;

[TestFixture]
public class AppUpdaterTests
{
    [Test]
    public void Manifest_WithVersionAndHttpsUrl_IsRead()
    {
        UpdateOffer offer = AppUpdater.ParseOffer(json: "{\"version\":\"2.0.9900.0\",\"url\":\"https://github.com/x/y/releases/download/b9900/GeoTagNinja_Setup.msi\",\"changelog\":\"z\"}");
        Assert.That(actual: offer, expression: Is.Not.Null);
        Assert.That(actual: offer.Version.Build, expression: Is.EqualTo(expected: 9900));
        Assert.That(actual: offer.DownloadUrl.Host, expression: Is.EqualTo(expected: "github.com"));
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("{\"version\":\"2.0.9900.0\"}")]
    [TestCase("{\"url\":\"https://a.b/c.msi\"}")]
    [TestCase("{\"version\":\"2.0.9900.0\",\"url\":\"http://a.b/c.msi\"}")]
    [TestCase("{\"version\":\"2.0.9900.0\",\"url\":\"file:///c:/x.msi\"}")]
    [TestCase("{\"version\":\"banana\",\"url\":\"https://a.b/c.msi\"}")]
    public void Manifest_NotUsable_IsRefused(string json)
    {
        Assert.That(actual: AppUpdater.ParseOffer(json: json), expression: Is.Null);
    }

    [TestCase(9841, 9842, true)]
    [TestCase(9841, 9841, false)]
    [TestCase(9841, 0, false)]
    [TestCase(9841, 9800, false)]
    public void OnlyANewerBuildIsOffered(int installed,
                                         int offered,
                                         bool expected)
    {
        Assert.That(actual: AppUpdater.IsNewer(installedBuild: installed, offeredBuild: offered), expression: Is.EqualTo(expected: expected));
    }

    [Test]
    public void OnlyAnOleFileLooksLikeAnMsi()
    {
        string msi = Path.GetTempFileName();
        string html = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path: msi, bytes: [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0]);
            File.WriteAllText(path: html, contents: "<html>Not found</html>");
            Assert.That(actual: AppUpdater.LooksLikeMsi(path: msi), expression: Is.True);
            Assert.That(actual: AppUpdater.LooksLikeMsi(path: html), expression: Is.False);
            Assert.That(actual: AppUpdater.LooksLikeMsi(path: msi + ".missing"), expression: Is.False);
        }
        finally
        {
            File.Delete(path: msi);
            File.Delete(path: html);
        }
    }
}
