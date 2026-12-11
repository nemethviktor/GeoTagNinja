using GeoTagNinja.Helpers.Startup;
using NUnit.Framework;
using System.IO;

namespace GeoTagNinja.Tests;

/// <summary>
///     The command line: a folder (<c>-f</c>, <c>--folder</c>, or a bare path from "Send to") or a Lightroom collection
///     file (<c>-c</c>, <c>--collection</c>), however the caller quoted it.
/// </summary>
[TestFixture]
public class StartupArgumentsTests
{
    private string _dir;
    private string _collection;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(path1: Path.GetTempPath(), path2: "gtn_args_" + Path.GetRandomFileName(), path3: "with space");
        Directory.CreateDirectory(path: _dir);
        _collection = Path.Combine(path1: _dir, path2: "collection.txt");
        File.WriteAllText(path: _collection, contents: "x");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(path: Path.GetDirectoryName(path: _dir)!, recursive: true);
    }

    [TestCase("--folder={0}")]
    [TestCase("-f={0}")]
    [TestCase("--folder=\"{0}\"")]
    [TestCase("--folder={0}\\")]
    [TestCase("{0}")]
    [TestCase("\"{0}\"")]
    public void Folder_IsFoundHoweverItWasWritten(string pattern)
    {
        StartupArguments parsed = StartupArguments.Parse(args: [string.Format(format: pattern, arg0: _dir)]);

        Assert.That(parsed.Folder, Is.EqualTo(expected: _dir));
        Assert.That(parsed.IsCollection, Is.False);
    }

    [Test]
    public void Folder_GivenAsSeparateArgument()
    {
        Assert.That(StartupArguments.Parse(args: ["-f", _dir]).Folder, Is.EqualTo(expected: _dir));
        Assert.That(StartupArguments.Parse(args: ["--folder", _dir]).Folder, Is.EqualTo(expected: _dir));
    }

    [TestCase("--collection={0}")]
    [TestCase("-c={0}")]
    [TestCase("--collection=\"{0}\"")]
    public void Collection_IsFound(string pattern)
    {
        StartupArguments parsed = StartupArguments.Parse(args: [string.Format(format: pattern, arg0: _collection)]);

        Assert.That(parsed.CollectionFile, Is.EqualTo(expected: _collection));
        Assert.That(parsed.IsCollection, Is.True);
        Assert.That(parsed.Folder, Is.Null);
    }

    [Test]
    public void Collection_WinsOverFolder()
    {
        StartupArguments parsed = StartupArguments.Parse(args: ["-f", _dir, "-c", _collection]);

        Assert.That(parsed.CollectionFile, Is.EqualTo(expected: _collection));
        Assert.That(parsed.Folder, Is.Null);
    }

    [Test]
    public void Missing_OrUnknown_GivesNothing()
    {
        Assert.That(StartupArguments.Parse(args: []).Folder, Is.Null);
        Assert.That(StartupArguments.Parse(args: null).Folder, Is.Null);
        Assert.That(StartupArguments.Parse(args: ["--folder=" + _dir + "_nope"]).Folder, Is.Null);
        Assert.That(StartupArguments.Parse(args: ["--collection=" + _collection + ".nope"]).IsCollection, Is.False);
        Assert.That(StartupArguments.Parse(args: ["--whatever"]).Folder, Is.Null);
    }

    [Test]
    public void PipeLine_ReadsBackAsTheSameRequest()
    {
        StartupArguments folder = StartupArguments.Parse(args: ["-f", _dir]);
        StartupArguments collection = StartupArguments.Parse(args: ["-c", _collection]);

        Assert.That(StartupArguments.Parse(args: [folder.ToPipeLine()]).Folder, Is.EqualTo(expected: _dir));
        Assert.That(StartupArguments.Parse(args: [collection.ToPipeLine()]).CollectionFile, Is.EqualTo(expected: _collection));
        Assert.That(StartupArguments.Parse(args: []).ToPipeLine(), Is.Empty);
    }
}
