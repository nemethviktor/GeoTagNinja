using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using NUnit.Framework;
using System.Globalization;
using System.Threading;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Tests;

/// <summary>
///     The stage lifecycle of the edit dialog: what typing stages (Stage 1), what OK queues (Stage 3), what Cancel drops,
///     and that a cleared number box means "remove the tag" rather than the number 0.
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class EditSessionTests
{
    private const DirectoryElement.AttributeVersion Pending = DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue;
    private const DirectoryElement.AttributeVersion Queued = DirectoryElement.AttributeVersion.Stage3ReadyToWrite;
    private const DirectoryElement.AttributeVersion Original = DirectoryElement.AttributeVersion.Original;

    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public EditSessionTests(string cultureName)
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

    private static DirectoryElement NewFile(string name = "a.jpg")
    {
        DirectoryElement file = new(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: @"C:\photos\" + name);
        file.SetAttributeValueAnyType(attribute: ElementAttribute.GPSLatitude, value: "47.5", version: Original, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
        file.SetAttributeValueAnyType(attribute: ElementAttribute.City, value: "Budapest", version: Original, isMarkedForDeletion: false);
        return file;
    }

    [Test]
    public void Typing_StagesInStage1_AndLeavesTheOriginal()
    {
        DirectoryElement file = NewFile();
        EditSession session = new(files: [file]);

        Assert.That(actual: session.SetText(file: file, attribute: ElementAttribute.City, text: "Vienna"), expression: Is.True);

        Assert.That(actual: file.GetAttributeValueAsString(attribute: ElementAttribute.City, version: Pending, context: ValueFormatContext.Display), expression: Is.EqualTo(expected: "Vienna"));
        Assert.That(actual: file.GetAttributeValueAsString(attribute: ElementAttribute.City, version: Original, context: ValueFormatContext.Display), expression: Is.EqualTo(expected: "Budapest"));
        Assert.That(actual: EditSession.GetText(file: file, attribute: ElementAttribute.City), expression: Is.EqualTo(expected: "Vienna"));
        Assert.That(actual: EditSession.IsEdited(file: file, attribute: ElementAttribute.City), expression: Is.True);
    }

    [Test]
    public void SameText_StagesNothing()
    {
        DirectoryElement file = NewFile();
        EditSession session = new(files: [file]);

        Assert.That(actual: session.SetText(file: file, attribute: ElementAttribute.City, text: "Budapest"), expression: Is.False);
        Assert.That(actual: EditSession.HasPendingEdits(file: file), expression: Is.False);
    }

    [Test]
    public void Ok_MovesStage1ToStage3_AndSkipsUntouchedFiles()
    {
        DirectoryElement edited = NewFile(name: "edited.jpg");
        DirectoryElement untouched = NewFile(name: "untouched.jpg");
        EditSession session = new(files: [edited, untouched]);
        _ = session.SetText(file: edited, attribute: ElementAttribute.City, text: "Vienna");

        System.Collections.Generic.IReadOnlyList<DirectoryElement> changed = session.Commit();

        Assert.That(actual: changed, expression: Is.EqualTo(expected: new[] { edited }));
        Assert.That(actual: edited.HasSpecificAttributeWithVersion(attribute: ElementAttribute.City, version: Queued), expression: Is.True);
        Assert.That(actual: edited.HasSpecificAttributeWithVersion(attribute: ElementAttribute.City, version: Pending), expression: Is.False);
        Assert.That(actual: untouched.HasSpecificAttributeWithVersion(attribute: ElementAttribute.City, version: Queued), expression: Is.False);
    }

    [Test]
    public void Cancel_DropsTheStagedEdits()
    {
        DirectoryElement file = NewFile();
        EditSession session = new(files: [file]);
        _ = session.SetText(file: file, attribute: ElementAttribute.City, text: "Vienna");

        session.Cancel();

        Assert.That(actual: EditSession.GetText(file: file, attribute: ElementAttribute.City), expression: Is.EqualTo(expected: "Budapest"));
        Assert.That(actual: EditSession.HasPendingEdits(file: file), expression: Is.False);
    }

    [Test]
    public void ClearingANumber_IsADeletion_NotZero()
    {
        DirectoryElement file = NewFile();
        EditSession session = new(files: [file]);

        Assert.That(actual: session.SetText(file: file, attribute: ElementAttribute.GPSLatitude, text: ""), expression: Is.True);
        Assert.That(actual: file.IsMarkedForDeletion(attribute: ElementAttribute.GPSLatitude, version: Pending), expression: Is.True,
            message: "a cleared number box must remove the tag, not write 0");
        Assert.That(actual: EditSession.GetText(file: file, attribute: ElementAttribute.GPSLatitude), expression: Is.EqualTo(expected: string.Empty));

        _ = session.Commit();

        Assert.That(actual: file.IsMarkedForDeletion(attribute: ElementAttribute.GPSLatitude, version: Queued), expression: Is.True,
            message: "the deletion must survive OK");
    }

    [Test]
    public void ANumber_IsStagedAsTheNumber()
    {
        DirectoryElement file = NewFile();
        EditSession session = new(files: [file]);

        _ = session.SetText(file: file, attribute: ElementAttribute.GPSLatitude, text: "12.25");

        Assert.That(actual: file.IsMarkedForDeletion(attribute: ElementAttribute.GPSLatitude, version: Pending), expression: Is.False);
        Assert.That(actual: file.GetAttributeValue<double>(attribute: ElementAttribute.GPSLatitude, version: Pending), expression: Is.EqualTo(expected: 12.25));
    }
}
