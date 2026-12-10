using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Model;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     What renaming, moving and deleting files on disk does to the list: the dialogs and the disk work are elsewhere
///     (<c>MainWindow.FileOperations</c>, Core's <c>BatchRenameExecutor</c>, <c>SingleRename</c>, <c>FileDeletion</c>);
///     this brings the rows and the model up to date afterwards.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The selected files in the order they are listed (what Batch Rename numbers them in), folders left out.</summary>
    internal List<DirectoryElement> SelectedFilesInListOrder()
    {
        HashSet<FileRowViewModel> selected = [.. SelectedRows];
        return Rows.Where(predicate: row => selected.Contains(item: row) && !row.IsFolder).Select(selector: row => row.Element).ToList();
    }

    /// <summary>The selected files and sub-folders (what Delete and F2 work on), in the order they are listed.</summary>
    internal List<DirectoryElement> SelectedDeletableInListOrder()
    {
        HashSet<FileRowViewModel> selected = [.. SelectedRows];
        return Rows.Where(predicate: row => selected.Contains(item: row) && FileDeletion.CanDelete(element: row.Element)).Select(selector: row => row.Element).ToList();
    }

    /// <summary>Takes elements that are gone from the disk (deleted, or moved to another folder) out of the list and the model.</summary>
    internal void RemoveElements(IReadOnlyCollection<DirectoryElement> gone)
    {
        if (gone.Count == 0)
        {
            return;
        }

        HashSet<DirectoryElement> set = [.. gone];
        _ = _allRows.RemoveAll(match: row => set.Contains(item: row.Element));
        foreach (DirectoryElement element in gone)
        {
            _ = _rowsByElement.Remove(key: element);
            _ = HelperVariables.DirectoryElements.Remove(item: element);
        }

        RebuildRows();
    }

    /// <summary>
    ///     Brings the list up to date after files were renamed in place: the name column (and so the sort order) and the
    ///     rows that show the path.
    /// </summary>
    internal void AfterRename(IEnumerable<DirectoryElement> renamed)
    {
        foreach (DirectoryElement element in renamed)
        {
            RefreshRow(directoryElement: element);
        }

        RebuildRows();
    }

    /// <summary>
    ///     Brings the list up to date after a batch rename: files that stayed in their folder show their new name, files
    ///     moved to another folder leave the list, and copies change nothing here (the originals are as they were).
    /// </summary>
    internal void ApplyBatchRename(IEnumerable<BatchRenameEntry> applied,
                                   BatchRenameDestination destination)
    {
        if (destination == BatchRenameDestination.CopyToFolder)
        {
            return;
        }

        List<DirectoryElement> renamed = [];
        List<DirectoryElement> moved = [];
        foreach (BatchRenameEntry entry in applied)
        {
            DirectoryElement element = (DirectoryElement)entry.Source.Tag;
            bool sameFolder = string.Equals(a: System.IO.Path.GetDirectoryName(path: entry.NewPath),
                b: System.IO.Path.GetDirectoryName(path: entry.Source.FullPath), comparisonType: System.StringComparison.OrdinalIgnoreCase);
            if (sameFolder)
            {
                element.UpdatePathAfterRename(newPath: entry.NewPath);
                renamed.Add(item: element);
            }
            else
            {
                moved.Add(item: element);
            }
        }

        RemoveElements(gone: moved);
        AfterRename(renamed: renamed);
    }
}
