using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>One line of the Exif tab as the grid binds it.</summary>
/// <param name="Tag">The tag's name.</param>
/// <param name="Original">What the file holds.</param>
/// <param name="Modified">What is waiting to be saved (blank when nothing).</param>
/// <param name="Changed">Whether something differing is waiting; the line is drawn like an edited row.</param>
public sealed record ExifRowViewModel(string Tag,
                                      string Original,
                                      string Modified,
                                      bool Changed);

/// <summary>
///     The Exif tab beside the map: for the selected file, every tag the app tracks as the value in the file next to the
///     unsaved one. The rows come from Core's <see cref="ExifRows" />; this class only decides when to rebuild them:
///     when the selection changes and, unlike the WinForms list (which went stale until you re-selected), whenever the
///     shown file's values change (an edit, a save, a discard, or its metadata finishing loading).
/// </summary>
public sealed partial class ExifViewModel : ObservableObject
{
    private IReadOnlyList<DirectoryElement> _selection = [];

    /// <summary>The file whose values are shown: the first selected file.</summary>
    private DirectoryElement _shown;

    /// <summary>The lines of the grid.</summary>
    public ObservableCollection<ExifRowViewModel> Rows { get; } = [];

    /// <summary>The file's name above the list, with a note when several files are selected.</summary>
    [ObservableProperty]
    private string _header = "";

    /// <summary>Only the lines with something unsaved.</summary>
    [ObservableProperty]
    private bool _changedOnly;

    // captions, read from the language strings by LoadCaptions
    [ObservableProperty]
    private string _tagCaption = "Exif (GTN Internal) Tag";

    [ObservableProperty]
    private string _originalCaption = "Original (Saved) Value";

    [ObservableProperty]
    private string _modifiedCaption = "Modified (Unsaved) Value";

    [ObservableProperty]
    private string _changedOnlyCaption = "Changed only";

    [ObservableProperty]
    private string _mapTabCaption = "Map";

    [ObservableProperty]
    private string _exifTabCaption = "Exif";

    /// <summary>Reads the captions from the app language (the WinForms list's own keys where there are some).</summary>
    internal void LoadCaptions()
    {
        static string Text(string key,
                           string fallback,
                           HelperControlAndMessageBoxHandling.FakeControlTypes type = HelperControlAndMessageBoxHandling.FakeControlTypes.Label)
        {
            return EditFieldViewModel.LocalisedOr(controlName: key, type: type, fallback: fallback);
        }

        TagCaption = Text(key: "clh_ExifTag", fallback: "Exif (GTN Internal) Tag");
        OriginalCaption = Text(key: "clh_OriginalValue", fallback: "Original (Saved) Value");
        ModifiedCaption = Text(key: "clh_ModifiedValue", fallback: "Modified (Unsaved) Value");
        ChangedOnlyCaption = Text(key: "ckb_ExifChangedOnly", fallback: "Changed only", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox);
        MapTabCaption = Text(key: "tpg_Map", fallback: "Map", type: HelperControlAndMessageBoxHandling.FakeControlTypes.TabPage);
        ExifTabCaption = Text(key: "tpg_Exif", fallback: "Exif", type: HelperControlAndMessageBoxHandling.FakeControlTypes.TabPage);
        Rebuild();
    }

    /// <summary>The selection changed: shows the first selected file (a folder or nothing gives an empty list).</summary>
    internal void Show(IReadOnlyList<DirectoryElement> selection)
    {
        _selection = selection;
        _shown = selection.FirstOrDefault(predicate: element => element.Type == DirectoryElement.ElementType.File);
        Rebuild();
    }

    /// <summary>A file's values changed (edit staged, saved or discarded, metadata read): redraws if it is the one shown.</summary>
    internal void Refresh(DirectoryElement element)
    {
        if (ReferenceEquals(objA: element, objB: _shown))
        {
            Rebuild();
        }
    }

    partial void OnChangedOnlyChanged(bool value)
    {
        Rebuild();
    }

    private void Rebuild()
    {
        Rows.Clear();
        foreach (ExifRow row in ExifRows.Build(file: _shown, changedOnly: ChangedOnly))
        {
            Rows.Add(item: new ExifRowViewModel(Tag: row.Tag, Original: row.Original, Modified: row.Modified, Changed: row.Changed));
        }

        int files = _selection.Count(predicate: element => element.Type == DirectoryElement.ElementType.File);
        Header = _shown == null
            ? EditFieldViewModel.LocalisedOr(controlName: "lbl_ExifNothingSelected", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Select a file to see its Exif values.")
            : files > 1
                ? _shown.ItemNameWithoutPath + " " + string.Format(
                    format: EditFieldViewModel.LocalisedOr(controlName: "lbl_ExifSeveralSelected", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "(the first of {0} selected files)"),
                    arg0: files)
                : _shown.ItemNameWithoutPath;
    }
}
