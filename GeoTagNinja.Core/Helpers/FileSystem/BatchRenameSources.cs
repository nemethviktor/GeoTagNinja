using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.FileSystem;

/// <summary>
///     Turns the files of the list into what <see cref="BatchRenamePlanner" /> works on, for any front end (the planner
///     itself knows no <see cref="DirectoryElement" />). Also holds the metadata the Metadata piece can pick from.
/// </summary>
internal static class BatchRenameSources
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>
    ///     The metadata the Batch Rename dialog's Metadata piece can use. Each is offered under the caption
    ///     <c>lbl_BatchRename_Field_&lt;attribute name&gt;</c> in <c>Strings.resx</c>.
    /// </summary>
    internal static readonly ElementAttribute[] Fields =
    [
        ElementAttribute.Country, ElementAttribute.CountryCode, ElementAttribute.State, ElementAttribute.City,
        ElementAttribute.Sublocation, ElementAttribute.Make, ElementAttribute.Model, ElementAttribute.LensSpec,
        ElementAttribute.Rating, ElementAttribute.ExposureTime, ElementAttribute.Fnumber, ElementAttribute.FocalLength,
        ElementAttribute.ISO, ElementAttribute.Artist, ElementAttribute.Byline, ElementAttribute.Copyright,
        ElementAttribute.Credit, ElementAttribute.Source, ElementAttribute.ObjectName, ElementAttribute.Headline,
        ElementAttribute.Category
    ];

    /// <summary>The attribute name and the caption of every field the Metadata piece offers.</summary>
    internal static List<(string key, string caption)> FieldCaptions()
    {
        return Fields.Select(selector: attribute =>
                     {
                         string name = GetElementAttributesName(attributeToFind: attribute);
                         return (name, BatchRenameText.Get(key: $"lbl_BatchRename_Field_{name}"));
                     })
                     .ToList();
    }

    /// <summary>
    ///     Whether something (a file or a folder) is already at <paramref name="path" />. A folder with the new name is as
    ///     much in the way as a file: the move would fail at the last moment otherwise.
    /// </summary>
    internal static bool PathExists(string path)
    {
        return File.Exists(path: path) || Directory.Exists(path: path);
    }

    /// <summary>One file as the planner needs it. <see cref="BatchRenameSource.Tag" /> is the element.</summary>
    internal static BatchRenameSource SourceOf(DirectoryElement element)
    {
        string directory = Path.GetDirectoryName(path: element.FileNameWithPath) ?? string.Empty;
        FileInfo info = new(fileName: element.FileNameWithPath);

        Dictionary<string, string> metadata = new(comparer: StringComparer.Ordinal);
        foreach (ElementAttribute attribute in Fields)
        {
            // RoundTrip is the invariant text: a file name must not depend on the user's culture
            metadata[key: GetElementAttributesName(attributeToFind: attribute)] = element.GetAttributeValueAsString(attribute: attribute,
                version: null, notFoundValue: string.Empty, context: ValueFormatContext.RoundTrip);
        }

        return new BatchRenameSource
        {
            FullPath = element.FileNameWithPath,
            FolderName = Path.GetFileName(path: directory.TrimEnd(Path.DirectorySeparatorChar)) is { Length: > 0 } name
                ? name
                : directory,
            HasSidecar = element.SidecarFile is { Exists: true },
            PreservedFileName = element.GetAttributeValueAsString(attribute: ElementAttribute.PreservedFileName, version: null,
                notFoundValue: null, context: ValueFormatContext.RoundTrip),
            DateTaken = element.GetAttributeValue<DateTime>(attribute: ElementAttribute.TakenDate, version: null),
            DateCreated = element.GetAttributeValue<DateTime>(attribute: ElementAttribute.CreateDate, version: null),
            FileCreated = info.Exists
                ? info.CreationTime
                : null,
            FileModified = info.Exists
                ? info.LastWriteTime
                : null,
            Metadata = metadata,
            Tag = element
        };
    }

    /// <summary>
    ///     Flags the files whose sidecar another file outside the batch also uses (a RAW and its JPEG share
    ///     <c>name.xmp</c>): renaming one must not take the sidecar away from the other.
    /// </summary>
    internal static void MarkSharedSidecars(IReadOnlyList<BatchRenameSource> sources)
    {
        HashSet<string> inBatch = new(collection: sources.Select(selector: s => s.FullPath), comparer: StringComparer.OrdinalIgnoreCase);
        foreach (BatchRenameSource source in sources.Where(predicate: s => s.HasSidecar))
        {
            try
            {
                string directory = Path.GetDirectoryName(path: source.FullPath) ?? string.Empty;
                string baseName = Path.GetFileNameWithoutExtension(path: source.FullPath);
                source.SidecarShared = Directory.EnumerateFiles(path: directory, searchPattern: baseName + ".*")
                                                .Any(predicate: other =>
                                                    !inBatch.Contains(item: other) &&
                                                    !other.EndsWith(value: ".xmp", comparisonType: StringComparison.OrdinalIgnoreCase) &&
                                                    string.Equals(a: Path.GetFileNameWithoutExtension(path: other), b: baseName,
                                                        comparisonType: StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception ex)
            {
                // cannot tell: the safe answer is to leave the sidecar where it is and copy it
                Log.Warn(exception: ex, message: $"Could not check whether the sidecar of {source.FullPath} is shared");
                source.SidecarShared = true;
            }
        }
    }
}
