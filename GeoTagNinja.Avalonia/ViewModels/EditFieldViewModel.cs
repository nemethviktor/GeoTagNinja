using GeoTagNinja.Avalonia.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using GeoTagNinja.Helpers.Localisation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using GeoTagNinja.Helpers.Data;
using System.Globalization;
using System.Threading.Tasks;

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
    private bool _syncingExtras;

    /// <summary>For a coordinate: the same value as degrees, minutes and seconds (typed into, it sets the decimal box).</summary>
    [ObservableProperty]
    private string _sexagesimalText = string.Empty;

    /// <summary>For the image direction: the nearest of the sixteen compass points (-1 for none).</summary>
    [ObservableProperty]
    private int _compassIndex = -1;

    internal EditFieldViewModel(EditFileViewModel owner,
                                EditFieldDefinition definition)
    {
        _owner = owner;
        Definition = definition;
        Caption = CaptionFor(attribute: definition.Attribute);
        string tipKey = definition.Attribute switch
        {
            SourcesAndAttributes.ElementAttribute.GPSLatitude => "ttp_GPSDataPaste",
            SourcesAndAttributes.ElementAttribute.OffsetTime => "ttp_OffsetTime",
            _ => string.Empty
        };
        if (tipKey.Length > 0)
        {
            InfoTip = LocalisedOr(controlName: tipKey, type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolTip, fallback: string.Empty);
        }
        RefreshHistory();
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

    /// <summary>True for latitude and longitude (and the destination ones): they also have a degrees-minutes-seconds box.</summary>
    public bool HasSexagesimal => IsLatitudeAxis || IsLongitudeAxis;

    private bool IsLatitudeAxis => Definition.Attribute is SourcesAndAttributes.ElementAttribute.GPSLatitude or SourcesAndAttributes.ElementAttribute.GPSDestLatitude;

    private bool IsLongitudeAxis => Definition.Attribute is SourcesAndAttributes.ElementAttribute.GPSLongitude or SourcesAndAttributes.ElementAttribute.GPSDestLongitude;

    /// <summary>True for the image direction, which has a compass drop-down beside it.</summary>
    public bool HasCompass => Definition.Attribute == SourcesAndAttributes.ElementAttribute.GPSImgDirection;

    /// <summary>The compass points the drop-down offers.</summary>
    public IReadOnlyList<string> CompassPoints => EditLocation.CompassPoints;

    /// <summary>True for the altitude, which has a "Get from Web" button.</summary>
    public bool HasWebAltitude => Definition.Attribute == SourcesAndAttributes.ElementAttribute.GPSAltitude;

    /// <summary>Caption of the altitude's "Get from Web" button.</summary>
    public string WebAltitudeCaption { get; } = LocalisedOr(controlName: "btn_GetAltitudeFromWeb", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Get from Web");

    /// <summary>The explanation the WinForms form showed as a tooltip on an info icon (coordinates, time zone), or empty.</summary>
    public string InfoTip { get; private set; } = string.Empty;

    /// <summary>True when there is an <see cref="InfoTip" /> (the info icon shows).</summary>
    public bool HasInfoTip => InfoTip.Length > 0;

    /// <summary>"Get from Web" for the altitude: the elevation GeoNames has for the position in the boxes.</summary>
    [RelayCommand]
    private async Task GetAltitudeFromWebAsync()
    {
        await _owner.GetAltitudeFromWebAsync(altitudeField: this);
    }

    /// <summary>The entries of the drop-down, for the choice and offset kinds.</summary>
    public IReadOnlyList<string> Choices { get; }

    /// <summary>True for a number box (NumericUpDown).</summary>
    public bool IsNumber => Definition.Kind == EditFieldKind.Number;

    /// <summary>True for a drop-down the user can also type into (ComboBox).</summary>
    public bool IsChoice => Definition.Kind == EditFieldKind.Choice;

    /// <summary>True for the time zone offset (ComboBox, DST tick and a read-only box).</summary>
    public bool IsOffset => Definition.Kind == EditFieldKind.Offset;

    /// <summary>True for a plain text box (a single line without history, or several lines).</summary>
    public bool IsText => Definition.Kind is EditFieldKind.Text or EditFieldKind.MultiLine && !HasHistory;

    /// <summary>True for a keyword-style list: an entry box that adds on Enter, and the list below it.</summary>
    public bool IsList => Definition.Kind == EditFieldKind.List;

    /// <summary>True for the free-text fields that have the "..." menu (insert from, copy to, recent values).</summary>
    public bool HasMenu => Definition.Kind is EditFieldKind.Text or EditFieldKind.MultiLine or EditFieldKind.List ||
                           Definition.Attribute == SourcesAndAttributes.ElementAttribute.Country;

    /// <summary>
    ///     True for the fields the "Insert from" and "Copy to" menus list as the other end. The country drop-down has the
    ///     "..." button (as in WinForms) but is not one of them, and it keeps no history.
    /// </summary>
    public bool IsMenuTarget => HasMenu && !IsChoice;

    /// <summary>The picked entry of a choice drop-down (country, country code); the blank entry clears the value.</summary>
    public string ChoiceItem
    {
        get => Text ?? string.Empty;
        set => Text = value ?? string.Empty;
    }

    /// <summary>
    ///     True for a single-line free-text field that offers what was typed there before: an editable drop-down, as in
    ///     WinForms. The Location tab's own text fields (state, city, sublocation) stay plain text boxes with the menu.
    /// </summary>
    public bool HasHistory => Definition.Kind == EditFieldKind.Text &&
                              Definition.Attribute is not (SourcesAndAttributes.ElementAttribute.State or SourcesAndAttributes.ElementAttribute.City or SourcesAndAttributes.ElementAttribute.Sublocation);

    /// <summary>The values remembered for this field, most recently used first (history drop-down and list entry box).</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _history = [];

    /// <summary>Reads the remembered values again (after one was forgotten).</summary>
    internal void RefreshHistory()
    {
        if (HasHistory || IsList)
        {
            History = FieldHistory.Read(attributeName: SourcesAndAttributes.GetElementAttributesName(attributeToFind: Definition.Attribute));
        }
    }

    /// <summary>For a list field: the items shown.</summary>
    public ObservableCollection<string> Items { get; } = [];

    /// <summary>For a list field: what is typed in the entry box (added on Enter).</summary>
    [ObservableProperty]
    private string _entryText = string.Empty;

    private bool _syncingList;

    /// <summary>Adds what was typed in the entry box to the list (unless blank or already there) and stages the list.</summary>
    internal void AddEntry(string text)
    {
        TagList current = TagList.From(items: Items);
        TagList updated = current.With(item: text);
        EntryText = string.Empty;
        if (!updated.Equals(other: current))
        {
            StageItems(items: updated);
        }
    }

    /// <summary>Removes the given items from the list and stages the list.</summary>
    internal void RemoveItems(IEnumerable<string> toRemove)
    {
        TagList updated = TagList.From(items: Items);
        foreach (string item in toRemove)
        {
            updated = updated.Without(item: item);
        }

        StageItems(items: updated);
    }

    /// <summary>Shows these items and stages them as the edit (the text is the items, one per line).</summary>
    internal void StageItems(TagList items)
    {
        _syncingList = true;
        ReplaceItems(items: items);
        Text = items.IsEmpty ? string.Empty : string.Join(separator: "\n", values: items);
        _syncingList = false;
    }

    private void ReplaceItems(TagList items)
    {
        Items.Clear();
        foreach (string item in items)
        {
            Items.Add(item: item);
        }
    }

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

    /// <summary>Minimum height of a text box: a few lines for a multi-line field.</summary>
    public double BoxMinHeight => IsMultiLine ? 72 : 32;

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

    /// <summary>
    ///     Selects the zone-list entry that has the given offset and ticks "use DST" when only its daylight saving offset
    ///     matches, without staging anything (the offset text is already staged). Used after "Get from web", so the
    ///     drop-down shows the zone the place is in. Leaves the drop-down alone when no entry matches.
    /// </summary>
    internal void SelectZoneFor(string offset)
    {
        if (!IsOffset || string.IsNullOrWhiteSpace(value: offset))
        {
            return;
        }

        string standard = Choices.FirstOrDefault(predicate: item => item.Length >= 7 && item.Substring(startIndex: 1, length: 6) == offset);
        string daylight = standard == null ? Choices.FirstOrDefault(predicate: item => item.Length >= 14 && item.Substring(startIndex: 8, length: 6) == offset) : null;
        if (standard == null && daylight == null)
        {
            return;
        }

        bool wasSuppressed = _suppressNotification;
        _suppressNotification = true;
        SelectedZone = standard ?? daylight;
        UseDst = standard == null;
        _suppressNotification = wasSuppressed;
    }

    /// <summary>Puts <see cref="Text" /> in the number box.</summary>
    private void ShowNumber()
    {
        _syncingNumber = true;
        NumberValue = decimal.TryParse(s: Text, style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out decimal number) ? number : null;
        _syncingNumber = false;
        ShowExtrasFromNumber();
    }

    partial void OnNumberValueChanged(decimal? value)
    {
        if (!_syncingNumber && !_suppressNotification)
        {
            Text = value == null ? string.Empty : value.Value.ToString(provider: CultureInfo.InvariantCulture);
        }

        ShowExtrasFromNumber();
    }

    /// <summary>Updates the degrees-minutes-seconds box and the compass to match the number box.</summary>
    private void ShowExtrasFromNumber()
    {
        if (_syncingExtras)
        {
            return;
        }

        _syncingExtras = true;
        if (HasSexagesimal)
        {
            SexagesimalText = NumberValue == null ? string.Empty : Sexagesimal.Format(degrees: (double)NumberValue.Value, isLatitude: IsLatitudeAxis);
        }

        if (HasCompass)
        {
            CompassIndex = NumberValue == null ? -1 : EditLocation.CompassIndexFor(degrees: (double)NumberValue.Value);
        }

        _syncingExtras = false;
    }

    partial void OnCompassIndexChanged(int value)
    {
        if (!_syncingExtras && value >= 0)
        {
            NumberValue = (decimal)EditLocation.DegreesFor(compassIndex: value);
        }
    }

    /// <summary>
    ///     Takes what was typed into the degrees-minutes-seconds box and puts it into the number box (rounded to its decimal
    ///     places and kept within its limits); anything unusable puts back what the number box says.
    /// </summary>
    internal void CommitSexagesimal()
    {
        if (!HasSexagesimal)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(value: SexagesimalText) &&
            Sexagesimal.TryParse(text: SexagesimalText, isLatitude: IsLatitudeAxis, degrees: out double degrees))
        {
            decimal value = Math.Round(d: (decimal)degrees, decimals: Definition.Decimals);
            NumberValue = Math.Max(val1: MinValue, val2: Math.Min(val1: MaxValue, val2: value));
        }

        _syncingExtras = false;
        ShowExtrasFromNumber();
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
        OnPropertyChanged(propertyName: nameof(ChoiceItem));
        // A list shows its items: when the text is set from outside (a file loaded) the items follow it.
        if (IsList && !_syncingList)
        {
            ReplaceItems(items: TagList.Parse(text: value));
        }

        if (!_suppressNotification)
        {
            _owner.FieldTyped(field: this);
        }
    }

    internal static string LocalisedOr(string controlName,
                                      HelperControlAndMessageBoxHandling.FakeControlTypes type,
                                      string fallback)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: controlName, fakeControlType: type);
        return string.IsNullOrWhiteSpace(value: text) || string.Equals(a: text, b: controlName, comparisonType: StringComparison.Ordinal)
            ? fallback
            : Mnemonics.Strip(caption: text);
    }

    /// <summary>The localised caption of an attribute (the WinForms label's), or its plain name when there is none.</summary>
    internal static string CaptionFor(SourcesAndAttributes.ElementAttribute attribute)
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
