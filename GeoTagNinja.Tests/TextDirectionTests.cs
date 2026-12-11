using GeoTagNinja.Helpers.Localisation;
using NUnit.Framework;

namespace GeoTagNinja.Tests;

/// <summary>Which app languages are laid out right to left.</summary>
[TestFixture]
public class TextDirectionTests
{
    [TestCase("ar")]
    [TestCase("fa")]
    [TestCase("ur")]
    public void ArabicScriptLanguages_AreRightToLeft(string code)
    {
        Assert.That(LanguageManager.IsRightToLeft(code: code), Is.True);
    }

    [TestCase("en")]
    [TestCase("de")]
    [TestCase("hi")]
    [TestCase("zh-Hans")]
    [TestCase("")]
    [TestCase(null)]
    public void OtherLanguages_AreLeftToRight(string code)
    {
        Assert.That(LanguageManager.IsRightToLeft(code: code), Is.False);
    }

    [TestCase(arg: null)]
    [TestCase(arg: "")]
    [TestCase(arg: "  ")]
    public void CultureFor_NoCode_IsEnglishAndDoesNotThrow(string code)
    {
        Assert.That(actual: LanguageManager.CultureFor(code: code).TwoLetterISOLanguageName, expression: Is.EqualTo(expected: "en"));
    }
}
