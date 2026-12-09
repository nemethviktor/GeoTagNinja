using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media.Imaging;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>A tab of the edit dialog with its fields.</summary>
public sealed class EditTabViewModel
{
    internal EditTabViewModel(string title,
                              IReadOnlyList<EditFieldViewModel> fields,
                              IReadOnlyList<EditDateGroupViewModel> dateGroups)
    {
        Title = title;
        Fields = fields;
        DateGroups = dateGroups;
    }

    /// <summary>The tab's caption.</summary>
    public string Title { get; }

    /// <summary>The fields on the tab.</summary>
    public IReadOnlyList<EditFieldViewModel> Fields { get; }

    /// <summary>The date groups on the tab (only the date/time tab has them).</summary>
    public IReadOnlyList<EditDateGroupViewModel> DateGroups { get; }
}

/// <summary>
///     State and actions of the "Edit file data" dialog. The tabs and fields come from <see cref="EditFormLayout" />; the
///     edits are staged by an <see cref="EditSession">; this class only moves text between the boxes and the session,
///     one file at a time (pick another file in the list and its values are shown; edits to the first stay staged).
/// </summary>
public sealed partial class EditFileViewModel : ObservableObject
{
    private readonly EditSession _session;
    private readonly MainViewModel _main;
    private readonly List<EditFieldViewModel> _allFields = [];
    private readonly List<EditDateGroupViewModel> _dateGroups = [];
    private bool _loading;

    /// <summary>The file whose values are shown.</summary>
    private DirectoryElement _current;

    /// <summary>Index of the selected file in <see cref="FileNames" />.</summary>
    [ObservableProperty]
    private int _selectedFileIndex;

    /// <summary>A short message under the tabs (what a button did, or why it could not).</summary>
    [ObservableProperty]
    private string _message = string.Empty;

    /// <summary>True while a place lookup is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    internal EditFileViewModel(MainViewModel main,
                               IReadOnlyList<DirectoryElement> files)
    {
        _main = main;
        _session = new EditSession(files: files);
        FileNames = files.Select(selector: file => file.ItemNameWithoutPath).ToList();

        List<EditTabViewModel> tabs = [];
        foreach (EditTabDefinition tab in EditFormLayout.Tabs)
        {
            // Date fields become date groups (picker, shift boxes, radio buttons); everything else is a plain field.
            List<EditFieldViewModel> fields = tab.Fields.Where(predicate: definition => definition.Kind != EditFieldKind.DateTime)
                                                 .Select(selector: definition => new EditFieldViewModel(owner: this, definition: definition)).ToList();
            _allFields.AddRange(collection: fields);
            List<EditDateGroupViewModel> groups = tab.Fields.Where(predicate: definition => definition.Kind == EditFieldKind.DateTime)
                                                     .Select(selector: definition => new EditDateGroupViewModel(owner: this,
                                                         role: definition.Attribute == ElementAttribute.TakenDate ? EditDateRole.Taken : EditDateRole.Create)).ToList();
            _dateGroups.AddRange(collection: groups);
            string title = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: tab.Name, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.TabPage);
            tabs.Add(item: new EditTabViewModel(title: string.IsNullOrWhiteSpace(value: title) ? tab.Name : Mnemonics.Strip(caption: title), fields: fields, dateGroups: groups));
        }

        Tabs = tabs;
        ShowFile(index: 0);
    }

    /// <summary>The names of the files being edited.</summary>
    public IReadOnlyList<string> FileNames { get; }

    /// <summary>The tabs with their fields.</summary>
    public IReadOnlyList<EditTabViewModel> Tabs { get; }

    /// <summary>True when more than one file is being edited (the file list is shown then).</summary>
    public bool HasSeveralFiles => FileNames.Count > 1;

    /// <summary>True when the file shown is not the last one (enables "Apply and next").</summary>
    public bool HasNext => SelectedFileIndex < FileNames.Count - 1;

    partial void OnSelectedFileIndexChanged(int value)
    {
        ShowFile(index: value);
        OnPropertyChanged(propertyName: nameof(HasNext));
    }

    /// <summary>Selects the next file in the list (what "Apply and next" does: edits are already staged).</summary>
    public void SelectNext()
    {
        if (HasNext)
        {
            SelectedFileIndex++;
        }
    }

    /// <summary>Puts a file's current values in the boxes.</summary>
    private void ShowFile(int index)
    {
        if (index < 0 || index >= _session.Files.Count)
        {
            return;
        }

        _current = _session.Files[index];
        _loading = true;
        foreach (EditFieldViewModel field in _allFields)
        {
            field.Load(text: EditSession.GetText(file: _current, attribute: field.Definition.Attribute),
                isEdited: EditSession.IsEdited(file: _current, attribute: field.Definition.Attribute));
        }

        foreach (EditDateGroupViewModel group in _dateGroups)
        {
            group.Load(file: _current);
        }

        foreach (EditDateGroupViewModel group in _dateGroups)
        {
            group.OtherGroupChanged();
        }

        _loading = false;
        Message = string.Empty;
        _ = ShowPreviewAsync(file: _current);
    }

    /// <summary>The file whose values are shown.</summary>
    internal DirectoryElement CurrentFile => _current;

    /// <summary>True when the current file has a Taken date (the Create group may then copy it).</summary>
    internal bool TakenGroupHasValue => _current != null && EditDates.GetDate(file: _current, role: EditDateRole.Taken) != null;

    /// <summary>The current file's Taken date, as the dialog shows it.</summary>
    internal DateTime? TakenDate()
    {
        return _current == null ? null : EditDates.GetDate(file: _current, role: EditDateRole.Taken);
    }

    /// <summary>
    ///     Shows the current file's dates again after one of them changed by something other than typing in its own
    ///     group (an Insert, or the other group). The group that caused the change is left alone.
    /// </summary>
    internal void ReloadDates(EditDateGroupViewModel except = null)
    {
        foreach (EditDateGroupViewModel group in _dateGroups.Where(predicate: group => group != except))
        {
            group.Load(file: _current);
        }

        foreach (EditDateGroupViewModel group in _dateGroups)
        {
            group.OtherGroupChanged();
        }
    }

    /// <summary>The picture of the file being edited (the preview under the file list), or null while loading or when there is none.</summary>
    [ObservableProperty]
    private Bitmap _previewImage;

    /// <summary>Why there is no picture ("No preview available"), empty when there is one.</summary>
    [ObservableProperty]
    private string _previewMessage = string.Empty;

    private CancellationTokenSource _previewCts;

    /// <summary>Loads the preview of a file (embedded picture for RAW, the image itself otherwise) without blocking the dialog.</summary>
    private async Task ShowPreviewAsync(DirectoryElement file)
    {
        _previewCts?.Cancel();
        CancellationTokenSource cts = new();
        _previewCts = cts;
        Bitmap old = PreviewImage;
        PreviewImage = null;
        old?.Dispose();
        PreviewMessage = string.Empty;
        try
        {
            await Task.Delay(delay: TimeSpan.FromMilliseconds(value: 120), cancellationToken: cts.Token);
            using SKBitmap loaded = await PreviewLoader.LoadAsync(directoryElement: file, ct: cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            if (loaded == null)
            {
                PreviewMessage = "No preview available";
                return;
            }

            PreviewImage = SkiaAvalonia.ToBitmap(source: loaded);
        }
        catch (OperationCanceledException)
        {
            // another file was picked
        }
        catch (Exception)
        {
            PreviewMessage = "No preview available";
        }
    }

    /// <summary>Called by a field when the user typed: checks the text and stages it on the current file.</summary>
    internal void FieldTyped(EditFieldViewModel field)
    {
        if (_loading || _current == null)
        {
            return;
        }

        EditFieldDefinition definition = field.Definition;
        field.IsInvalid = !EditSession.IsAcceptable(attribute: definition.Attribute, text: field.Text, min: definition.Min, max: definition.Max);
        if (field.IsInvalid)
        {
            return;
        }

        _ = _session.SetText(file: _current, attribute: definition.Attribute, text: field.Text);
        PairCountry(changed: field);
        field.IsEdited = EditSession.IsEdited(file: _current, attribute: definition.Attribute);
    }

    /// <summary>
    ///     Keeps the country and its code in step (as the WinForms form does): picking one fills in the other, when the
    ///     name or code is one it knows.
    /// </summary>
    private void PairCountry(EditFieldViewModel changed)
    {
        ElementAttribute attribute = changed.Definition.Attribute;
        if (attribute != ElementAttribute.Country && attribute != ElementAttribute.CountryCode)
        {
            return;
        }

        bool fromCountry = attribute == ElementAttribute.Country;
        EditFieldViewModel other = _allFields.FirstOrDefault(predicate: field => field.Definition.Attribute == (fromCountry ? ElementAttribute.CountryCode : ElementAttribute.Country));
        if (other == null || string.IsNullOrWhiteSpace(value: changed.Text))
        {
            return;
        }

        string mapped = GeoTagNinja.Helpers.Data.LanguageTZ.DataReadDTCountryCodesNames(
            queryWhat: fromCountry ? GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.Country : GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.ISO_3166_1A3,
            inputVal: changed.Text,
            returnWhat: fromCountry ? GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.ISO_3166_1A3 : GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.Country);
        if (!string.IsNullOrWhiteSpace(value: mapped) && mapped != other.Text)
        {
            other.Text = mapped;
        }
    }

    /// <summary>
    ///     "Get place from web": looks up the country, state, city and so on for the position in the boxes and puts them
    ///     in the current file's pending edits (the lookup is the same one the main window's Apply position uses).
    /// </summary>
    public async Task GetPlaceFromWebAsync()
    {
        FieldValue(attribute: ElementAttribute.GPSLatitude, text: out string lat);
        FieldValue(attribute: ElementAttribute.GPSLongitude, text: out string lng);
        if (lat.Length == 0 || lng.Length == 0)
        {
            Message = "Enter a latitude and longitude first.";
            return;
        }

        DirectoryElement file = _current;
        IsBusy = true;
        try
        {
            bool found = await Task.Run(function: () => ToponomyStaging.StageFromPosition(
                file: file, latitude: lat, longitude: lng,
                version: DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue));
            Message = found ? "Place names filled in from the position." : "No place found for this position.";
            ShowFile(index: _session.Files.ToList().IndexOf(item: file));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The text currently in the box of an attribute ("" when the attribute has no box).</summary>
    private void FieldValue(ElementAttribute attribute,
                            out string text)
    {
        text = _allFields.FirstOrDefault(predicate: field => field.Definition.Attribute == attribute)?.Text?.Trim() ?? string.Empty;
    }

    /// <summary>
    ///     OK: queues every file's edits for writing (they are saved with File, Save) and redraws their rows.
    /// </summary>
    /// <returns>True when the dialog may close (it can always, unless a box holds an invalid value).</returns>
    public bool Commit()
    {
        if (_allFields.Any(predicate: field => field.IsInvalid))
        {
            Message = "Some values are not valid (red). Correct or clear them first.";
            return false;
        }

        foreach (DirectoryElement file in _session.Commit())
        {
            _main.RefreshRow(directoryElement: file);
        }

        return true;
    }

    /// <summary>Cancel: drops every pending edit.</summary>
    public void Cancel()
    {
        _session.Cancel();
    }
}
