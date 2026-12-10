using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One row of the file list: a thin, display-only wrapper around a <see cref="DirectoryElement" /> (a file, a
///     sub-folder, the ".." entry or a drive). The values are read from the model on demand, so after ExifTool has
///     delivered metadata or an edit changed a value, <see cref="Refresh" /> is all the grid needs to redraw the row.
///     The same row object serves the details grid and the thumbnail tiles.
/// </summary>
public sealed class FileRowViewModel : ObservableObject
{
    private Bitmap _thumbnail;
    private bool _isSelected;

    private readonly string _flatRoot;

    /// <param name="element">The model element this row shows.</param>
    /// <param name="flatRoot">In flat mode the folder that was opened: files then show their path relative to it.</param>
    public FileRowViewModel(DirectoryElement element,
                            string flatRoot = null)
    {
        Element = element;
        _flatRoot = flatRoot;
    }

    /// <summary>The model element behind the row.</summary>
    public DirectoryElement Element { get; }

    /// <summary>
    ///     The name shown in the first column: file or folder name, ".." or the drive. In flat mode a file shows its path
    ///     relative to the opened folder (WinForms showed the bare name, so equal names from different folders looked alike).
    /// </summary>
    public string Name => _flatRoot != null && Element.Type == DirectoryElement.ElementType.File
        ? System.IO.Path.GetRelativePath(relativeTo: _flatRoot, path: Element.FileNameWithPath)
        : Element.DisplayName;

    /// <summary>The tooltip of the name: the full path of a file (null for folders and drives, which show no tooltip).</summary>
    public string FullPath => Element.Type == DirectoryElement.ElementType.File ? Element.FileNameWithPath : null;

    /// <summary>The shell icon of the file type (or folder, drive) shown beside the name in the details grid.</summary>
    public Bitmap Icon => ShellIcons.For(element: Element);

    /// <summary>True for entries that can be opened as a folder (sub-folder, "..", drive).</summary>
    public bool IsFolder => Element.Type != DirectoryElement.ElementType.File;

    /// <summary>
    ///     What a tile shows in place of a picture: the file type in capitals ("JPG"), or the kind of folder entry.
    /// </summary>
    public string Kind => Element.Type switch
    {
        DirectoryElement.ElementType.File => Element.Extension.TrimStart('.').ToUpperInvariant(),
        DirectoryElement.ElementType.ParentDirectory => Local(key: "tsb_OneFolderUp", fallback: "Up"),
        DirectoryElement.ElementType.Drive => Local(key: "Generic_Drive", fallback: "Drive"),
        _ => Local(key: "Generic_Folder", fallback: "Folder")
    };

    private static string Local(string key,
                                string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: GeoTagNinja.Helpers.UI.HelperControlAndMessageBoxHandling.FakeControlTypes.Generic, fallback: fallback);
    }

    /// <summary>True when the file has edits that are not written yet.</summary>
    public bool IsDirty => Element.HasDirtyAttributes();

    /// <summary>
    ///     GPS position as text ("lat;lng"), or empty when the file has none (or isn't read yet). Not a stored attribute:
    ///     like the WinForms list, it is put together from the newest latitude and longitude (so a staged edit shows).
    /// </summary>
    public string Coordinates
    {
        get
        {
            if (IsFolder)
            {
                return string.Empty;
            }

            string latitude = NewestValue(attribute: ElementAttribute.GPSLatitude);
            string longitude = NewestValue(attribute: ElementAttribute.GPSLongitude);
            return latitude.Length == 0 && longitude.Length == 0 ? string.Empty : $"{latitude};{longitude}";
        }
    }

    public string TakenDate => Get(attribute: ElementAttribute.TakenDate);

    public string City => Get(attribute: ElementAttribute.City);

    public string Country => Get(attribute: ElementAttribute.Country);

    public string Make => Get(attribute: ElementAttribute.Make);

    public string Model => Get(attribute: ElementAttribute.Model);

    /// <summary>
    ///     The thumbnail picture, or null while there is none (not made yet, a folder, or the tile is off screen: see
    ///     <see cref="ReleaseThumbnail" />).
    /// </summary>
    public Bitmap Thumbnail
    {
        get => _thumbnail;
        private set => SetProperty(field: ref _thumbnail, newValue: value);
    }

    /// <summary>Whether the row is selected (shared by the grid and the tiles through <see cref="MainViewModel" />).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(field: ref _isSelected, newValue: value);
    }

    /// <summary>
    ///     True while a tile for this row exists on screen. Only such rows decode their thumbnail, so a folder of
    ///     thousands of files holds a few dozen bitmaps, not thousands.
    /// </summary>
    internal bool IsOnScreen { get; set; }

    /// <summary>
    ///     Tells the grid that every value of this row may have changed (new metadata read, edit staged or written).
    ///     Must be called on the UI thread.
    /// </summary>
    public void Refresh()
    {
        OnPropertyChanged(propertyName: string.Empty);
        OnPropertyChanged(propertyName: "Item[]"); // the grid's cells bind through the indexer
    }

    /// <summary>
    ///     The text of the cell of a column (<see cref="FileListColumnCatalogue" /> keys: the attribute name, or "FileName").
    ///     The details grid builds its columns from the user's layout, so it binds to this instead of to fixed properties.
    /// </summary>
    public string this[string key] => key == FileListColumnCatalogue.FileName ? Name : FileListColumnCatalogue.CellText(element: Element, key: key);

    /// <summary>
    ///     Shows the thumbnail from Core's cache, when it is there (it is cheap: a small JPEG). Does nothing for folders
    ///     or when the thumbnail hasn't been made yet; the thumbnail service reports again when it has. UI thread only.
    /// </summary>
    /// <param name="bucket">The cache size the thumbnail service works at.</param>
    internal void LoadThumbnail(int bucket)
    {
        if (IsFolder || Thumbnail != null)
        {
            return;
        }

        byte[] jpeg = ThumbnailCache.TryGetBytes(fileNameWithPath: Element.FileNameWithPath, size: bucket);
        if (jpeg != null)
        {
            Thumbnail = SkiaAvalonia.FromJpeg(jpeg: jpeg);
        }
    }

    /// <summary>Drops the decoded picture (the tile scrolled away); the JPEG stays in Core's cache. UI thread only.</summary>
    internal void ReleaseThumbnail()
    {
        Bitmap old = Thumbnail;
        Thumbnail = null;
        old?.Dispose();
    }

    /// <summary>The attribute's newest version (original or staged edit) in the display format, or "" when it has none.</summary>
    private string NewestValue(ElementAttribute attribute)
    {
        return Element.GetAttributeValueAsString(
            attribute: attribute,
            version: Element.GetMaxAttributeVersion(attribute: attribute),
            notFoundValue: string.Empty,
            context: ValueFormatContext.Display);
    }

    /// <summary>Folders have no metadata; for files the newest value is shown in the display format.</summary>
    private string Get(ElementAttribute attribute)
    {
        return IsFolder ? string.Empty : Element.GetAttributeValueAsString(attribute: attribute, notFoundValue: string.Empty);
    }
}
