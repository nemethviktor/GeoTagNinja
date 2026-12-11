using GeoTagNinja.Helpers.Exif;
using NUnit.Framework;
using System.Collections.Generic;

namespace GeoTagNinja.Tests;

/// <summary>
///     The track import review turns ExifTool's console text into rows a grid can show: severity, photo, message.
/// </summary>
[TestFixture]
public class TrackImportReviewTests
{
    [Test]
    public void EmptyOutput_GivesNoNotes()
    {
        Assert.That(actual: TrackImportReview.ParseNotes(exifToolOutput: null), Is.Empty);
        Assert.That(actual: TrackImportReview.ParseNotes(exifToolOutput: "  \r\n "), Is.Empty);
    }

    [Test]
    public void FileHeader_SetsTheFileForTheLinesAfterIt()
    {
        string text = "======== C:\\photos\\IMG_1.jpg\r\nWarning: Time is outside the track\r\n======== IMG_2.jpg [2/2]\r\nWarning: No GPS data\r\n";
        List<TrackImportNote> notes = TrackImportReview.ParseNotes(exifToolOutput: text);
        Assert.That(actual: notes, Has.Count.EqualTo(expected: 2));
        Assert.That(actual: notes[index: 0], Is.EqualTo(expected: new TrackImportNote(Severity: "Warning", FileName: "IMG_1.jpg", Message: "Time is outside the track")));
        Assert.That(actual: notes[index: 1].FileName, Is.EqualTo(expected: "IMG_2.jpg"));
    }

    [Test]
    public void ErrorStreamMarker_IsAnErrorUnlessItSaysWarning()
    {
        List<TrackImportNote> notes = TrackImportReview.ParseNotes(exifToolOutput: "ERROR: File not found\r\nERROR: Warning: Bad date - IMG_3.jpg\r\nERROR: Error: Corrupt track\r\n");
        Assert.That(actual: notes.ConvertAll(converter: n => n.Severity), Is.EqualTo(expected: new[] { "Error", "Warning", "Error" }));
        Assert.That(actual: notes[index: 1].FileName, Is.EqualTo(expected: "IMG_3.jpg"));
        Assert.That(actual: notes[index: 1].Message, Is.EqualTo(expected: "Bad date"));
        Assert.That(actual: notes[index: 2].Message, Is.EqualTo(expected: "Corrupt track"));
    }

    [Test]
    public void FileTotals_AreDropped_AndOtherLinesAreInfo()
    {
        List<TrackImportNote> notes = TrackImportReview.ParseNotes(exifToolOutput: "    1 image files updated\r\n    2 directories scanned\r\nGPS track start: 2026:12:01\r\n");
        Assert.That(actual: notes, Has.Count.EqualTo(expected: 1));
        Assert.That(actual: notes[index: 0].Severity, Is.EqualTo(expected: "Info"));
    }

    [Test]
    public void ADashFollowedByANumber_IsNotTakenForAFileName()
    {
        List<TrackImportNote> notes = TrackImportReview.ParseNotes(exifToolOutput: "Warning: Offset 3 - 4.25\r\n");
        Assert.That(actual: notes[index: 0].FileName, Is.Empty);
        Assert.That(actual: notes[index: 0].Message, Is.EqualTo(expected: "Offset 3 - 4.25"));
    }

    [TestCase(arg1: "51.5", arg2: "-0.12", ExpectedResult = "51.5, -0.12")]
    [TestCase(arg1: "-", arg2: "-", ExpectedResult = "-")]
    [TestCase(arg1: "", arg2: "3", ExpectedResult = "-")]
    [TestCase(arg1: null, arg2: null, ExpectedResult = "-")]
    public string PositionText_ShowsNothingWhenEitherHalfIsMissing(string arg1,
                                                                   string arg2)
    {
        return TrackImportReview.PositionText(latitude: arg1, longitude: arg2);
    }
}
