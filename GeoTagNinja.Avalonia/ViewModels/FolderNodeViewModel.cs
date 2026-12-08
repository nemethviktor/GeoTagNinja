using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers.FileSystem;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One folder (or drive) in the folder tree. Its sub-folders are only read when the node is first expanded, off the
///     UI thread (a sleeping disk or a disconnected network drive must not freeze the window); until then it holds a
///     single empty placeholder child so the tree draws an expander arrow for it.
/// </summary>
public sealed partial class FolderNodeViewModel : ObservableObject
{
    /// <summary>True once the real children replaced the placeholder (or loading has started).</summary>
    private bool _childrenRequested;

    private Task _loading = Task.CompletedTask;

    /// <summary>Whether the node is expanded in the tree. Expanding it for the first time loads its sub-folders.</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <param name="name">The label: the folder name, or the drive ("C:\").</param>
    /// <param name="fullPath">The folder's full path.</param>
    /// <param name="isPlaceholder">True for the empty child that stands in for "not read yet".</param>
    public FolderNodeViewModel(string name,
                               string fullPath,
                               bool isPlaceholder = false)
    {
        Name = name;
        FullPath = fullPath;
        IsPlaceholder = isPlaceholder;
        if (!isPlaceholder)
        {
            Children.Add(item: new FolderNodeViewModel(name: string.Empty, fullPath: string.Empty, isPlaceholder: true));
        }
    }

    /// <summary>What the tree shows for the node.</summary>
    public string Name { get; }

    /// <summary>The folder's full path (empty for a placeholder).</summary>
    public string FullPath { get; }

    /// <summary>True for the "not read yet" stand-in child, which the tree must not select or navigate to.</summary>
    public bool IsPlaceholder { get; }

    /// <summary>The sub-folders (or just the placeholder before they are read).</summary>
    public ObservableCollection<FolderNodeViewModel> Children { get; } = [];

    /// <summary>
    ///     Reads the sub-folders if that hasn't happened yet. Safe to call repeatedly or concurrently: the work runs
    ///     once and every caller waits for it.
    /// </summary>
    public Task EnsureChildrenLoadedAsync()
    {
        if (!_childrenRequested)
        {
            _childrenRequested = true;
            _loading = LoadChildrenAsync();
        }

        return _loading;
    }

    /// <summary>The loaded child with this full path (case-insensitive), or null.</summary>
    public FolderNodeViewModel FindChild(string fullPath)
    {
        string wanted = FolderBookmarks.Normalise(path: fullPath);
        return Children.FirstOrDefault(predicate: child => !child.IsPlaceholder &&
                                                           string.Equals(a: FolderBookmarks.Normalise(path: child.FullPath), b: wanted,
                                                               comparisonType: System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Starts loading the first time the node is expanded.</summary>
    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
        {
            _ = EnsureChildrenLoadedAsync();
        }
    }

    private async Task LoadChildrenAsync()
    {
        System.Collections.Generic.IReadOnlyList<FolderTreeSource.FolderEntry> entries =
            await Task.Run(function: () => FolderTreeSource.GetChildren(path: FullPath));

        Children.Clear();
        foreach (FolderTreeSource.FolderEntry entry in entries)
        {
            Children.Add(item: new FolderNodeViewModel(name: entry.Name, fullPath: entry.FullPath));
        }
    }
}
