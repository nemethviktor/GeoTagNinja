using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using NUnit.Framework;
using System.Linq;
using System.Text;

namespace GeoTagNinja.Tests;

/// <summary>
///     The IPTC-IIM rules of the write path: field sizes are in bytes and only the IPTC copy is cut, and the text is
///     declared UTF-8 (without it ExifTool, run as the app runs it, stores "Zürich" double-encoded). Verified against
///     ExifTool 13.68; see tag-audit.md.
/// </summary>
[TestFixture]
public class IptcWriteRulesTests
{
    [TestCase("IPTC:City", 32)]
    [TestCase("City", 32)]
    [TestCase("IPTC:Category", 3)]
    [TestCase("IPTC:Caption-Abstract", 2000)]
    [TestCase("IPTC:Country-PrimaryLocationCode", 3)]
    [TestCase("Sub-location", 32)]
    public void IptcText_IsCutToTheIimLimit(string tag,
                                            int limit)
    {
        string cut = IptcWriteRules.Limit(tag: tag, value: new string(c: 'x', count: limit + 20));
        Assert.That(actual: cut, expression: Has.Length.EqualTo(expected: limit));
    }

    [TestCase("XMP-photoshop:City")]
    [TestCase("XMP-dc:Description")]
    [TestCase("EXIF:ImageDescription")]
    public void NonIptcText_IsNeverCut(string tag)
    {
        string value = new('x', 5000);
        Assert.That(actual: IptcWriteRules.Limit(tag: tag, value: value), expression: Is.EqualTo(expected: value));
        Assert.That(actual: IptcWriteRules.IsIptcTag(tag: tag), expression: Is.False);
    }

    /// <summary>The limit is in bytes: a character is never split, so 'ü' (2 bytes) leaves room for 16 in 32.</summary>
    [Test]
    public void TheLimitIsInBytes_AndNeverSplitsACharacter()
    {
        string cut = IptcWriteRules.Limit(tag: "IPTC:City", value: new string(c: 'ü', count: 40));
        Assert.That(actual: cut, expression: Is.EqualTo(expected: new string(c: 'ü', count: 16)));
        Assert.That(actual: Encoding.UTF8.GetByteCount(s: cut), expression: Is.LessThanOrEqualTo(expected: 32));

        // a surrogate pair (4 bytes) is kept whole or dropped whole
        string emoji = "😀";
        string cutEmoji = IptcWriteRules.Limit(tag: "IPTC:Category", value: emoji + emoji);
        Assert.That(actual: cutEmoji, expression: Is.Empty);
    }

    [Test]
    public void ShortText_AndEmpty_AreUnchanged()
    {
        Assert.That(actual: IptcWriteRules.Limit(tag: "IPTC:City", value: "Zürich"), expression: Is.EqualTo(expected: "Zürich"));
        Assert.That(actual: IptcWriteRules.Limit(tag: "IPTC:City", value: ""), expression: Is.EqualTo(expected: ""));
    }

    [Test]
    public void KeywordItems_AreCutOneByOne()
    {
        System.Collections.Generic.IReadOnlyList<string> lines = ListTagArguments.Build(tag: "IPTC:Keywords",
            items: TagList.Parse(text: new string(c: 'k', count: 70) + "\n" + "short"));
        Assert.That(actual: lines[0], expression: Is.EqualTo(expected: "-IPTC:Keywords=" + new string(c: 'k', count: 64)));
        Assert.That(actual: lines[1], expression: Is.EqualTo(expected: "-IPTC:Keywords=short"));

        // the XMP list is not limited
        Assert.That(actual: ListTagArguments.Build(tag: "XMP-dc:Subject", items: TagList.Parse(text: new string(c: 'k', count: 70)))[0],
            expression: Is.EqualTo(expected: "-XMP-dc:Subject=" + new string(c: 'k', count: 70)));
    }

    /// <summary>
    ///     EXIF pairs OffsetTime with ModifyDate (not written here) and OffsetTimeDigitized with CreateDate, so the
    ///     offset must go to the Original and Digitized tags.
    /// </summary>
    [Test]
    public void OffsetTime_IsWrittenToTheTagsOfTheDatesItAccompanies()
    {
        System.Collections.Generic.List<string> outTags = SourcesAndAttributes.GetElementAttributesOut(
            attributeToFind: SourcesAndAttributes.ElementAttribute.OffsetTime);
        Assert.That(actual: outTags, expression: Is.EquivalentTo(expected: new[] { "EXIF:OffsetTimeOriginal", "EXIF:OffsetTimeDigitized" }));
    }
}
