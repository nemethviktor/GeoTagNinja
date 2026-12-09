using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One field of the edit dialog for the file being shown: its caption, the text in its box, and whether that text is
///     an edit (shown bold) or not accepted (shown with a red border). It reports the user's typing to its owner, which
///     stages it on the file.
/// </summary>
public sealed partial class EditFieldViewModel : ObservableObject
{
    private readonly EditFileViewModel _owner;
    private bool _suppressNotification;

    /// <summary>The text in the box. Typing here stages the edit (through the owner); loading a file does not.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>True when the shown value is an edit that has not been written (bold in the dialog).</summary>
    [ObservableProperty]
    private bool _isEdited;

    /// <summary>True when the text is not a valid number, date or value in range (red border; it is not staged).</summary>
    [ObservableProperty]
    private bool _isInvalid;

    internal EditFieldViewModel(EditFileViewModel owner,
                                EditFieldDefinition definition)
    {
        _owner = owner;
        Definition = definition;
        Caption = CaptionFor(attribute: definition.Attribute);
    }

    internal EditFieldDefinition Definition { get; }

    /// <summary>The label next to the box, in the app's language where the WinForms form had one.</summary>
    public string Caption { get; }

    /// <summary>True for fields that take several lines.</summary>
    public bool IsMultiLine => Definition.Kind == EditFieldKind.MultiLine;

    /// <summary>A hint inside the empty box, for the kinds that need a format.</summary>
    public string Hint => Definition.Kind switch
    {
        EditFieldKind.DateTime => System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern + " " +
                                  System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.LongTimePattern,
        EditFieldKind.List => "a, b, c",
        EditFieldKind.Number when Definition.Min != null => $"{Definition.Min} .. {Definition.Max}",
        _ => string.Empty
    };

    /// <summary>Shows a value in the box without it counting as an edit (used when a file is loaded).</summary>
    internal void Load(string text,
                       bool isEdited)
    {
        _suppressNotification = true;
        Text = text;
        IsEdited = isEdited;
        IsInvalid = false;
        _suppressNotification = false;
    }

    partial void OnTextChanged(string value)
    {
        if (!_suppressNotification)
        {
            _owner.FieldTyped(field: this);
        }
    }

    /// <summary>The localised caption of an attribute (the WinForms label's), or its plain name when there is none.</summary>
    private static string CaptionFor(SourcesAndAttributes.ElementAttribute attribute)
    {
        string name = attribute.ToString();
        foreach (string key in new[] { $"lbl_{name}", $"Generic_{name}" })
        {
            string text = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
            if (!string.IsNullOrWhiteSpace(value: text) && !string.Equals(a: text, b: key, comparisonType: StringComparison.Ordinal))
            {
                return text.Replace(oldValue: "&&", newValue: "&").Replace(oldValue: "&", newValue: "");
            }
        }

        return name;
    }
}
