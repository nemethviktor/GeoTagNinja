using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     The edit dialog's date rules under every culture: a staged date reads back as the same moment however the
///     culture writes dates (it is staged in the invariant round-trip form), and a time shift is the file's own date
///     plus the shift, never the date already shown.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class EditDatesTests
{
    private static readonly DateTime Original = new(year: 2026, month: 8, day: 2, hour: 12, minute: 30, second: 47);

    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public EditDatesTests(string cultureName)
    {
        _culture = new CultureInfo(name: cultureName);
    }

    [SetUp]
    public void SetUp()
    {
        _originalCulture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = _culture;
    }

    [TearDown]
    public void TearDown()
    {
        Thread.CurrentThread.CurrentCulture = _originalCulture;
    }

    /// <summary>A file whose own Taken date is <see cref="Original" /> (set through the invariant form, as ExifTool values are).</summary>
    private static DirectoryElement FileWithTakenDate()
    {
        DirectoryElement file = new(itemNameWithoutPath: "a.jpg", type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\p\a.jpg");
        file.SetAttributeValueAnyType(attribute: ElementAttribute.TakenDate, value: AttributeValueFormatter.FormatDateTime(value: Original, context: ValueFormatContext.RoundTrip),
            version: DirectoryElement.AttributeVersion.Original, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
        return file;
    }

    [Test]
    public void ShownDateIsTheFilesOwn()
    {
        Assert.That(actual: EditDates.GetDate(file: FileWithTakenDate(), role: EditDateRole.Taken), expression: Is.EqualTo(expected: Original));
    }

    [Test]
    public void AFileWithoutADateHasNone()
    {
        DirectoryElement file = new(itemNameWithoutPath: "a.jpg", type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\p\a.jpg");
        Assert.That(actual: EditDates.GetDate(file: file, role: EditDateRole.Taken), expression: Is.Null);
        Assert.That(actual: EditDates.GetShiftBase(file: file, role: EditDateRole.Taken), expression: Is.Null);
        Assert.That(actual: EditDates.SetShift(file: file, role: EditDateRole.Taken, shift: new EditDateShift(Days: 1, Hours: 0, Minutes: 0, Seconds: 0)), expression: Is.Null);
    }

    [Test]
    public void AStagedDateReadsBackAsTheSameMoment()
    {
        DirectoryElement file = FileWithTakenDate();
        DateTime wanted = new(year: 2031, month: 12, day: 7, hour: 23, minute: 59, second: 58);

        Assert.That(actual: EditDates.SetDate(file: file, role: EditDateRole.Taken, value: wanted), expression: Is.True);
        Assert.That(actual: EditDates.GetDate(file: file, role: EditDateRole.Taken), expression: Is.EqualTo(expected: wanted));
        Assert.That(actual: EditDates.SetDate(file: file, role: EditDateRole.Taken, value: wanted), expression: Is.False, message: "the same date again stages nothing");
    }

    [Test]
    public void AShiftIsTheOriginalDatePlusTheShift()
    {
        DirectoryElement file = FileWithTakenDate();

        DateTime? first = EditDates.SetShift(file: file, role: EditDateRole.Taken, shift: new EditDateShift(Days: 2, Hours: 1, Minutes: 0, Seconds: 0));
        Assert.That(actual: first, expression: Is.EqualTo(expected: Original.AddDays(value: 2).AddHours(value: 1)));

        // A second shift counts from the original again, not from the date the first one gave.
        DateTime? second = EditDates.SetShift(file: file, role: EditDateRole.Taken, shift: new EditDateShift(Days: -1, Hours: 0, Minutes: 30, Seconds: -47));
        Assert.That(actual: second, expression: Is.EqualTo(expected: Original.AddDays(value: -1).AddMinutes(value: 30).AddSeconds(value: -47)));
        Assert.That(actual: EditDates.GetDate(file: file, role: EditDateRole.Taken), expression: Is.EqualTo(expected: second));
        Assert.That(actual: EditDates.GetShift(file: file, role: EditDateRole.Taken), expression: Is.EqualTo(expected: new EditDateShift(Days: -1, Hours: 0, Minutes: 30, Seconds: -47)));
    }

    [Test]
    public void ACommittedShiftIsStillThereWhenTheDialogIsOpenedAgain()
    {
        DirectoryElement file = FileWithTakenDate();
        EditSession first = new(files: [file]);
        _ = EditDates.SetShift(file: file, role: EditDateRole.Taken, shift: new EditDateShift(Days: 1, Hours: 0, Minutes: 0, Seconds: 0));
        _ = first.Commit();

        // A new session drops pending edits; the committed shift must still be read.
        _ = new EditSession(files: [file]);
        Assert.That(actual: EditDates.GetShift(file: file, role: EditDateRole.Taken), expression: Is.EqualTo(expected: new EditDateShift(Days: 1, Hours: 0, Minutes: 0, Seconds: 0)));

        DateTime? result = EditDates.SetShift(file: file, role: EditDateRole.Taken, shift: new EditDateShift(Days: 1, Hours: -1, Minutes: 0, Seconds: 0));
        Assert.That(actual: result, expression: Is.EqualTo(expected: Original.AddHours(value: 23)));
    }

    [Test]
    public void InsertGivesAFileWithoutADateOne()
    {
        DirectoryElement file = new(itemNameWithoutPath: "a.jpg", type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\p\a.jpg");
        DateTime start = new(year: 2020, month: 2, day: 29, hour: 6, minute: 5, second: 4);

        _ = EditDates.Insert(file: file, role: EditDateRole.Create, startFrom: start);

        Assert.That(actual: EditDates.GetDate(file: file, role: EditDateRole.Create), expression: Is.EqualTo(expected: start));
    }
}
