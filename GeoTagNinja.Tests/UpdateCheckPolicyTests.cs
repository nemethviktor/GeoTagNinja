using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Helpers.Update;
using NUnit.Framework;
using System;

namespace GeoTagNinja.Tests;

/// <summary>Which Windows versions are held on the last WinForms release (they cannot run GeoTagNinja 2.0).</summary>
[TestFixture]
public class UpdateCheckPolicyTests
{
    [TestCase("6.1.7601.0", true)] // Windows 7
    [TestCase("6.2.9200.0", true)] // Windows 8
    [TestCase("6.3.9600.0", true)] // Windows 8.1
    [TestCase("10.0.10240.0", true)] // Windows 10 1507
    [TestCase("10.0.17134.0", true)] // Windows 10 1803
    [TestCase("10.0.17763.0", false)] // Windows 10 1809: the first that can run 2.0
    [TestCase("10.0.19045.0", false)] // Windows 10 22H2
    [TestCase("10.0.26100.0", false)] // Windows 11 24H2
    public void OnlyWindowsBefore1809CannotRunTheNextVersion(string os,
                                                             bool cannot)
    {
        Assert.That(actual: LegacyWindowsNotice.CannotRunNextVersion(osVersion: Version.Parse(input: os)), expression: Is.EqualTo(expected: cannot));
    }

    [TestCase("6.1.7601.0", true, true, false)] // armed on Windows 7: the setting is overridden
    [TestCase("6.3.9600.0", true, true, false)]
    [TestCase("10.0.19045.0", true, true, true)] // a current Windows is unaffected
    [TestCase("10.0.19045.0", false, true, false)] // ...and still respects the user's own "off"
    [TestCase("6.1.7601.0", true, false, true)] // not armed: nothing changes
    public void LockOnlyAppliesWhenArmedAndOld(string os,
                                               bool userSetting,
                                               bool armed,
                                               bool expectedEnabled)
    {
        Assert.That(actual: UpdateCheckPolicy.IsEnabledFor(userSetting: userSetting, osVersion: Version.Parse(input: os), forceOffOnLegacyWindows: armed),
                    expression: Is.EqualTo(expected: expectedEnabled));
    }

    [Test]
    public void TheLockIsArmedInThisBuild()
    {
        Assert.That(actual: UpdateCheckPolicy.ForceOffOnLegacyWindows, expression: Is.True);
    }
}
