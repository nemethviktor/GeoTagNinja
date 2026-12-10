using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Model;
using NUnit.Framework;
using System;
using System.IO;

namespace GeoTagNinja.Tests;

/// <summary>
///     F2 (rename one) and Delete on the file list: the disk work is Core's, so it runs here on a temporary folder.
///     Nothing in these tests depends on the culture (file names must not).
/// </summary>
[TestFixture]
public class FileOperationsTests
{
    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(path1: Path.GetTempPath(), path2: "gtn-fileops-" + Guid.NewGuid().ToString(format: "N"));
        _ = Directory.CreateDirectory(path: _folder);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(path: _folder, recursive: true);
    }

    private DirectoryElement File_(string name,
                                   bool sidecar = false)
    {
        string path = Path.Combine(path1: _folder, path2: name);
        File.WriteAllText(path: path, contents: "x");
        if (sidecar)
        {
            File.WriteAllText(path: Path.ChangeExtension(path: path, extension: ".xmp"), contents: "y");
        }

        DirectoryElement element = new(itemNameWithoutPath: name, type: DirectoryElement.ElementType.File, fileNameWithPath: path);
        if (sidecar)
        {
            element.SidecarFile = new FileInfo(fileName: Path.ChangeExtension(path: path, extension: ".xmp"));
        }

        return element;
    }

    [TestCase("holiday", "holiday.jpg")]
    [TestCase("holiday.jpg", "holiday.jpg")]
    [TestCase("  holiday.JPG ", "holiday.jpg")]
    public void TypedName_KeepsTheExtension_NeverDoublesIt(string typed,
                                                           string expected)
    {
        DirectoryElement element = File_(name: "a.jpg");

        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: typed), expression: Is.Null);

        // a typed extension in another case still counts as the same extension, and the file keeps its own spelling of it
        Assert.That(actual: File.Exists(path: Path.Combine(path1: _folder, path2: expected)), expression: Is.True);
        Assert.That(actual: element.ItemNameWithoutPath, expression: Is.EqualTo(expected: expected));
    }

    [Test]
    public void CaseOnlyRename_IsDone_NotTakenForNoChange()
    {
        DirectoryElement element = File_(name: "IMG_1.jpg");

        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "img_1"), expression: Is.Null);

        Assert.That(actual: Path.GetFileName(path: Directory.GetFiles(path: _folder)[0]), expression: Is.EqualTo(expected: "img_1.jpg"));
        Assert.That(actual: element.ItemNameWithoutPath, expression: Is.EqualTo(expected: "img_1.jpg"));
    }

    [Test]
    public void Rename_TakesTheSidecarAlong()
    {
        DirectoryElement element = File_(name: "a.jpg", sidecar: true);

        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "b"), expression: Is.Null);

        Assert.That(actual: File.Exists(path: Path.Combine(path1: _folder, path2: "b.xmp")), expression: Is.True);
        Assert.That(actual: File.Exists(path: Path.Combine(path1: _folder, path2: "a.xmp")), expression: Is.False);
        Assert.That(actual: element.SidecarFile.FullName, expression: Is.EqualTo(expected: Path.Combine(path1: _folder, path2: "b.xmp")));
    }

    [Test]
    public void Rename_RefusesAClash_ReservedNameAndEmptyName_AndChangesNothing()
    {
        DirectoryElement element = File_(name: "a.jpg");
        _ = File_(name: "taken.jpg");

        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "taken"), expression: Is.Not.Null);
        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "CON"), expression: Is.Not.Null);
        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "   "), expression: Is.Not.Null);
        Assert.That(actual: File.Exists(path: Path.Combine(path1: _folder, path2: "a.jpg")), expression: Is.True);
        Assert.That(actual: element.ItemNameWithoutPath, expression: Is.EqualTo(expected: "a.jpg"));
    }

    [Test]
    public void SameName_IsNotAnError_AndNotARename()
    {
        DirectoryElement element = File_(name: "a.jpg");

        Assert.That(actual: SingleRename.RenameFile(element: element, typedName: "a"), expression: Is.Null);
        Assert.That(actual: element.ItemNameWithoutPath, expression: Is.EqualTo(expected: "a.jpg"));
    }

    [Test]
    public void FolderRename_WorksIncludingCaseOnly_AndRefusesAClash()
    {
        string path = Path.Combine(path1: _folder, path2: "Trip");
        _ = Directory.CreateDirectory(path: path);
        _ = Directory.CreateDirectory(path: Path.Combine(path1: _folder, path2: "other"));
        DirectoryElement element = new(itemNameWithoutPath: "Trip", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: path);

        Assert.That(actual: SingleRename.RenameFolder(element: element, typedName: "other"), expression: Is.Not.Null);
        Assert.That(actual: SingleRename.RenameFolder(element: element, typedName: "trip"), expression: Is.Null);
        Assert.That(actual: Path.GetFileName(path: Directory.GetDirectories(path: _folder, searchPattern: "t*")[0]), expression: Is.EqualTo(expected: "trip"));
        Assert.That(actual: SingleRename.RenameFolder(element: element, typedName: "Journey 2026"), expression: Is.Null);
        Assert.That(actual: Directory.Exists(path: Path.Combine(path1: _folder, path2: "Journey 2026")), expression: Is.True);
        Assert.That(actual: element.ItemNameWithoutPath, expression: Is.EqualTo(expected: "Journey 2026"));
    }

    [Test]
    public void Delete_Permanently_RemovesFileSidecarAndFolder_AndReportsWhatItDid()
    {
        DirectoryElement file = File_(name: "a.jpg", sidecar: true);
        string folder = Path.Combine(path1: _folder, path2: "sub");
        _ = Directory.CreateDirectory(path: folder);
        DirectoryElement directory = new(itemNameWithoutPath: "sub", type: DirectoryElement.ElementType.SubDirectory, fileNameWithPath: folder);
        DirectoryElement drive = new(itemNameWithoutPath: "C:\\", type: DirectoryElement.ElementType.Drive, fileNameWithPath: "C:\\");

        FileDeletionResult result = FileDeletion.Delete(items: [file, directory, drive], permanently: true);

        Assert.That(actual: result.Deleted, expression: Is.EquivalentTo(expected: new[] { file, directory }));
        Assert.That(actual: result.Failed, expression: Is.Empty);
        Assert.That(actual: Directory.GetFileSystemEntries(path: _folder), expression: Is.Empty);
    }

    [Test]
    public void CanDelete_OnlyFilesAndSubFolders()
    {
        Assert.That(actual: FileDeletion.CanDelete(element: new DirectoryElement(itemNameWithoutPath: "x", type: DirectoryElement.ElementType.Drive, fileNameWithPath: "C:\\")), expression: Is.False);
        Assert.That(actual: FileDeletion.CanDelete(element: new DirectoryElement(itemNameWithoutPath: "..", type: DirectoryElement.ElementType.ParentDirectory, fileNameWithPath: _folder)), expression: Is.False);
    }
}
