using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Model;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One row of the file list: a thin, display-only wrapper around a <see cref="DirectoryElement" /> (a file, a
///     sub-folder, the ".." entry or a drive). The values are read from the model on demand, so after ExifTool has
///     delivered metadata or an edit changed a value, <see cref="Refresh" /> is all the grid needs to redraw the row.
/// </summary>
public sealed class FileRowViewModel : ObservableObject
{
    /// <param name="element">The model element this row shows.</param>
    public FileRowViewModel(DirectoryElement element)
    {
        Element = element;
    }

    /// <summary>The model element behind the row.</summary>
    public DirectoryElement Element { get; }

    /// <summary>The name shown in the first column: file or folder name, ".." or the drive.</summary>
    public string Name => Element.DisplayName;

    /// <summary>True for entries that can be opened as a folder (sub-folder, "..", drive).</summary>
    public bool IsFolder => Element.Type != DirectoryElement.ElementType.File;

    /// <summary>True when the file has edits that are not written yet.</summary>
    public bool IsDirty => Element.HasDirtyAttributes();

    /// <summary>GPS position as text ("lat; lng"), or empty when the file has none (or isn't read yet).</summary>
    public string Coordinates => Get(attribute: ElementAttribute.Coordinates);

    public string TakenDate => Get(attribute: ElementAttribute.TakenDate);

    public string City => Get(attribute: ElementAttribute.City);

    public string Country => Get(attribute: ElementAttribute.Country);

    public string Make => Get(attribute: ElementAttribute.Make);

    public string Model => Get(attribute: ElementAttribute.Model);

    /// <summary>
    ///     Tells the grid that every value of this row may have changed (new metadata read, edit staged or written).
    ///     Must be called on the UI thread.
    /// </summary>
    public void Refresh()
    {
        OnPropertyChanged(propertyName: string.Empty);
    }

    /// <summary>Folders have no metadata; for files the newest value is shown in the display format.</summary>
    private string Get(ElementAttribute attribute)
    {
        return IsFolder ? string.Empty : Element.GetAttributeValueAsString(attribute: attribute, notFoundValue: string.Empty);
    }
}
