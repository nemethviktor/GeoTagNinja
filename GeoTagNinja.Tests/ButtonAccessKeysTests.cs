using GeoTagNinja.Helpers.UI;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

[TestFixture]
public class ButtonAccessKeysTests
{
    [Test]
    public void YesNo_GetYAndN()
    {
        var r = ButtonAccessKeys.Assign(labels: ["Yes", "No"]);
        Assert.That(actual: r[0].Text, expression: Is.EqualTo(expected: "_Yes"));
        Assert.That(actual: r[0].Key, expression: Is.EqualTo(expected: 'y'));
        Assert.That(actual: r[1].Key, expression: Is.EqualTo(expected: 'n'));
    }

    [Test]
    public void YesNoCancel_CancelKeepsItsOwnLetter()
    {
        var r = ButtonAccessKeys.Assign(labels: ["Yes", "No", "Cancel"]);
        Assert.That(actual: r[2].Key, expression: Is.EqualTo(expected: 'c'));
    }

    [Test]
    public void ClashingFirstLetter_UsesTheNextFreeOne()
    {
        // Abort, Retry, Ignore are all distinct; "Ok" and "Open" are not.
        var r = ButtonAccessKeys.Assign(labels: ["Ok", "Open"]);
        Assert.That(actual: r[0].Key, expression: Is.EqualTo(expected: 'o'));
        Assert.That(actual: r[1].Text, expression: Is.EqualTo(expected: "O_pen"));
        Assert.That(actual: r[1].Key, expression: Is.EqualTo(expected: 'p'));
    }

    [Test]
    public void Cyrillic_GetsItsOwnLetters()
    {
        var r = ButtonAccessKeys.Assign(labels: ["Да", "Нет"]);
        Assert.That(actual: r[0].Key, expression: Is.EqualTo(expected: 'д'));
        Assert.That(actual: r[1].Key, expression: Is.EqualTo(expected: 'н'));
    }

    [Test]
    public void UncasedScripts_GetNoKeyAndStayUnchanged()
    {
        var r = ButtonAccessKeys.Assign(labels: ["はい", "いいえ", "نعم"]);
        Assert.That(actual: r[0].Key, expression: Is.Null);
        Assert.That(actual: r[0].Text, expression: Is.EqualTo(expected: "はい"));
        Assert.That(actual: r[2].Key, expression: Is.Null);
    }

    [Test]
    public void Underscore_IsEscaped()
    {
        var r = ButtonAccessKeys.Assign(labels: ["_x"]);
        Assert.That(actual: r[0].Text, expression: Is.EqualTo(expected: "___x"));
    }

    [Test]
    public void EmptyLabel_IsHarmless()
    {
        var r = ButtonAccessKeys.Assign(labels: [null, ""]);
        Assert.That(actual: r[0].Key, expression: Is.Null);
    }
}
