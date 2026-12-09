using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     The main window's Copy / Paste geo data (<see cref="CopyPool" />): what is copied, what a paste puts on the write
///     queue, and the three things the WinForms version got wrong (the Create date skipped when the Taken date was shifted
///     too, "now" used as the date to shift, and folders pasted onto).
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class CopyPoolTests
{
    private const DirectoryElement.AttributeVersion Queued = DirectoryElement.AttributeVersion.Stage3ReadyToWrite;
    private const DirectoryElement.AttributeVersion Original = DirectoryElement.AttributeVersion.Original;

    /// <summary>6 July 2018 - "07/06/2018" invariantly, "06/07/2018" day-first.</summary>
    private static readonly DateTime AmbiguousDate = new(year: 2018, month: 7, day: 6, hour: 19, minute: 32, second: 53);

    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public CopyPoolTests(string cultureName)
    {
        _culture = new CultureInfo(name: cultureName);
    }

    [SetUp]
    public void SetUp()
    {
        _originalCulture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = _culture;
        CopyPool.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        CopyPool.Clear();
        Thread.CurrentThread.CurrentCulture = _originalCulture;
    }

    private static DirectoryElement NewFile(string name)
    {
        return new DirectoryElement(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\photos\" + name);
    }

    private static void Set(DirectoryElement file,
                            ElementAttribute attribute,
                            string text,
                            DirectoryElement.AttributeVersion version)
    {
        file.SetAttributeValueAnyType(attribute: attribute, value: text, version: version, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
    }

    private static void SetDate(DirectoryElement file,
                                ElementAttribute attribute,
                                DateTime value,
                                DirectoryElement.AttributeVersion version)
    {
        file.SetAttributeValue(attribute: attribute, value: value, version: version, isMarkedForDeletion: false);
    }

    private static DateTime? DateAt(DirectoryElement file,
                                    ElementAttribute attribute,
                                    DirectoryElement.AttributeVersion version)
    {
        return file.HasSpecificAttributeWithVersion(attribute: attribute, version: version)
            ? file.GetAttributeValue<DateTime>(attribute: attribute, version: version)
            : null;
    }


    [Test]
    public void Copy_TakesTheQueuedValueOverTheOriginal_AndFlagsItChanged()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.City, text: "Old", version: Original);
        Set(file: source, attribute: ElementAttribute.City, text: "New", version: Queued);
        Set(file: source, attribute: ElementAttribute.State, text: "Kept", version: Original);

        Assert.That(actual: CopyPool.CopyFrom(source: source), expression: Is.True);

        Assert.That(actual: CopyPool.Entries[key: ElementAttribute.City], expression: Is.EqualTo(expected: new CopiedValue(Value: "New", Changed: true)), message: _culture.Name);
        Assert.That(actual: CopyPool.Entries[key: ElementAttribute.State], expression: Is.EqualTo(expected: new CopiedValue(Value: "Kept", Changed: false)), message: _culture.Name);
    }

    [Test]
    public void Copy_OfAFolder_LeavesThePoolAlone()
    {
        DirectoryElement file = NewFile(name: "a.jpg");
        Set(file: file, attribute: ElementAttribute.City, text: "Budapest", version: Original);
        _ = CopyPool.CopyFrom(source: file);
        DirectoryElement folder = new(itemNameWithoutPath: "dir", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\photos\dir");

        Assert.That(actual: CopyPool.CopyFrom(source: folder), expression: Is.False);

        Assert.That(actual: CopyPool.IsEmpty, expression: Is.False, message: "the earlier copy must survive");
    }

    [Test]
    public void Paste_PutsTypedValuesOnTheWriteQueue_AndAPositionBringsItsReference()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.GPSLatitude, text: "47.5", version: Original);
        Set(file: source, attribute: ElementAttribute.GPSLatitudeRef, text: "N", version: Original);
        Set(file: source, attribute: ElementAttribute.Country, text: "Hungary", version: Original);
        Set(file: source, attribute: ElementAttribute.CountryCode, text: "HUN", version: Original);
        _ = CopyPool.CopyFrom(source: source);
        DirectoryElement target = NewFile(name: "target.jpg");

        _ = CopyPool.Paste(targets: [target], attributes: [ElementAttribute.GPSLatitude, ElementAttribute.Country], taken: PasteDateMode.Actual, create: PasteDateMode.Actual);

        Assert.That(actual: target.GetAttributeValue<double>(attribute: ElementAttribute.GPSLatitude, version: Queued), expression: Is.EqualTo(expected: 47.5), message: _culture.Name);
        Assert.That(actual: target.GetAttributeValueAsString(attribute: ElementAttribute.GPSLatitudeRef, version: Queued, context: ValueFormatContext.RoundTrip), expression: Is.EqualTo(expected: "N"));
        Assert.That(actual: target.GetAttributeValueAsString(attribute: ElementAttribute.CountryCode, version: Queued, context: ValueFormatContext.RoundTrip), expression: Is.EqualTo(expected: "HUN"));
    }

    [Test]
    public void Paste_OfAnItemTheSourceLacked_IsARemoval()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.City, text: "Budapest", version: Original);
        _ = CopyPool.CopyFrom(source: source);
        DirectoryElement target = NewFile(name: "target.jpg");
        Set(file: target, attribute: ElementAttribute.State, text: "Somewhere", version: Original);

        _ = CopyPool.Paste(targets: [target], attributes: [ElementAttribute.State], taken: PasteDateMode.Actual, create: PasteDateMode.Actual);

        Assert.That(actual: target.IsMarkedForDeletion(attribute: ElementAttribute.State, version: Queued), expression: Is.True, message: _culture.Name);
    }

    [Test]
    public void Paste_OfADate_KeepsTheSameDay()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        SetDate(file: source, attribute: ElementAttribute.TakenDate, value: AmbiguousDate, version: Original);
        _ = CopyPool.CopyFrom(source: source);
        DirectoryElement target = NewFile(name: "target.jpg");

        _ = CopyPool.Paste(targets: [target], attributes: [ElementAttribute.TakenDate], taken: PasteDateMode.Actual, create: PasteDateMode.Actual);

        Assert.That(actual: DateAt(file: target, attribute: ElementAttribute.TakenDate, version: Queued), expression: Is.EqualTo(expected: AmbiguousDate), message: $"date changed while being pasted, under {_culture.Name}");
    }

    [Test]
    public void Paste_OfBothDatesAsShifts_ShiftsBoth()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.TakenDateHoursShift, text: "2", version: Queued);
        Set(file: source, attribute: ElementAttribute.CreateDateDaysShift, text: "1", version: Queued);
        Set(file: source, attribute: ElementAttribute.CreateDateMinutesShift, text: "-30", version: Queued);
        _ = CopyPool.CopyFrom(source: source);
        Assert.That(actual: CopyPool.HasShift(role: EditDateRole.Taken), expression: Is.True);
        Assert.That(actual: CopyPool.HasShift(role: EditDateRole.Create), expression: Is.True);
        DirectoryElement target = NewFile(name: "target.jpg");
        SetDate(file: target, attribute: ElementAttribute.TakenDate, value: AmbiguousDate, version: Original);
        SetDate(file: target, attribute: ElementAttribute.CreateDate, value: AmbiguousDate, version: Original);

        _ = CopyPool.Paste(targets: [target], attributes: [ElementAttribute.TakenDate, ElementAttribute.CreateDate], taken: PasteDateMode.Shift, create: PasteDateMode.Shift);

        Assert.That(actual: DateAt(file: target, attribute: ElementAttribute.TakenDate, version: Queued), expression: Is.EqualTo(expected: AmbiguousDate.AddHours(value: 2)), message: _culture.Name);
        Assert.That(actual: DateAt(file: target, attribute: ElementAttribute.CreateDate, version: Queued), expression: Is.EqualTo(expected: AmbiguousDate.AddDays(value: 1).AddMinutes(value: -30)), message: "the Create shift was skipped (the WinForms else-if)");
    }

    [Test]
    public void Paste_OfAShift_ToAFileWithoutADate_WritesNoDate()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.TakenDateHoursShift, text: "2", version: Queued);
        _ = CopyPool.CopyFrom(source: source);
        DirectoryElement target = NewFile(name: "target.jpg");

        _ = CopyPool.Paste(targets: [target], attributes: [ElementAttribute.TakenDate], taken: PasteDateMode.Shift, create: PasteDateMode.Actual);

        Assert.That(actual: target.HasSpecificAttributeWithVersion(attribute: ElementAttribute.TakenDate, version: Queued), expression: Is.False, message: "a date of 'now' plus the shift must not be invented");
    }

    [Test]
    public void Paste_SkipsFoldersAndTheSourceFile()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.City, text: "Budapest", version: Original);
        _ = CopyPool.CopyFrom(source: source);
        DirectoryElement folder = new(itemNameWithoutPath: "dir", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: @"C:\photos\dir");
        DirectoryElement other = NewFile(name: "other.jpg");

        System.Collections.Generic.IReadOnlyList<DirectoryElement> changed = CopyPool.Paste(targets: [source, folder, other], attributes: [ElementAttribute.City], taken: PasteDateMode.Actual, create: PasteDateMode.Actual);

        Assert.That(actual: changed.Select(selector: file => file.ItemNameWithoutPath).ToArray(), expression: Is.EqualTo(expected: new[] { "other.jpg" }));
        Assert.That(actual: folder.HasSpecificAttributeWithVersion(attribute: ElementAttribute.City, version: Queued), expression: Is.False);
        Assert.That(actual: source.HasSpecificAttributeWithVersion(attribute: ElementAttribute.City, version: Queued), expression: Is.False);
    }

    [Test]
    public void ItemsToTick_AreTheChangedOnesAndThePosition()
    {
        DirectoryElement source = NewFile(name: "source.jpg");
        Set(file: source, attribute: ElementAttribute.GPSLatitude, text: "47.5", version: Original);
        Set(file: source, attribute: ElementAttribute.City, text: "Budapest", version: Original);
        Set(file: source, attribute: ElementAttribute.State, text: "Pest", version: Queued);
        _ = CopyPool.CopyFrom(source: source);

        Assert.That(actual: CopyPool.ItemsToTick(), expression: Is.EquivalentTo(expected: new[] { ElementAttribute.GPSLatitude, ElementAttribute.State }), message: _culture.Name);
    }
}
