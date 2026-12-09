using GeoTagNinja.Avalonia.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One date group of the edit dialog's date/time tab ("Taken date" or "Create date"): a date and a time picker, four
///     number boxes for a time shift, the two radio buttons that choose between typing a date and shifting the file's own,
///     and the buttons that give a file without a date one. This is the counterpart of the WinForms group box with its
///     DateTimePicker, four NumericUpDowns, two RadioButtons and Insert buttons; the rules are in <see cref="EditDates" />.
/// </summary>
/// <remarks>
///     Avalonia has no single DateTimePicker, so the date is a CalendarDatePicker and the time a TimePicker (with seconds);
///     this class joins them into one <see cref="DateTime" />.
/// </remarks>
public sealed partial class EditDateGroupViewModel : ObservableObject
{
    private readonly EditFileViewModel _owner;
    private readonly EditDateRole _role;
    private bool _loading;

    [ObservableProperty]
    private DateTime? _pickedDate;

    [ObservableProperty]
    private TimeSpan? _pickedTime;

    [ObservableProperty]
    private decimal? _days = 0;

    [ObservableProperty]
    private decimal? _hours = 0;

    [ObservableProperty]
    private decimal? _minutes = 0;

    [ObservableProperty]
    private decimal? _seconds = 0;

    /// <summary>True for "Time shift", false for "Set to fixed date" (the two radio buttons).</summary>
    [ObservableProperty]
    private bool _isShiftMode;

    /// <summary>True when the file has a date (the pickers are usable); false when it has none and can only be given one.</summary>
    [ObservableProperty]
    private bool _hasValue;

    /// <summary>True when the file has a date to shift from (the radio buttons and number boxes are usable).</summary>
    [ObservableProperty]
    private bool _canShift;

    /// <summary>True when the shown date is an edit that has not been written (bold).</summary>
    [ObservableProperty]
    private bool _isEdited;

    internal EditDateGroupViewModel(EditFileViewModel owner,
                                    EditDateRole role)
    {
        _owner = owner;
        _role = role;
        string who = role == EditDateRole.Taken ? "TakenDate" : "CreateDate";
        GroupName = $"DateMode{who}";
        Title = Text(controlName: $"gbx_{who}", type: HelperControlAndMessageBoxHandling.FakeControlTypes.GroupBox, fallback: who);
        FixedCaption = Text(controlName: $"rbt_{who}SetToFixedDate", type: HelperControlAndMessageBoxHandling.FakeControlTypes.RadioButton, fallback: "Set to fixed date");
        ShiftCaption = Text(controlName: $"rbt_{who}TimeShift", type: HelperControlAndMessageBoxHandling.FakeControlTypes.RadioButton, fallback: "Time shift");
        DaysCaption = Text(controlName: $"lbl_{who}DaysShift", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Days");
        HoursCaption = Text(controlName: $"lbl_{who}HoursShift", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Hours");
        MinutesCaption = Text(controlName: $"lbl_{who}MinutesShift", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Minutes");
        SecondsCaption = Text(controlName: $"lbl_{who}SecondsShift", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Seconds");
        InsertCaption = Text(controlName: $"btn_Insert{who}", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Insert");
        InsertFromTakenCaption = Text(controlName: "btn_InsertFromTakenDate", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Insert from Taken date");
    }

    /// <summary>Name that ties this group's two radio buttons together (and apart from the other group's).</summary>
    public string GroupName { get; }

    public string Title { get; }

    public string FixedCaption { get; }

    public string ShiftCaption { get; }

    public string DaysCaption { get; }

    public string HoursCaption { get; }

    public string MinutesCaption { get; }

    public string SecondsCaption { get; }

    public string InsertCaption { get; }

    public string InsertFromTakenCaption { get; }

    /// <summary>The CreateDate group also has "Insert from Taken date".</summary>
    public bool IsCreateGroup => _role == EditDateRole.Create;

    /// <summary>The WinForms limits: pickers run from 1970 to 2069.</summary>
    public DateTime MinDate { get; } = new(year: 1970, month: 1, day: 1);

    public DateTime MaxDate { get; } = new(year: 2069, month: 12, day: 31);

    /// <summary>The fixed-date radio button's state: the opposite of <see cref="IsShiftMode" />.</summary>
    public bool IsFixedMode
    {
        get => !IsShiftMode;
        set => IsShiftMode = !value;
    }

    /// <summary>The pickers are editable when the file has a date and the group is not in shift mode.</summary>
    public bool PickersEnabled => HasValue && !IsShiftMode;

    /// <summary>The number boxes are editable in shift mode, when there is a date to shift.</summary>
    public bool ShiftEnabled => CanShift && IsShiftMode;

    /// <summary>"Insert" is offered while the file has no date.</summary>
    public bool CanInsert => !HasValue;

    /// <summary>"Insert from Taken date" is offered when this group can be edited and the other date exists.</summary>
    public bool CanInsertFromTaken => HasValue && !IsShiftMode && IsCreateGroup && _owner.TakenGroupHasValue;

    /// <summary>The limits of the number boxes (the WinForms ones).</summary>
    public decimal DaysLimit => EditDateShift.Limits.Days;

    public decimal HoursLimit => EditDateShift.Limits.Hours;

    public decimal MinutesLimit => EditDateShift.Limits.Minutes;

    public decimal SecondsLimit => EditDateShift.Limits.Seconds;

    /// <summary>Shows a file's date and staged shift without counting as an edit (used when a file is loaded).</summary>
    internal void Load(DirectoryElement file)
    {
        _loading = true;
        DateTime? date = EditDates.GetDate(file: file, role: _role);
        HasValue = date != null;
        CanShift = EditDates.GetShiftBase(file: file, role: _role) != null;
        EditDateShift shift = EditDates.GetShift(file: file, role: _role);
        Days = shift.Days;
        Hours = shift.Hours;
        Minutes = shift.Minutes;
        Seconds = shift.Seconds;
        IsShiftMode = CanShift && !shift.IsZero;
        ShowDate(date: date);
        IsEdited = date != null && EditSession.IsEdited(file: file, attribute: EditDates.DateAttribute(role: _role));
        RaiseStateChanged();
        _loading = false;
    }

    /// <summary>Gives a file without a date one (now), which can then be edited.</summary>
    [RelayCommand]
    private void Insert()
    {
        if (_owner.CurrentFile == null)
        {
            return;
        }

        _ = EditDates.Insert(file: _owner.CurrentFile, role: _role);
        _owner.ReloadDates();
        IsEdited = true;
    }

    /// <summary>Copies the Taken date into this (Create) date.</summary>
    [RelayCommand]
    private void InsertFromTaken()
    {
        DateTime? taken = _owner.TakenDate();
        if (taken != null && _owner.CurrentFile != null)
        {
            _ = EditDates.SetDate(file: _owner.CurrentFile, role: _role, value: taken.Value);
            _owner.ReloadDates();
        }
    }

    /// <summary>The date now in the pickers, or null when they are empty.</summary>
    internal DateTime? CurrentPickerDate()
    {
        return PickedDate == null ? null : PickedDate.Value.Date + (PickedTime ?? TimeSpan.Zero);
    }

    partial void OnPickedDateChanged(DateTime? value)
    {
        PickerEdited();
    }

    partial void OnPickedTimeChanged(TimeSpan? value)
    {
        PickerEdited();
    }

    partial void OnDaysChanged(decimal? value)
    {
        ShiftEdited();
    }

    partial void OnHoursChanged(decimal? value)
    {
        ShiftEdited();
    }

    partial void OnMinutesChanged(decimal? value)
    {
        ShiftEdited();
    }

    partial void OnSecondsChanged(decimal? value)
    {
        ShiftEdited();
    }

    partial void OnIsShiftModeChanged(bool value)
    {
        OnPropertyChanged(propertyName: nameof(IsFixedMode));
        RaiseStateChanged();

        // Back to "fixed date": the shift is dropped and the date returns to the one it was based on (as in WinForms).
        if (!_loading && !value && _owner.CurrentFile != null && !EditDates.GetShift(file: _owner.CurrentFile, role: _role).IsZero)
        {
            _loading = true;
            Days = Hours = Minutes = Seconds = 0;
            _loading = false;
            ShiftEdited();
        }
    }

    partial void OnHasValueChanged(bool value)
    {
        RaiseStateChanged();
    }

    partial void OnCanShiftChanged(bool value)
    {
        RaiseStateChanged();
    }

    /// <summary>The user changed the date or time: stage it.</summary>
    private void PickerEdited()
    {
        if (_loading || _owner.CurrentFile == null || CurrentPickerDate() is not { } date)
        {
            return;
        }

        if (EditDates.SetDate(file: _owner.CurrentFile, role: _role, value: date))
        {
            IsEdited = true;
            _owner.ReloadDates(except: this);
        }
    }

    /// <summary>The user changed a shift number: stage the shift and show the date it gives.</summary>
    private void ShiftEdited()
    {
        if (_loading || _owner.CurrentFile == null)
        {
            return;
        }

        EditDateShift shift = new(Days: (int)(Days ?? 0), Hours: (int)(Hours ?? 0), Minutes: (int)(Minutes ?? 0), Seconds: (int)(Seconds ?? 0));
        DateTime? result = EditDates.SetShift(file: _owner.CurrentFile, role: _role, shift: shift);
        if (result != null)
        {
            _loading = true;
            ShowDate(date: result);
            _loading = false;
            IsEdited = true;
            _owner.ReloadDates(except: this);
        }
    }

    private void ShowDate(DateTime? date)
    {
        PickedDate = date?.Date;
        PickedTime = date?.TimeOfDay;
    }

    private void RaiseStateChanged()
    {
        OnPropertyChanged(propertyName: nameof(PickersEnabled));
        OnPropertyChanged(propertyName: nameof(ShiftEnabled));
        OnPropertyChanged(propertyName: nameof(CanInsert));
        OnPropertyChanged(propertyName: nameof(CanInsertFromTaken));
    }

    /// <summary>Re-evaluates what depends on the other group (the Taken date existing).</summary>
    internal void OtherGroupChanged()
    {
        OnPropertyChanged(propertyName: nameof(CanInsertFromTaken));
    }

    private static string Text(string controlName,
                               HelperControlAndMessageBoxHandling.FakeControlTypes type,
                               string fallback)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: controlName, fakeControlType: type);
        return string.IsNullOrWhiteSpace(value: text) || string.Equals(a: text, b: controlName, comparisonType: StringComparison.Ordinal)
            ? fallback
            : Mnemonics.Strip(caption: text);
    }
}
