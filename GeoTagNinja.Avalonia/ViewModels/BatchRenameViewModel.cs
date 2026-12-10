using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>One line of the "Preview All" list.</summary>
internal sealed record BatchRenamePreviewLine(string Current, string New, string Note);

/// <summary>
///     Batch Rename, modelled on Adobe Bridge's dialog of the same name (as the WinForms one is): a name built from
///     pieces, where the files go, presets and a live preview. It only collects choices and shows what they would do
///     (<see cref="BatchRenamePlanner" />); the caller runs the plan (<see cref="BatchRenameExecutor" />).
/// </summary>
internal sealed class BatchRenameViewModel : ObservableObject
{
    private readonly IReadOnlyList<BatchRenameSource> _sources;
    private readonly IReadOnlyList<(string key, string caption)> _fields;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(value: 150) };

    private string _selectedPreset;
    private string _loadedPreset;
    private string _presetState = string.Empty;
    private BatchRenameDestination _destination = BatchRenameDestination.SameFolder;
    private string _destinationFolder = string.Empty;
    private bool _macCompatible;
    private bool _unixCompatible;
    private string _currentNameText = string.Empty;
    private string _newNameText = string.Empty;
    private string _countText = string.Empty;
    private bool _canRename;
    private bool _loading;
    private List<BatchRenameEntry> _plan = [];

    /// <param name="sources">The files to rename, in the order they are listed (that is the order they are numbered in).</param>
    /// <param name="fields">The metadata the Metadata piece can pick: attribute name and caption.</param>
    internal BatchRenameViewModel(IReadOnlyList<BatchRenameSource> sources,
                                  IReadOnlyList<(string key, string caption)> fields)
    {
        _sources = sources;
        _fields = fields;
        FillCaptions();

        _refreshTimer.Tick += (_,
                               _) =>
        {
            _refreshTimer.Stop();
            Refresh();
        };

        AddRowCommand = new RelayCommand<BatchRenameRowViewModel>(execute: row => AddRow(component: new BatchRenameComponent { Kind = BatchRenameKind.Text }, after: row));
        RemoveRowCommand = new RelayCommand<BatchRenameRowViewModel>(execute: RemoveRow);
        DeletePresetCommand = new RelayCommand(execute: DeleteSelectedPreset, canExecute: () => SelectedPreset != null);

        AddRow(component: new BatchRenameComponent { Kind = BatchRenameKind.CurrentFilename }, after: null);
        FillPresetList(select: null);
        Refresh();
    }

    /// <summary>What the user chose (valid once <see cref="TryAccept" /> has said yes).</summary>
    internal BatchRenameSettings Result { get; private set; }

    /// <summary>What the choices do to each file (valid once <see cref="TryAccept" /> has said yes; no entry has a problem).</summary>
    internal List<BatchRenameEntry> ResultPlan => _plan;

    // ---- captions ---------------------------------------------------------------------------------------------------

    /// <summary>Captions by resource key, in the app's language.</summary>
    public Dictionary<string, string> Captions { get; } = [];

    private void FillCaptions()
    {
        foreach (string key in new[]
                 {
                     "frm_BatchRename", "gbx_BatchRename_Presets", "lbl_BatchRename_Preset", "btn_BatchRename_Save", "btn_BatchRename_Delete",
                     "gbx_BatchRename_Destination", "rbt_BatchRename_SameFolder", "rbt_BatchRename_MoveToFolder", "rbt_BatchRename_CopyToFolder",
                     "btn_BatchRename_Browse", "gbx_BatchRename_Names", "gbx_BatchRename_Options", "lbl_BatchRename_Compatibility",
                     "ckb_BatchRename_Windows", "ckb_BatchRename_Mac", "ckb_BatchRename_Unix", "gbx_BatchRename_Preview",
                     "btn_BatchRename_Rename", "btn_BatchRename_PreviewAll", "lbl_BatchRename_Find", "lbl_BatchRename_ReplaceWith",
                     "ckb_BatchRename_IgnoreCase", "ckb_BatchRename_ReplaceAll", "ckb_BatchRename_UseRegex"
                 })
        {
            Captions[key] = Mnemonics(text: BatchRenameText.Get(key: key));
        }

        Captions["Generic_Cancel"] = Mnemonics(text: HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: "btn_Generic_Cancel", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button));
        Captions["Generic_OK"] = Mnemonics(text: HelperControlAndMessageBoxHandling.ReturnControlText(
            controlName: "btn_Generic_OK", fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button));
    }

    /// <summary>WinForms access-key markers are dropped (Avalonia's mnemonics clash easily).</summary>
    private static string Mnemonics(string text)
    {
        return Services.Mnemonics.Strip(caption: text);
    }

    // ---- the pieces --------------------------------------------------------------------------------------------------

    /// <summary>The pieces of the new name, left to right.</summary>
    public ObservableCollection<BatchRenameRowViewModel> Rows { get; } = [];

    public RelayCommand<BatchRenameRowViewModel> AddRowCommand { get; }
    public RelayCommand<BatchRenameRowViewModel> RemoveRowCommand { get; }

    /// <summary>A row can only be removed while there is another.</summary>
    public bool CanRemoveRows => Rows.Count > 1;

    private void AddRow(BatchRenameComponent component,
                        BatchRenameRowViewModel after)
    {
        BatchRenameRowViewModel row = new(component: component, fields: _fields);
        row.Changed += (_,
                        _) => OnChanged();
        int index = after == null
            ? Rows.Count
            : Rows.IndexOf(item: after) + 1;
        Rows.Insert(index: index, item: row);
        OnPropertyChanged(propertyName: nameof(CanRemoveRows));
        OnChanged();
    }

    private void RemoveRow(BatchRenameRowViewModel row)
    {
        if (row == null ||
            Rows.Count <= 1)
        {
            return;
        }

        _ = Rows.Remove(item: row);
        OnPropertyChanged(propertyName: nameof(CanRemoveRows));
        OnChanged();
    }

    // ---- destination and options -------------------------------------------------------------------------------------

    public bool IsSameFolder
    {
        get => _destination == BatchRenameDestination.SameFolder;
        set => SetDestination(destination: BatchRenameDestination.SameFolder, on: value);
    }

    public bool IsMoveToFolder
    {
        get => _destination == BatchRenameDestination.MoveToFolder;
        set => SetDestination(destination: BatchRenameDestination.MoveToFolder, on: value);
    }

    public bool IsCopyToFolder
    {
        get => _destination == BatchRenameDestination.CopyToFolder;
        set => SetDestination(destination: BatchRenameDestination.CopyToFolder, on: value);
    }

    /// <summary>The folder row (Browse and the path) is only for Move and Copy.</summary>
    public bool NeedsFolder => _destination != BatchRenameDestination.SameFolder;

    private void SetDestination(BatchRenameDestination destination,
                                bool on)
    {
        if (!on ||
            _destination == destination)
        {
            return;
        }

        _destination = destination;
        OnPropertyChanged(propertyName: nameof(IsSameFolder));
        OnPropertyChanged(propertyName: nameof(IsMoveToFolder));
        OnPropertyChanged(propertyName: nameof(IsCopyToFolder));
        OnPropertyChanged(propertyName: nameof(NeedsFolder));
        OnChanged();
    }

    /// <summary>The folder for Move and Copy.</summary>
    public string DestinationFolder
    {
        get => _destinationFolder;
        set
        {
            if (SetProperty(field: ref _destinationFolder, newValue: value ?? string.Empty))
            {
                OnChanged();
            }
        }
    }

    public bool MacCompatible
    {
        get => _macCompatible;
        set
        {
            if (SetProperty(field: ref _macCompatible, newValue: value))
            {
                OnChanged();
            }
        }
    }

    public bool UnixCompatible
    {
        get => _unixCompatible;
        set
        {
            if (SetProperty(field: ref _unixCompatible, newValue: value))
            {
                OnChanged();
            }
        }
    }

    // ---- presets -----------------------------------------------------------------------------------------------------

    public ObservableCollection<string> PresetNames { get; } = [];

    public RelayCommand DeletePresetCommand { get; }

    /// <summary>The name of the preset picked in the box; picking one loads it.</summary>
    public string SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(field: ref _selectedPreset, newValue: value))
            {
                DeletePresetCommand.NotifyCanExecuteChanged();
                LoadSelectedPreset();
            }
        }
    }

    /// <summary>"(modified)" once the loaded preset has been changed.</summary>
    public string PresetState
    {
        get => _presetState;
        private set => SetProperty(field: ref _presetState, newValue: value);
    }

    /// <summary>The name a Save would offer: the preset that is loaded.</summary>
    internal string LoadedPreset => _loadedPreset;

    private void FillPresetList(string select)
    {
        _loading = true;
        PresetNames.Clear();
        foreach (string name in BatchRenamePresets.Names())
        {
            PresetNames.Add(item: name);
        }

        _selectedPreset = select;
        OnPropertyChanged(propertyName: nameof(SelectedPreset));
        _loading = false;
        DeletePresetCommand.NotifyCanExecuteChanged();
    }

    private void LoadSelectedPreset()
    {
        if (_loading ||
            _selectedPreset is not { } name)
        {
            return;
        }

        BatchRenameSettings settings = BatchRenamePresets.Read(presetName: name);
        if (settings == null ||
            settings.Components.Count == 0)
        {
            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_PresetUnreadable", name), caption: BatchRenameText.Get(key: "frm_BatchRename"),
                icon: UiMessageIcon.Warning);
            return;
        }

        _loading = true;
        Rows.Clear();
        foreach (BatchRenameComponent component in settings.Components)
        {
            AddRow(component: component, after: null);
        }

        _destination = settings.Destination;
        _destinationFolder = settings.DestinationFolder ?? string.Empty;
        _macCompatible = settings.MacCompatible;
        _unixCompatible = settings.UnixCompatible;
        _loadedPreset = name;
        _loading = false;
        OnPropertyChanged(propertyName: string.Empty);
        PresetState = string.Empty;
        OnChanged();
        PresetState = string.Empty;
    }

    /// <summary>Whether a preset of this name exists already (letter case does not matter).</summary>
    internal bool PresetExists(string name)
    {
        return PresetNames.Contains(value: name, comparer: StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Saves the choices as a preset; false (after saying why) if that failed. The caller has asked about replacing.</summary>
    internal bool SavePreset(string name)
    {
        if (!BatchRenamePresets.Write(presetName: name, settings: Collect()))
        {
            UiServices.ShowMessageBox(message: BatchRenameText.Get(key: "mbx_BatchRename_PresetSaveFailed"), caption: BatchRenameText.Get(key: "frm_BatchRename"),
                icon: UiMessageIcon.Error);
            return false;
        }

        _loadedPreset = name;
        FillPresetList(select: BatchRenamePresets.Names().FirstOrDefault(predicate: n => string.Equals(a: n, b: name, comparisonType: StringComparison.OrdinalIgnoreCase)));
        PresetState = string.Empty;
        return true;
    }

    private void DeleteSelectedPreset()
    {
        if (_selectedPreset is not { } name ||
            UiServices.ShowMessageBoxWithResult(message: BatchRenameText.Get(key: "mbx_BatchRename_PresetDelete", name), caption: BatchRenameText.Get(key: "frm_BatchRename"),
                buttons: UiMessageButtons.YesNo, icon: UiMessageIcon.Question) != UiDialogResult.Yes)
        {
            return;
        }

        BatchRenamePresets.Delete(presetName: name);
        _loadedPreset = null;
        FillPresetList(select: null);
        PresetState = string.Empty;
    }

    // ---- preview and running -----------------------------------------------------------------------------------------

    public string CurrentNameText
    {
        get => _currentNameText;
        private set => SetProperty(field: ref _currentNameText, newValue: value);
    }

    public string NewNameText
    {
        get => _newNameText;
        private set => SetProperty(field: ref _newNameText, newValue: value);
    }

    public string CountText
    {
        get => _countText;
        private set => SetProperty(field: ref _countText, newValue: value);
    }

    /// <summary>Rename is only offered when nothing is wrong and something would change.</summary>
    public bool CanRename
    {
        get => _canRename;
        private set => SetProperty(field: ref _canRename, newValue: value);
    }

    private BatchRenameSettings Collect()
    {
        return new BatchRenameSettings
        {
            Components = Rows.Select(selector: row => row.Component).ToList(),
            Destination = _destination,
            DestinationFolder = _destinationFolder,
            MacCompatible = _macCompatible,
            UnixCompatible = _unixCompatible
        };
    }

    /// <summary>Something changed: work out the preview shortly (typing should not recheck every file per key).</summary>
    private void OnChanged()
    {
        if (_loading)
        {
            return;
        }

        if (_loadedPreset != null)
        {
            PresetState = BatchRenameText.Get(key: "lbl_BatchRename_Modified");
        }

        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    /// <summary>Works the plan out now and shows the first file's names and the count.</summary>
    internal void Refresh()
    {
        _refreshTimer.Stop();
        _plan = BatchRenamePlanner.Plan(sources: _sources, settings: Collect(), pathExists: BatchRenameSources.PathExists, now: DateTime.Now,
            maxPathLength: LongPathSupport.MaxPathLength);

        BatchRenameEntry first = _plan.Count > 0
            ? _plan[index: 0]
            : null;
        CurrentNameText = first == null
            ? string.Empty
            : BatchRenameText.Get(key: "lbl_BatchRename_CurrentFilename") + "  " + Path.GetFileName(path: first.Source.FullPath);
        NewNameText = first == null
            ? string.Empty
            : BatchRenameText.Get(key: "lbl_BatchRename_NewFilename") + "  " + first.NewFileName + (first.Problem == null
                ? string.Empty
                : "   (" + first.Problem + ")");

        int problems = _plan.Count(predicate: entry => entry.Problem != null);
        int changes = _plan.Count(predicate: entry => !entry.Unchanged);
        CanRename = problems == 0 && changes > 0;
        ShowCount();
    }

    /// <summary>The line under the preview: how many files, or how many have a problem.</summary>
    private void ShowCount()
    {
        int problems = _plan.Count(predicate: entry => entry.Problem != null);
        CountText = problems > 0
            ? BatchRenameText.Get(key: "mbx_BatchRename_SomeBlocked", problems, _plan.Count)
            : _plan.Count == 1
                ? BatchRenameText.Get(key: "mbx_BatchRename_OneFile")
                : BatchRenameText.Get(key: "mbx_BatchRename_ManyFiles", _plan.Count);
    }

    /// <summary>Every file's current and new name for the "Preview All" list.</summary>
    internal List<BatchRenamePreviewLine> PreviewLines()
    {
        Refresh();
        return _plan.Select(selector: entry => new BatchRenamePreviewLine(
                         Current: Path.GetFileName(path: entry.Source.FullPath),
                         New: entry.NewFileName,
                         Note: entry.Problem ?? (entry.Unchanged
                             ? BatchRenameText.Get(key: "lbl_BatchRename_Unchanged")
                             : string.Empty)))
                    .ToList();
    }

    /// <summary>
    ///     The Rename button: checks once more, and what only the disk can tell (a file gone or in use, a folder that can't
    ///     be written to, too little room), and stops before anything moves. Rename stays clickable so it can be tried
    ///     again once the cause is dealt with.
    /// </summary>
    /// <returns>True if the dialog can close and the batch run.</returns>
    internal bool TryAccept()
    {
        Refresh();
        if (!CanRename)
        {
            return false;
        }

        List<string> batchProblems = BatchRenamePreflight.Check(entries: _plan, destination: _destination);
        List<BatchRenameEntry> blocked = _plan.Where(predicate: entry => entry.Problem != null).ToList();
        if (blocked.Count > 0 ||
            batchProblems.Count > 0)
        {
            ShowCount();
            CanRename = true;
            List<string> lines = blocked.Take(count: 8)
                                        .Select(selector: entry => $"{Path.GetFileName(path: entry.Source.FullPath)}: {entry.Problem}")
                                        .ToList();
            if (blocked.Count > lines.Count)
            {
                lines.Add(item: BatchRenameText.Get(key: "mbx_BatchRename_MoreProblems", blocked.Count - lines.Count));
            }

            lines.AddRange(collection: batchProblems);
            UiServices.ShowMessageBox(
                message: BatchRenameText.Get(key: "mbx_BatchRename_Preflight", string.Join(separator: Environment.NewLine, values: lines)),
                caption: BatchRenameText.Get(key: "frm_BatchRename"), icon: UiMessageIcon.Warning);
            return false;
        }

        Result = Collect();
        return true;
    }

    /// <summary>Stops the preview timer (the window closed).</summary>
    internal void Close()
    {
        _refreshTimer.Stop();
    }
}
