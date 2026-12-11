using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace GeoTagNinja.ViewModels;

/// <summary>
///     The folder tree at the left of the main window: the drives and their folders, the favourite folders, whether the
///     tree is shown and how wide. What it lists and how favourites behave is Core's <see cref="FolderTreeSource" /> and
///     <see cref="FolderBookmarks" /> (shared with the WinForms tree); the stored choices use the same settings rows as
///     WinForms, so the two apps agree.
/// </summary>
public sealed partial class FolderTreeViewModel : ObservableObject
{
    private const string SettingsTab = "generic";
    private const string VisibleSettingId = "folderTreeVisible";
    private const string WidthSettingId = "folderTreeWidth";
    private const string BookmarksSettingId = "folderBookmarks";

    /// <summary>Width of the tree column when nothing is stored yet.</summary>
    public const int DefaultWidth = 260;

    /// <summary>True while the tree is being moved to a folder by code, so that doesn't count as the user choosing it.</summary>
    private bool _selectingByCode;

    /// <summary>Counts select-folder requests; a newer one makes an older, still expanding one give up.</summary>
    private int _selectRequest;

    /// <summary>True while the stored settings are being applied, so applying them is not stored again.</summary>
    private bool _initialising;

    private FolderBookmarks _bookmarks = new();

    /// <summary>The node selected in the tree. A selection made by the user raises <see cref="FolderChosen" />.</summary>
    [ObservableProperty]
    private FolderNodeViewModel _selectedNode;

    /// <summary>Whether the tree is shown (View menu, Ctrl+B). Changing it is remembered.</summary>
    [ObservableProperty]
    private bool _isVisible = true;

    /// <summary>The tree's width in pixels, as last stored.</summary>
    public int Width { get; private set; } = DefaultWidth;

    /// <summary>The tree's own captions in the app language (the same resource strings the WinForms tree uses).</summary>
    public FolderTreeCaptions Captions { get; private set; } = new();

    /// <summary>The drives, each the root of its folders.</summary>
    public ObservableCollection<FolderNodeViewModel> Roots { get; } = [];

    /// <summary>The favourite folders, in the order they were added.</summary>
    public IReadOnlyList<string> Favourites => _bookmarks.Paths;

    /// <summary>Raised when the user picks a folder in the tree or in the favourites menu.</summary>
    public event Action<string> FolderChosen;

    /// <summary>
    ///     Loads the stored choices and the drives. Call once the settings database is open (after start-up).
    /// </summary>
    public async Task InitialiseAsync()
    {
        LoadCaptions();
        await LoadStoredChoicesAsync();
    }

    /// <summary>Reads the captions in the current app language (again after the language was changed).</summary>
    public void LoadCaptions()
    {
        Captions = new FolderTreeCaptions
        {
            Title = Text(controlName: "lbl_FolderTree_Title"),
            Favourites = Text(controlName: "tsb_FolderTree_Favourites"),
            AddCurrent = Text(controlName: "tmi_FolderTree_AddCurrent"),
            RemoveCurrent = Text(controlName: "tmi_FolderTree_RemoveCurrent"),
            AddThis = Text(controlName: "cmi_FolderTree_AddThis"),
            RemoveThis = Text(controlName: "cmi_FolderTree_RemoveThis"),
            NoFavourites = Text(controlName: "tmi_FolderTree_NoFavourites"),
            Refresh = Text(controlName: "tsb_FolderTree_Refresh"),
            Hide = Text(controlName: "tsb_FolderTree_Hide")
        };
        OnPropertyChanged(propertyName: nameof(Captions));
    }

    private async Task LoadStoredChoicesAsync()
    {
        _bookmarks = FolderBookmarks.Parse(text: Read(settingId: BookmarksSettingId));
        if (int.TryParse(s: Read(settingId: WidthSettingId), style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int width) &&
            width >= 120)
        {
            Width = width;
        }

        // Shown by default (as in WinForms), then whatever the user last chose. Applying the stored value is not a choice.
        _initialising = true;
        IsVisible = Read(settingId: VisibleSettingId) != "false";
        _initialising = false;
        await ReloadRootsAsync();
    }

    /// <summary>Re-reads the drives (a card was inserted, a folder was made). Collapses the tree.</summary>
    public async Task ReloadRootsAsync()
    {
        IReadOnlyList<FolderTreeSource.FolderEntry> roots = await Task.Run(function: FolderTreeSource.GetRoots);
        Roots.Clear();
        foreach (FolderTreeSource.FolderEntry root in roots)
        {
            Roots.Add(item: new FolderNodeViewModel(name: root.Name, fullPath: root.FullPath));
        }
    }

    /// <summary>
    ///     Expands the tree down to a folder and selects it, without that counting as the user choosing it. Used to keep
    ///     the tree on the folder the list shows.
    /// </summary>
    /// <param name="path">The folder; one that isn't below a drive (a network path) is ignored.</param>
    public async Task SelectFolderAsync(string path)
    {
        int request = ++_selectRequest;
        IReadOnlyList<string> chain = FolderTreeSource.AncestorChain(path: path);
        if (chain.Count == 0 || Roots.Count == 0)
        {
            return;
        }

        FolderNodeViewModel node = Roots.FirstOrDefault(predicate: root => string.Equals(
            a: FolderBookmarks.Normalise(path: root.FullPath), b: chain[0], comparisonType: StringComparison.OrdinalIgnoreCase));
        foreach (string next in chain.Skip(count: 1))
        {
            if (node == null)
            {
                return;
            }

            await node.EnsureChildrenLoadedAsync();
            if (request != _selectRequest)
            {
                return; // a newer request took over
            }

            node.IsExpanded = true;
            node = node.FindChild(fullPath: next);
        }

        if (node != null && request == _selectRequest)
        {
            _selectingByCode = true;
            try
            {
                SelectedNode = node;
            }
            finally
            {
                _selectingByCode = false;
            }
        }
    }

    /// <summary>Adds a folder to the favourites (does nothing if it is already there) and stores the list.</summary>
    public void AddFavourite(string path)
    {
        if (_bookmarks.Add(path: path))
        {
            SaveBookmarks();
        }
    }

    /// <summary>Removes a folder from the favourites and stores the list.</summary>
    public void RemoveFavourite(string path)
    {
        if (_bookmarks.Remove(path: path))
        {
            SaveBookmarks();
        }
    }

    /// <summary>Whether a folder is among the favourites.</summary>
    public bool IsFavourite(string path)
    {
        return _bookmarks.Contains(path: path);
    }

    /// <summary>The user picked a favourite (or any folder by path): tells the main window to go there.</summary>
    public void ChooseFolder(string path)
    {
        FolderChosen?.Invoke(obj: path);
    }

    /// <summary>Stores the tree's width after the user dragged the splitter.</summary>
    public void SaveWidth(int width)
    {
        if (width >= 120)
        {
            Width = width;
            MenuSettings.WriteInt(settingId: WidthSettingId, value: width, settingTabPage: SettingsTab);
        }
    }

    /// <summary>A selection made by the user (not by <see cref="SelectFolderAsync" />) opens that folder.</summary>
    partial void OnSelectedNodeChanged(FolderNodeViewModel value)
    {
        if (!_selectingByCode && value is { IsPlaceholder: false })
        {
            FolderChosen?.Invoke(obj: value.FullPath);
        }
    }

    /// <summary>Remembers show/hide, except while the stored value itself is being applied.</summary>
    partial void OnIsVisibleChanged(bool value)
    {
        if (_initialising)
        {
            return;
        }

        MenuSettings.WriteBool(settingId: VisibleSettingId, value: value, settingTabPage: SettingsTab);
    }

    private void SaveBookmarks()
    {
        MenuSettings.Write(settingId: BookmarksSettingId, value: _bookmarks.Serialise(), settingTabPage: SettingsTab);
        OnPropertyChanged(propertyName: nameof(Favourites));
    }

    private static string Text(string controlName)
    {
        return HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: controlName,
            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    }

    private static string Read(string settingId)
    {
        return ApplicationSettings.DataReadSQLiteSettings(
                   dataTable: HelperVariables.DtHelperDataApplicationSettings,
                   settingTabPage: SettingsTab,
                   settingId: settingId) ?? string.Empty;
    }

    /// <summary>The captions of the tree's header and favourites menu.</summary>
    public sealed class FolderTreeCaptions
    {
        public string Title { get; init; } = "Folders";
        public string Favourites { get; init; } = "Favourites";
        public string AddCurrent { get; init; } = "Add current folder";
        public string RemoveCurrent { get; init; } = "Remove current folder";
        public string AddThis { get; init; } = "Add to favourites";
        public string RemoveThis { get; init; } = "Remove from favourites";
        public string NoFavourites { get; init; } = "No favourite folders";
        public string Refresh { get; init; } = "Refresh";
        public string Hide { get; init; } = "Hide";
    }
}
