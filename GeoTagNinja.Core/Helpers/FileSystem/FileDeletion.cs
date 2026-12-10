using GeoTagNinja.Model;
using Microsoft.VisualBasic.FileIO;
using NLog;
using System;
using System.Collections.Generic;
using System.IO;

namespace GeoTagNinja.Helpers.FileSystem;

/// <summary>What deleting a selection of the file list did.</summary>
internal sealed class FileDeletionResult
{
    /// <summary>The items that are gone (their rows and elements are to be removed).</summary>
    public List<DirectoryElement> Deleted { get; } = [];

    /// <summary>Items that were left alone because they have unsaved changes or are being saved.</summary>
    public List<DirectoryElement> Busy { get; } = [];

    /// <summary>Items whose deletion failed, with the reason.</summary>
    public List<(DirectoryElement element, string error)> Failed { get; } = [];
}

/// <summary>
///     Deletes files (with their XMP sidecars) and folders picked in the file list: to the Recycle Bin, or for good.
///     UI-free; the caller asks for confirmation first and tells the user what <see cref="FileDeletionResult" /> says.
/// </summary>
internal static class FileDeletion
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>Only files and sub-folders can be deleted; drives and the ".." entry never.</summary>
    internal static bool CanDelete(DirectoryElement element)
    {
        return element.Type is DirectoryElement.ElementType.File or DirectoryElement.ElementType.SubDirectory;
    }

    /// <summary>
    ///     Deletes what can be. A file with changes that have not been saved yet (they would be lost, and a save could
    ///     then fail on a missing file) is not touched, and nor is anything while a save is running. One item failing
    ///     does not stop the others.
    /// </summary>
    /// <param name="items">What is selected; anything that <see cref="CanDelete" /> rejects is ignored.</param>
    /// <param name="permanently">True to delete for good, false to send to the Recycle Bin.</param>
    internal static FileDeletionResult Delete(IEnumerable<DirectoryElement> items,
                                              bool permanently)
    {
        FileDeletionResult result = new();
        RecycleOption recycle = permanently
            ? RecycleOption.DeletePermanently
            : RecycleOption.SendToRecycleBin;

        foreach (DirectoryElement element in items)
        {
            if (!CanDelete(element: element))
            {
                continue;
            }

            if (element.Type == DirectoryElement.ElementType.File &&
                (FileLocking.FilesAreBeingSaved || element.HasDirtyAttributes()))
            {
                result.Busy.Add(item: element);
                continue;
            }

            try
            {
                if (element.Type == DirectoryElement.ElementType.File)
                {
                    if (File.Exists(path: element.FileNameWithPath))
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file: element.FileNameWithPath, showUI: UIOption.OnlyErrorDialogs, recycle: recycle);
                    }

                    if (element.SidecarFile is { Exists: true })
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file: element.SidecarFile.FullName, showUI: UIOption.OnlyErrorDialogs, recycle: recycle);
                    }
                }
                else if (Directory.Exists(path: element.FileNameWithPath))
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(directory: element.FileNameWithPath, showUI: UIOption.OnlyErrorDialogs, recycle: recycle);
                }

                result.Deleted.Add(item: element);
            }
            catch (Exception ex)
            {
                Log.Error(exception: ex, message: $"Deletion failed for: {element.ItemNameWithoutPath}");
                result.Failed.Add(item: (element, ex.Message));
            }
        }

        return result;
    }
}
