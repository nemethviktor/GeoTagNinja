using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers.FileSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     One line of Batch Rename's "New Filenames" list: the kind of piece and the few controls that kind needs. All the
///     controls exist in the view and are shown or hidden by the <c>Show…</c> flags, so changing the kind never rebuilds
///     anything. Every edit changes the underlying <see cref="BatchRenameComponent" /> and raises <see cref="Changed" />.
/// </summary>
internal sealed class BatchRenameRowViewModel : ObservableObject
{
    private readonly IReadOnlyList<(string key, string caption)> _fields;

    /// <param name="component">What the row says to begin with (it is edited in place).</param>
    /// <param name="fields">The metadata the Metadata piece can pick: attribute name and caption.</param>
    internal BatchRenameRowViewModel(BatchRenameComponent component,
                                     IReadOnlyList<(string key, string caption)> fields)
    {
        _fields = fields;
        Component = component;
        Normalise();

        KindCaptions = BatchRenameChoices.Captions(prefix: "lbl_BatchRename_Kind", values: BatchRenameChoices.KindOrder);
        CaseCaptions = BatchRenameChoices.Captions(prefix: "lbl_BatchRename_Case", values: BatchRenameChoices.CaseOrder);
        PartCaptions = BatchRenameChoices.Captions(prefix: "lbl_BatchRename_Part", values: BatchRenameChoices.PartOrder);
        LetterCaseCaptions = [BatchRenameText("lbl_BatchRename_Case_Lower"), BatchRenameText("lbl_BatchRename_Case_Upper")];
        DateSourceCaptions = BatchRenameChoices.Captions(prefix: "lbl_BatchRename_DateSource", values: BatchRenameChoices.DateSourceOrder);
        SubstituteCaptions = BatchRenameChoices.Captions(prefix: "lbl_BatchRename_SubstituteSource", values: BatchRenameChoices.SubstituteSourceOrder);
        DigitCaptions = BatchRenameChoices.DigitCaptions();
        FieldCaptions = _fields.Select(selector: f => f.caption).ToArray();
    }

    private static string BatchRenameText(string key)
    {
        return Helpers.Localisation.BatchRenameText.Get(key: key);
    }

    /// <summary>What the row currently says.</summary>
    internal BatchRenameComponent Component { get; private set; }

    /// <summary>Something the user changed: the preview is out of date.</summary>
    internal event EventHandler Changed;

    // ---- the lists the drop-downs offer --------------------------------------------------------------------------

    public string[] KindCaptions { get; }
    public string[] CaseCaptions { get; }
    public string[] PartCaptions { get; }
    public string[] LetterCaseCaptions { get; }
    public string[] DateSourceCaptions { get; }
    public string[] SubstituteCaptions { get; }
    public string[] DigitCaptions { get; }
    public string[] FieldCaptions { get; }
    public string[] DateFormats => BatchRenameChoices.DateFormats;

    // ---- which controls the kind needs ---------------------------------------------------------------------------

    public bool ShowText => Component.Kind == BatchRenameKind.Text;
    public bool ShowCaseFirst => Component.Kind is BatchRenameKind.NewExtension or BatchRenameKind.FolderName;
    public bool ShowPart => Component.Kind is BatchRenameKind.CurrentFilename or BatchRenameKind.PreservedFilename;
    public bool ShowCaseSecond => ShowPart;
    public bool ShowStart => Component.Kind == BatchRenameKind.SequenceNumber;
    public bool ShowDigits => ShowStart;
    public bool ShowLetterCase => Component.Kind == BatchRenameKind.SequenceLetter;
    public bool ShowDateSource => Component.Kind == BatchRenameKind.DateTime;
    public bool ShowDateFormat => ShowDateSource;
    public bool ShowField => Component.Kind == BatchRenameKind.Metadata;
    public bool ShowSubstitution => Component.Kind == BatchRenameKind.StringSubstitution;

    // ---- the values -----------------------------------------------------------------------------------------------

    /// <summary>The index of the kind in <see cref="KindCaptions" />; choosing another starts the piece afresh.</summary>
    public int KindIndex
    {
        get => Math.Max(val1: 0, val2: Array.IndexOf(array: BatchRenameChoices.KindOrder, value: Component.Kind));
        set
        {
            if (value < 0 ||
                value >= BatchRenameChoices.KindOrder.Length ||
                BatchRenameChoices.KindOrder[value] == Component.Kind)
            {
                return;
            }

            Component = BatchRenameChoices.NewComponent(kind: BatchRenameChoices.KindOrder[value],
                firstFieldKey: _fields.Count > 0
                    ? _fields[index: 0].key
                    : string.Empty);
            OnPropertyChanged(propertyName: string.Empty);
            Changed?.Invoke(sender: this, e: EventArgs.Empty);
        }
    }

    public string Text
    {
        get => Component.Text;
        set => Set(value: value, apply: v => Component.Text = v);
    }

    public string DateFormat
    {
        get => Component.Text;
        set => Set(value: value, apply: v => Component.Text = v);
    }

    public int CaseIndex
    {
        get => Math.Max(val1: 0, val2: Array.IndexOf(array: BatchRenameChoices.CaseOrder, value: Component.Case));
        set => Set(value: value, apply: v => Component.Case = BatchRenameChoices.CaseOrder[v], inRange: BatchRenameChoices.CaseOrder.Length);
    }

    public int PartIndex
    {
        get => Math.Max(val1: 0, val2: Array.IndexOf(array: BatchRenameChoices.PartOrder, value: Component.Part));
        set => Set(value: value, apply: v => Component.Part = BatchRenameChoices.PartOrder[v], inRange: BatchRenameChoices.PartOrder.Length);
    }

    /// <summary>The number the sequence starts at (0 to <see cref="BatchRenameChoices.MaxSequenceStart" />).</summary>
    public decimal? Start
    {
        get => Component.Start;
        set
        {
            int clamped = (int)Math.Max(val1: 0m, val2: Math.Min(val1: BatchRenameChoices.MaxSequenceStart, val2: value ?? 0m));
            if (clamped != Component.Start)
            {
                Component.Start = clamped;
                OnPropertyChanged();
                Changed?.Invoke(sender: this, e: EventArgs.Empty);
            }
        }
    }

    public int DigitsIndex
    {
        get => Math.Max(val1: 0, val2: Math.Min(val1: BatchRenameChoices.MaxDigitsOffered - 1, val2: Component.Digits - 1));
        set => Set(value: value, apply: v => Component.Digits = v + 1, inRange: BatchRenameChoices.MaxDigitsOffered);
    }

    public int LetterCaseIndex
    {
        get => Component.Case == BatchRenameCase.Upper
            ? 1
            : 0;
        set => Set(value: value, apply: v => Component.Case = v == 1
            ? BatchRenameCase.Upper
            : BatchRenameCase.Lower, inRange: 2);
    }

    public int DateSourceIndex
    {
        get => Math.Max(val1: 0, val2: Array.IndexOf(array: BatchRenameChoices.DateSourceOrder, value: Component.DateSource));
        set => Set(value: value, apply: v => Component.DateSource = BatchRenameChoices.DateSourceOrder[v], inRange: BatchRenameChoices.DateSourceOrder.Length);
    }

    public int FieldIndex
    {
        get => Math.Max(val1: 0, val2: _fields.ToList().FindIndex(match: f => f.key == Component.Text));
        set => Set(value: value, apply: v => Component.Text = _fields[index: v].key, inRange: _fields.Count);
    }

    public int SubstituteSourceIndex
    {
        get => Math.Max(val1: 0, val2: Array.IndexOf(array: BatchRenameChoices.SubstituteSourceOrder, value: Component.SubstituteSource));
        set => Set(value: value, apply: v => Component.SubstituteSource = BatchRenameChoices.SubstituteSourceOrder[v],
            inRange: BatchRenameChoices.SubstituteSourceOrder.Length);
    }

    public string Find
    {
        get => Component.Find;
        set => Set(value: value, apply: v => Component.Find = v);
    }

    public string Replace
    {
        get => Component.Replace;
        set => Set(value: value, apply: v => Component.Replace = v);
    }

    public bool IgnoreCase
    {
        get => Component.IgnoreCase;
        set => Set(value: value, apply: v => Component.IgnoreCase = v);
    }

    public bool ReplaceAll
    {
        get => Component.ReplaceAll;
        set => Set(value: value, apply: v => Component.ReplaceAll = v);
    }

    public bool UseRegex
    {
        get => Component.UseRegex;
        set => Set(value: value, apply: v => Component.UseRegex = v);
    }

    /// <summary>
    ///     Makes a component read from a preset (or made by hand) agree with what the controls can show, so that the
    ///     preview is of what the row says: a sequence start the box cannot hold, a digit count the list does not offer,
    ///     a metadata field that is not offered any more.
    /// </summary>
    private void Normalise()
    {
        BatchRenameComponent c = Component;
        c.Start = Math.Max(val1: 0, val2: Math.Min(val1: BatchRenameChoices.MaxSequenceStart, val2: c.Start));
        c.Digits = Math.Max(val1: 1, val2: Math.Min(val1: BatchRenameChoices.MaxDigitsOffered, val2: c.Digits));
        if (c.Kind == BatchRenameKind.Metadata &&
            _fields.Count > 0 &&
            !_fields.Any(predicate: f => f.key == c.Text))
        {
            c.Text = _fields[index: 0].key;
        }
    }

    private void Set<T>(T value,
                        Action<T> apply,
                        int inRange = int.MaxValue,
                        [System.Runtime.CompilerServices.CallerMemberName] string propertyName = null)
    {
        if (value is int index &&
            (index < 0 || index >= inRange))
        {
            return; // a ComboBox reports -1 while its items are being replaced
        }

        apply(obj: value);
        OnPropertyChanged(propertyName: propertyName);
        Changed?.Invoke(sender: this, e: EventArgs.Empty);
    }
}
