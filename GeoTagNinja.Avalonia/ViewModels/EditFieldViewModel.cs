using GeoTagNinja.Avalonia.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using GeoTagNinja.Helpers.Localisation;
using System;
using System.Collections.Generic;
using System.Globalization;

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

    /// <summary>The number in the box for a number field (null = empty). Kept in step with <see cref="Text" />, which is invariant.</summary>
    [ObservableProperty]
    private decimal? _numberValue;

    /// <summary>For the offset field: the zone picked in the drop-down.</summary>
    [ObservableProperty]
    private string _selectedZone = string.Empty;

    /// <summary>For the offset field: whether the daylight saving offset of the zone is the one to use.</summary>
    [ObservableProperty]
    private bool _useDst;

    private bool _syncingNumber;

    internal EditFieldViewModel(EditFileViewModel owner,
                                EditFieldDefinition definition)
    {
        _owner = owner;
        Definition = definition;
        Caption = CaptionFor(attribute: definition.Attribute);
        Choices = definition.Kind switch
        {
            EditFieldKind.Choice when definition.Attribute == SourcesAndAttributes.ElementAttribute.Country => Countries.GetCountries(),
            EditFieldKind.Choice => Countries.GetCountryCodes(),
            EditFieldKind.Offset => TimeZones.GetTimeZones(),
            _ => []
        };
    }

    /// <summary>Caption of the "use DST" tick next to the time zone drop-down.</summary>
    public string UseDstCaption { get; } = LocalisedOr(controlName: "ckb_UseDST", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox, fallback: "Use DST");

    /// <summary>The entries of the drop-down, for the choice and offset kinds.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>True for a number box (NumericUpDown).</summary>
    public bool IsNumber => Definition.Kind == EditFieldKind.Number;

    /// <summary>True for a drop-down the user can also type into (ComboBox).</summary>
    public bool IsChoice => Definition.Kind == EditFieldKind.Choice;

    /// <summary>True for the time zone offset (ComboBox, DST tick and a read-only box).</summary>
    public bool IsOffset => Definition.Kind == EditFieldKind.Offset;

    /// <summary>True for a plain text box (single or several lines, or a list).</summary>
    public bool IsText => !IsNumber && !IsChoice && !IsOffset;

    /// <summary>Lowest value of a number box.</summary>
    public decimal MinValue => (decimal)(Definition.Min ?? -1000000);

    /// <summary>Highest value of a number box.</summary>
    public decimal MaxValue => (decimal)(Definition.Max ?? 1000000);

    /// <summary>Format of a number box: its decimal places.</summary>
    public string NumberFormat => $"F{Definition.Decimals}";

    /// <summary>Smallest step of a number box.</summary>
    public decimal Step => Definition.Decimals >= 6 ? 0.000001m : Definition.Decimals == 2 ? 0.01m : 1m;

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
        if (IsNumber)
        {
            ShowNumber();
        }

        if (IsOffset)
        {
            // Like WinForms: the zone drop-down starts blank (a stored offset does not say which zone it was); only the offset shows.
            SelectedZone = string.Empty;
            UseDst = false;
        }

        _suppressNotification = false;
    }

    /// <summary>Puts <see cref="Text" /> in the number box.</summary>
    private void ShowNumber()
    {
        _syncingNumber = true;
        NumberValue = decimal.TryParse(s: Text, style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out decimal number) ? number : null;
        _syncingNumber = false;
    }

    partial void OnNumberValueChanged(decimal? value)
    {
        if (!_syncingNumber && !_suppressNotification)
        {
            Text = value == null ? string.Empty : value.Value.ToString(provider: CultureInfo.InvariantCulture);
        }
    }

    partial void OnSelectedZoneChanged(string value)
    {
        UpdateOffset();
    }

    partial void OnUseDstChanged(bool value)
    {
        UpdateOffset();
    }

    /// <summary>
    ///     The offset field's text from the zone and the DST tick: the zone list items read "(+01:00) / (+02:00) name", so
    ///     the standard offset is characters 1-6 and the daylight saving one 8-13 (as in WinForms).
    /// </summary>
    private void UpdateOffset()
    {
        if (!IsOffset || _suppressNotification || string.IsNullOrEmpty(value: SelectedZone))
        {
            return;
        }

        try
        {
            Text = SelectedZone.Substring(startIndex: UseDst ? 8 : 1, length: 6);
        }
        catch (ArgumentOutOfRangeException)
        {
            Text = string.Empty;
        }
    }

    partial void OnTextChanged(string value)
    {
        if (!_suppressNotification)
        {
            _owner.FieldTyped(field: this);
        }
    }

    private static string LocalisedOr(string controlName,
                                      HelperControlAndMessageBoxHandling.FakeControlTypes type,
                                      string fallback)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: controlName, fakeControlType: type);
        return string.IsNullOrWhiteSpace(value: text) || string.Equals(a: text, b: controlName, comparisonType: StringComparison.Ordinal)
            ? fallback
            : Mnemonics.Strip(caption: text);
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
                return Mnemonics.Strip(caption: text);
            }
        }

        return name;
    }
}
