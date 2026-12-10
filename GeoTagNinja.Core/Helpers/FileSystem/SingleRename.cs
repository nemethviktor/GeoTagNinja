using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.IO;

namespace GeoTagNinja.Helpers.FileSystem;

/// <summary>
///     Renaming one file or folder by hand (F2 in the file list). A file goes through the Batch Rename planner and
///     executor with a single <see cref="BatchRenameKind.Text" /> piece, so it gets everything a batch gets: a name that
///     only differs in case, illegal characters and reserved names caught, a clash with a file or folder refused, the XMP
///     sidecar following the photo, and all of it put back if a step fails.
/// </summary>
internal static class SingleRename
{
    /// <summary>
    ///     What renaming a file to <paramref name="typedName" /> would do. The extension stays: a typed one is not doubled
    ///     (<c>holiday.jpg</c> typed for <c>a.jpg</c> gives <c>holiday.jpg</c>, not <c>holiday.jpg.jpg</c>).
    /// </summary>
    /// <param name="element">The file.</param>
    /// <param name="typedName">What the user typed.</param>
    internal static BatchRenameEntry PlanFile(DirectoryElement element,
                                              string typedName)
    {
        BatchRenameSource source = BatchRenameSources.SourceOf(element: element);
        BatchRenameSources.MarkSharedSidecars(sources: [source]);
        return PlanFile(source: source, typedName: typedName);
    }

    /// <summary>As <see cref="PlanFile(DirectoryElement,string)" />, for a source that has been built already.</summary>
    internal static BatchRenameEntry PlanFile(BatchRenameSource source,
                                              string typedName)
    {
        BatchRenameSettings settings = new()
        {
            Components = [new BatchRenameComponent { Kind = BatchRenameKind.Text, Text = WithoutExtension(path: source.FullPath, typed: typedName) }]
        };
        return BatchRenamePlanner.Plan(sources: [source], settings: settings, pathExists: BatchRenameSources.PathExists,
            now: DateTime.Now, maxPathLength: LongPathSupport.MaxPathLength)[index: 0];
    }

    /// <summary>The typed name without the file's own extension (typed or not), trimmed.</summary>
    internal static string WithoutExtension(string path,
                                            string typed)
    {
        string name = (typed ?? string.Empty).Trim();
        string extension = Path.GetExtension(path: path);
        return extension.Length > 0 &&
               name.Length > extension.Length &&
               name.EndsWith(value: extension, comparisonType: StringComparison.OrdinalIgnoreCase)
            ? name.Substring(startIndex: 0, length: name.Length - extension.Length)
            : name;
    }

    /// <summary>
    ///     Renames a file: checks it, does it, and updates the element. Nothing is done if the name did not change.
    /// </summary>
    /// <returns>Null if it was renamed or there was nothing to do; otherwise why not.</returns>
    internal static string RenameFile(DirectoryElement element,
                                      string typedName)
    {
        BatchRenameEntry entry = PlanFile(element: element, typedName: typedName);
        if (entry.Problem != null)
        {
            return entry.Problem;
        }

        if (entry.Unchanged)
        {
            return null;
        }

        List<string> blocked = BatchRenamePreflight.Check(entries: [entry], destination: BatchRenameDestination.SameFolder);
        if (entry.Problem != null)
        {
            return entry.Problem;
        }

        if (blocked.Count > 0)
        {
            return string.Join(separator: Environment.NewLine, values: blocked);
        }

        BatchRenameResult result = BatchRenameExecutor.Execute(entries: [entry], destination: BatchRenameDestination.SameFolder);
        if (!result.Success)
        {
            return result.Error;
        }

        element.UpdatePathAfterRename(newPath: entry.NewPath);
        return null;
    }

    /// <summary>Renames a folder. The same checks as for a file, without the extension and sidecar handling.</summary>
    /// <returns>Null if it was renamed or there was nothing to do; otherwise why not.</returns>
    internal static string RenameFolder(DirectoryElement element,
                                        string typedName)
    {
        string path = element.FileNameWithPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string parent = Path.GetDirectoryName(path: path);
        if (string.IsNullOrEmpty(value: parent))
        {
            return BatchRenameText.Get(key: "mbx_BatchRename_Problem_EmptyName");
        }

        string name = BatchRenamePlanner.Sanitise(name: (typedName ?? string.Empty).Trim(), settings: new BatchRenameSettings());
        if (name.Length == 0)
        {
            return BatchRenameText.Get(key: "mbx_BatchRename_Problem_EmptyName");
        }

        if (BatchRenamePlanner.IsReservedName(name: name))
        {
            return BatchRenameText.Get(key: "mbx_BatchRename_Problem_Reserved", name);
        }

        string newPath = Path.Combine(path1: parent, path2: name);
        if (string.Equals(a: newPath, b: path, comparisonType: StringComparison.Ordinal))
        {
            return null;
        }

        // a name that only differs in case is the same folder to Windows, so it is not a clash with itself
        bool caseOnly = string.Equals(a: newPath, b: path, comparisonType: StringComparison.OrdinalIgnoreCase);
        if (!caseOnly &&
            BatchRenameSources.PathExists(path: newPath))
        {
            return BatchRenameText.Get(key: "mbx_BatchRename_Problem_FileExists");
        }

        if (newPath.Length > LongPathSupport.MaxPathLength)
        {
            return BatchRenameText.Get(key: "mbx_BatchRename_Problem_PathTooLong");
        }

        try
        {
            if (caseOnly)
            {
                string temporary = path + "." + Guid.NewGuid().ToString(format: "N") + ".gtn-rename";
                Directory.Move(sourceDirName: path, destDirName: temporary);
                try
                {
                    Directory.Move(sourceDirName: temporary, destDirName: newPath);
                }
                catch
                {
                    Directory.Move(sourceDirName: temporary, destDirName: path); // put it back under its own name
                    throw;
                }
            }
            else
            {
                Directory.Move(sourceDirName: path, destDirName: newPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }

        element.UpdatePathAfterRename(newPath: newPath);
        return null;
    }
}
