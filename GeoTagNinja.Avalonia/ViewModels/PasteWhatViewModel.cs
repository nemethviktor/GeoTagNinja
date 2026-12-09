using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>One checkbox of the Paste What dialog; the two dates also choose between the date and its time shift.</summary>
public sealed partial class PasteItemViewModel : ObservableObject
{
    private readonly Func<EditDateRole, bool> _hasShift;

    internal PasteItemViewModel(PasteItem item,
                                string caption,
                                bool isChecked,
                                Func<EditDateRole, bool> hasShift)
    {
        Item = item;
        Caption = caption;
        _isChecked = isChecked;
        _hasShift = hasShift;
        DateRole = item.Attribute switch
        {
            SourcesAndAttributes.ElementAttribute.TakenDate => EditDateRole.Taken,
            SourcesAndAttributes.ElementAttribute.CreateDate => EditDateRole.Create,
            _ => null
        };
        ActualCaption = Localised(key: DateRole == EditDateRole.Taken ? "rbt_PasteTakenDateActual" : "rbt_PasteCreateDateActual", fallback: "Actual date");
        ShiftCaption = Localised(key: DateRole == EditDateRole.Taken ? "rbt_PasteTakenDateShift" : "rbt_PasteCreateDateShift", fallback: "Time shift");
    }

    internal PasteItem Item { get; }

    internal EditDateRole? DateRole { get; }

    public string Caption { get; }

    public string ActualCaption { get; }

    public string ShiftCaption { get; }

    /// <summary>True for the Taken and Create dates, which have the two radio buttons.</summary>
    public bool HasDateMode => DateRole != null;

    /// <summary>Whether the item is pasted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeEnabled))]
    private bool _isChecked;

    /// <summary>For a date: paste its time shift rather than the date.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActual))]
    private bool _isShift;

    /// <summary>For a date: paste the date itself.</summary>
    public bool IsActual
    {
        get => !IsShift;
        set
        {
            if (value)
            {
                IsShift = false;
            }
        }
    }

    /// <summary>The radio buttons are only available while the date is ticked.</summary>
    public bool ModeEnabled => IsChecked;

    internal PasteDateMode Mode => IsShift ? PasteDateMode.Shift : PasteDateMode.Actual;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value && HasDateMode)
        {
            IsShift = false;
        }
    }

    partial void OnIsShiftChanged(bool value)
    {
        if (value && DateRole != null && !_hasShift(arg: DateRole.Value))
        {
            IsShift = false;
            UiServices.ShowMessageBox(message: Localised(key: "mbx_FrmPasteWhat_NoDateShiftToPaste", fallback: "No time shift is set on this file."), icon: UiMessageIcon.Information);
        }
    }

    private static string Localised(string key,
                                    string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: key.StartsWith(value: "mbx_", comparisonType: StringComparison.Ordinal) ? HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox : HelperControlAndMessageBoxHandling.FakeControlTypes.RadioButton, fallback: fallback);
    }
}

/// <summary>A group box of the Paste What dialog with its All and None buttons.</summary>
public sealed class PasteGroupViewModel
{
    internal PasteGroupViewModel(string title,
                                 IReadOnlyList<PasteItemViewModel> items)
    {
        Title = title;
        Items = items;
        AllCommand = new RelayCommand(execute: () => Set(value: true));
        NoneCommand = new RelayCommand(execute: () => Set(value: false));
    }

    public string Title { get; }

    public IReadOnlyList<PasteItemViewModel> Items { get; }

    public IRelayCommand AllCommand { get; }

    public IRelayCommand NoneCommand { get; }

    private void Set(bool value)
    {
        foreach (PasteItemViewModel item in Items)
        {
            item.IsChecked = value;
        }
    }
}

/// <summary>
///     The "Paste What" dialog of the edit dialog: which values of the file being shown to copy to the other files being
///     edited (and whether the dates go as dates or as the time shift that gave them). Only collects the choice.
/// </summary>
public sealed class PasteWhatViewModel
{
    /// <summary>What was ticked the last time (so "latest settings" can bring it back).</summary>
    private static readonly HashSet<SourcesAndAttributes.ElementAttribute> LastChecked = [];

    /// <summary>The dialog of the edit dialog: ticks what the file shown has edits for.</summary>
    internal PasteWhatViewModel(DirectoryElement source) : this(ticked: EditPaste.EditedItems(source: source),
        hasShift: role => EditPaste.HasShift(source: source, role: role))
    {
    }

    /// <summary>The dialog of the main window: ticks what the copied file had queued (and its position), see <see cref="CopyPool" />.</summary>
    internal static PasteWhatViewModel ForCopyPool()
    {
        return new PasteWhatViewModel(ticked: CopyPool.ItemsToTick(), hasShift: role => CopyPool.HasShift(role: role));
    }

    private PasteWhatViewModel(HashSet<SourcesAndAttributes.ElementAttribute> ticked,
                               Func<EditDateRole, bool> hasShift)
    {
        List<PasteGroupViewModel> groups = [];
        foreach (PasteGroup group in EditPaste.Groups)
        {
            List<PasteItemViewModel> items = group.Items.Select(selector: item => new PasteItemViewModel(
                item: item,
                caption: ItemCaption(attribute: item.Attribute),
                isChecked: ticked.Contains(item: item.Attribute),
                hasShift: hasShift)).ToList();
            groups.Add(item: new PasteGroupViewModel(title: EditFieldViewModel.LocalisedOr(controlName: group.Key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.GroupBox, fallback: group.English), items: items));
        }

        Groups = groups;
        // a source with a time shift starts with its date set to paste the shift, as in WinForms
        foreach (PasteItemViewModel item in AllItems.Where(predicate: item => item.DateRole != null && item.IsChecked && hasShift(arg: item.DateRole.Value)))
        {
            item.IsShift = true;
        }

        AllCommand = new RelayCommand(execute: () => SetAll(value: true));
        NoneCommand = new RelayCommand(execute: () => SetAll(value: false));
        LatestCommand = new RelayCommand(execute: UseLatest, canExecute: () => LastChecked.Count > 0);
    }

    public IReadOnlyList<PasteGroupViewModel> Groups { get; }

    public IRelayCommand AllCommand { get; }

    public IRelayCommand NoneCommand { get; }

    public IRelayCommand LatestCommand { get; }

    public string AllCaption { get; } = Caption(key: "btn_AllData_All", fallback: "All");

    public string NoneCaption { get; } = Caption(key: "btn_AllData_None", fallback: "None");

    public string GroupAllCaption { get; } = Caption(key: "btn_Dates_All", fallback: "All");

    public string GroupNoneCaption { get; } = Caption(key: "btn_Dates_None", fallback: "None");

    public string LatestCaption { get; } = Caption(key: "btn_PullMostRecentPasteSettings", fallback: "Get the \"latest\" Paste Settings");

    public string OkCaption { get; } = Caption(key: "btn_Generic_OK", fallback: "OK");

    public string CancelCaption { get; } = Caption(key: "btn_Generic_Cancel", fallback: "Cancel");

    private IEnumerable<PasteItemViewModel> AllItems => Groups.SelectMany(selector: group => group.Items);

    /// <summary>The attributes ticked.</summary>
    internal HashSet<SourcesAndAttributes.ElementAttribute> Ticked => AllItems.Where(predicate: item => item.IsChecked).Select(selector: item => item.Item.Attribute).ToHashSet();

    internal PasteDateMode TakenMode => AllItems.First(predicate: item => item.DateRole == EditDateRole.Taken).Mode;

    internal PasteDateMode CreateMode => AllItems.First(predicate: item => item.DateRole == EditDateRole.Create).Mode;

    /// <summary>True when OK means something.</summary>
    internal bool AnyTicked => AllItems.Any(predicate: item => item.IsChecked);

    /// <summary>Remembers the choice for next time.</summary>
    internal void Remember()
    {
        LastChecked.Clear();
        foreach (SourcesAndAttributes.ElementAttribute attribute in Ticked)
        {
            LastChecked.Add(item: attribute);
        }
    }

    private void SetAll(bool value)
    {
        foreach (PasteItemViewModel item in AllItems)
        {
            item.IsChecked = value;
        }
    }

    private void UseLatest()
    {
        foreach (PasteItemViewModel item in AllItems)
        {
            item.IsChecked = LastChecked.Contains(item: item.Item.Attribute);
        }
    }

    private static string ItemCaption(SourcesAndAttributes.ElementAttribute attribute)
    {
        string text = EditFieldViewModel.LocalisedOr(controlName: $"ckb_{attribute}", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox, fallback: string.Empty);
        return text.Length > 0 ? text : EditFieldViewModel.CaptionFor(attribute: attribute);
    }

    private static string Caption(string key,
                                  string fallback)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: fallback);
    }
}
