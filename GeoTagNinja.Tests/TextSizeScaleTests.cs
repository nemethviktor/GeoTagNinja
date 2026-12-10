using GeoTagNinja.Helpers.UI;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

[TestFixture]
public class TextSizeScaleTests
{
    [Test]
    public void Medium_IsTheSizeTheAppAlwaysUsed()
    {
        TextSizes sizes = TextSizeScale.SizesFor(step: TextSizeScale.Find(id: "medium"));
        Assert.That(actual: sizes.Body, expression: Is.EqualTo(expected: 12));
        Assert.That(actual: sizes.RowHeight, expression: Is.EqualTo(expected: 22));
        Assert.That(actual: sizes.ControlHeight, expression: Is.EqualTo(expected: 24));
    }

    [TestCase(arg: "small")]
    [TestCase(arg: "medium")]
    [TestCase(arg: "large")]
    [TestCase(arg: "xlarge")]
    public void Headings_AreLargerThanBodyButNotMuch(string id)
    {
        TextSizes sizes = TextSizeScale.SizesFor(step: TextSizeScale.Find(id: id));
        Assert.That(actual: sizes.Heading, expression: Is.GreaterThan(expected: sizes.Body));
        Assert.That(actual: sizes.SubHeading, expression: Is.GreaterThan(expected: sizes.Body));
        Assert.That(actual: sizes.SubHeading, expression: Is.LessThanOrEqualTo(expected: sizes.Heading));
        Assert.That(actual: sizes.Heading / sizes.Body, expression: Is.LessThan(expected: 1.35));
    }

    [Test]
    public void StepsGrow_SmallToLarge()
    {
        TextSizes small = TextSizeScale.SizesFor(step: TextSizeScale.Find(id: "small"));
        TextSizes medium = TextSizeScale.SizesFor(step: TextSizeScale.Find(id: "medium"));
        TextSizes large = TextSizeScale.SizesFor(step: TextSizeScale.Find(id: "large"));
        Assert.That(actual: small.Body, expression: Is.LessThan(expected: medium.Body));
        Assert.That(actual: medium.Body, expression: Is.LessThan(expected: large.Body));
        Assert.That(actual: large.Body, expression: Is.LessThan(expected: TextSizeScale.SizesFor(step: TextSizeScale.Find(id: "xlarge")).Body));
        Assert.That(actual: small.ControlHeight, expression: Is.LessThan(expected: large.ControlHeight));
    }

    [TestCase(arg: null)]
    [TestCase(arg: "")]
    [TestCase(arg: "huge")]
    public void UnknownId_FallsBackToMedium(string id)
    {
        Assert.That(actual: TextSizeScale.Find(id: id).Id, expression: Is.EqualTo(expected: TextSizeScale.DefaultId));
    }
}
