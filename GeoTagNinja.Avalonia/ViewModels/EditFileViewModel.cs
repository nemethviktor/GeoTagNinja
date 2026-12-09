using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Helpers;
using Avalonia.Media.Imaging;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.FileSystem;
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
                              IReadOnlyList<EditDateGroupViewModel> dateGroups,
                              EditFileViewModel owner = null,
                              bool isLocationTab = false)
    {
        Owner = owner;
        IsLocationTab = isLocationTab;
        Title = title;
        Fields = fields;
        PlainFields = fields.Where(predicate: field => !field.IsList).ToList();
        ListFields = fields.Where(predicate: field => field.IsList).ToList();
        DateGroups = dateGroups;
    }

    /// <summary>The tab's caption.</summary>
    public string Title { get; }

    /// <summary>The fields on the tab.</summary>
    public IReadOnlyList<EditFieldViewModel> Fields { get; }

    /// <summary>The fields that are not keyword-style lists (shown one under the other).</summary>
    public IReadOnlyList<EditFieldViewModel> PlainFields { get; }

    /// <summary>The keyword-style list fields (shown side by side under the others).</summary>
    public IReadOnlyList<EditFieldViewModel> ListFields { get; }

    /// <summary>The dialog this tab belongs to (the Location tab's buttons are its commands).</summary>
    public EditFileViewModel Owner { get; }

    /// <summary>True for the Location tab, which has the Remove geo data and Get from web buttons.</summary>
    public bool IsLocationTab { get; }

    /// <summary>Caption of "Remove GPS and Location data".</summary>
    public string RemoveGeoDataCaption { get; } = Localised(key: "btn_RemoveGeoData", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Remove GPS and Location data");

    /// <summary>Caption of the toponomy group's title.</summary>
    public string ToponomyCaption { get; } = Localised(key: "gbx_GetToponomy", type: HelperControlAndMessageBoxHandling.FakeControlTypes.GroupBox, fallback: "Get Toponomy data");

    /// <summary>Caption of "Get from web" (this file).</summary>
    public string GetFromWebCaption { get; } = Localised(key: "btn_getFromWeb_Toponomy", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Get from web");

    /// <summary>Caption of "Get all from web" (every file).</summary>
    public string GetAllFromWebCaption { get; } = Localised(key: "btn_getAllFromWeb_Toponomy", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Get all from web");

    private static string Localised(string key,
                                    HelperControlAndMessageBoxHandling.FakeControlTypes type,
                                    string fallback)
    {
        string text = Mnemonics.Strip(caption: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: type));
        return string.IsNullOrWhiteSpace(value: text) || text == key ? fallback : text;
    }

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
    private readonly EditKeywordSync _keywordSync = new();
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
        FileNames = files.Select(selector: file => HelperVariables.FlatMode ? file.FileNameWithPath : file.ItemNameWithoutPath).ToList(); // flat mode: equal names in different folders must be told apart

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
            tabs.Add(item: new EditTabViewModel(title: string.IsNullOrWhiteSpace(value: title) ? tab.Name : Mnemonics.Strip(caption: title), fields: fields, dateGroups: groups, owner: this, isLocationTab: tab.Name == "tpg_Location"));
        }

        Tabs = tabs;
        ShowFile(index: 0);
    }

    /// <summary>Captions of the bottom buttons (the WinForms form's).</summary>
    public string OkCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_Generic_OK", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "OK");

    public string CancelCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_Generic_Cancel", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Cancel");

    public string ApplyAndNextCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_ApplyAndNext", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Apply && Move to Next").Replace(oldValue: "&&", newValue: "&");

    /// <summary>The names of the files being edited.</summary>
    public IReadOnlyList<string> FileNames { get; }

    /// <summary>The tabs with their fields.</summary>
    public IReadOnlyList<EditTabViewModel> Tabs { get; }

    /// <summary>True when more than one file is being edited (the file list is shown then).</summary>
    public bool HasSeveralFiles => FileNames.Count > 1;

    /// <summary>True when the file shown is not the last one (enables "Apply and next").</summary>
    public bool HasNext => SelectedFileIndex < FileNames.Count - 1;

    /// <summary>The index of the file that is shown (to go back to when the picked one has disappeared).</summary>
    private int _shownIndex;

    partial void OnSelectedFileIndexChanged(int value)
    {
        if (value >= 0 && value < _session.Files.Count && !System.IO.File.Exists(path: _session.Files[value].FileNameWithPath))
        {
            // Like WinForms: the dialog stays on the previous file and says why.
            Message = Localised(key: "mbx_FrmEditFileData_WarningFileDisappeared", fallback: "Your files seem to have disappeared.");
            UiServices.ShowMessageBox(message: Message, icon: UiMessageIcon.Warning);
            if (_shownIndex != value)
            {
                SelectedFileIndex = _shownIndex;
            }

            return;
        }

        _shownIndex = value;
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

        PairCountriesOnLoad();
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
                PreviewMessage = Localised(key: "pbx_imagePreviewEmptyText", fallback: "No image to show");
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
            PreviewMessage = Localised(key: "pbx_imagePreviewEmptyText", fallback: "No image to show");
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
    ///     When a file is shown: a country code with no country name fills in the name (the drop-downs only offer known
    ///     names), and the blank sentinel "-" in either box clears both. Shown only: nothing is staged.
    /// </summary>
    private void PairCountriesOnLoad()
    {
        EditFieldViewModel country = FieldOf(attribute: ElementAttribute.Country);
        EditFieldViewModel code = FieldOf(attribute: ElementAttribute.CountryCode);
        if (country == null || code == null)
        {
            return;
        }

        if (country.Text == NullEquivalents.StringGeneric || code.Text == NullEquivalents.StringGeneric)
        {
            country.Load(text: string.Empty, isEdited: country.IsEdited);
            code.Load(text: string.Empty, isEdited: code.IsEdited);
            return;
        }

        if (country.Text.Length == 0 && code.Text.Length > 0)
        {
            string name = GeoTagNinja.Helpers.Data.LanguageTZ.DataReadDTCountryCodesNames(
                queryWhat: GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.ISO_3166_1A3,
                inputVal: code.Text,
                returnWhat: GeoTagNinja.Helpers.Data.LanguageMappingQueryOrReturnWhat.Country);
            if (!string.IsNullOrWhiteSpace(value: name))
            {
                country.Load(text: name, isEdited: country.IsEdited);
            }
        }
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
        if (other == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value: changed.Text))
        {
            // Clearing one clears the other (WinForms did both ways).
            if (other.Text.Length > 0)
            {
                other.Text = string.Empty;
            }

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
    ///     "Get from web" (the toponomy group of the Location tab): looks up the country, state, city and so on for the
    ///     position in the boxes and stages them on the current file (the lookup is the one the main window's Apply
    ///     position uses).
    /// </summary>
    [RelayCommand]
    private async Task GetPlaceFromWebAsync()
    {
        FieldValue(attribute: ElementAttribute.GPSLatitude, text: out string lat);
        FieldValue(attribute: ElementAttribute.GPSLongitude, text: out string lng);
        if (lat.Length == 0 || lng.Length == 0)
        {
            Message = Localised(key: "mbx_FrmEditFileData_InfoCoordinatesNeededForAltitude", fallback: "Enter a latitude and a longitude first.");
            return;
        }

        DirectoryElement file = _current;
        IsBusy = true;
        try
        {
            HelperVariables.OperationAPIReturnedOKResponse = true;
            bool found = await Task.Run(function: () => ToponomyStaging.StageFromPosition(
                file: file, latitude: lat, longitude: lng,
                version: DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue));
            Message = ApiResultMessage(found: found);
            SyncKeywords();
            ShowFile(index: _session.Files.ToList().IndexOf(item: file));
            ShowZoneOfOffset();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>After a web lookup: shows the zone (and DST tick) behind the staged offset in the drop-down, as WinForms did.</summary>
    private void ShowZoneOfOffset()
    {
        EditFieldViewModel offset = FieldOf(attribute: ElementAttribute.OffsetTime);
        offset?.SelectZoneFor(offset: offset.Text);
    }

    /// <summary>
    ///     "Get all from web": the same for every file of the list, each from its own position (files without one are
    ///     skipped), like the WinForms button.
    /// </summary>
    [RelayCommand]
    private async Task GetAllFromWebAsync()
    {
        IsBusy = true;
        try
        {
            HelperVariables.OperationAPIReturnedOKResponse = true;
            DirectoryElement shown = _current;
            int done = 0;
            await Task.Run(action: () =>
            {
                foreach (DirectoryElement file in _session.Files)
                {
                    string lat = EditSession.GetText(file: file, attribute: ElementAttribute.GPSLatitude);
                    string lng = EditSession.GetText(file: file, attribute: ElementAttribute.GPSLongitude);
                    if (lat.Length > 0 && lng.Length > 0 &&
                        ToponomyStaging.StageFromPosition(file: file, latitude: lat, longitude: lng,
                            version: DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue))
                    {
                        done++;
                    }
                }
            });
            Message = ApiResultMessage(found: done > 0);
            SyncKeywords();
            ShowFile(index: _session.Files.ToList().IndexOf(item: shown));
            ShowZoneOfOffset();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>"Remove GPS and Location data": stages the removal on every selected file (the current one if none is selected).</summary>
    [RelayCommand]
    private async Task RemoveGeoDataAsync()
    {
        List<DirectoryElement> targets = _selectedIndices.Count > 0
            ? _selectedIndices.Where(predicate: index => index >= 0 && index < _session.Files.Count).Select(selector: index => _session.Files[index]).ToList()
            : [_current];

        // The note about keywords that stay behind is a message box; it is shown from a worker so it cannot block the UI thread.
        await Task.Run(action: () => EditLocation.WarnIfKeywordsRemain(files: targets));
        foreach (DirectoryElement file in targets)
        {
            await EditLocation.RemoveGeoData(file: file);
        }

        SyncKeywords();
        ShowFile(index: _session.Files.ToList().IndexOf(item: _current));
    }

    /// <summary>The altitude's "Get from Web": the elevation of the position in the latitude and longitude boxes.</summary>
    internal async Task GetAltitudeFromWebAsync(EditFieldViewModel altitudeField)
    {
        FieldValue(attribute: ElementAttribute.GPSLatitude, text: out string lat);
        FieldValue(attribute: ElementAttribute.GPSLongitude, text: out string lng);
        if (lat.Length == 0 || lng.Length == 0)
        {
            Message = Localised(key: "mbx_FrmEditFileData_InfoCoordinatesNeededForAltitude", fallback: "Enter a latitude and a longitude first.");
            return;
        }

        IsBusy = true;
        try
        {
            double? altitude = await Task.Run(function: () => EditLocation.AltitudeFromWeb(latitude: lat, longitude: lng));
            if (altitude == null)
            {
                Message = Localised(key: "mbx_FrmEditFileData_WarningNoAltitudeFromWeb", fallback: "The web service has no altitude for this position.");
                return;
            }

            altitudeField.NumberValue = Math.Max(val1: altitudeField.MinValue, val2: Math.Min(val1: altitudeField.MaxValue, val2: (decimal)altitude.Value));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Ctrl+V anywhere in the dialog: when the clipboard holds a latitude/longitude pair ("51.5, -0.12") it fills both
    ///     boxes, as in WinForms. Anything else is left to the box that has the focus.
    /// </summary>
    /// <returns>True when the pair was used.</returns>
    public bool PasteCoordinates(string clipboardText)
    {
        if (!EditLocation.TryParseCoordinatePair(text: clipboardText, latitude: out decimal lat, longitude: out decimal lng))
        {
            return false;
        }

        EditFieldViewModel latField = _allFields.FirstOrDefault(predicate: field => field.Definition.Attribute == ElementAttribute.GPSLatitude);
        EditFieldViewModel lngField = _allFields.FirstOrDefault(predicate: field => field.Definition.Attribute == ElementAttribute.GPSLongitude);
        if (latField == null || lngField == null)
        {
            return false;
        }

        latField.NumberValue = lat;
        lngField.NumberValue = lng;
        SyncKeywords();
        return true;
    }

    private readonly List<int> _selectedIndices = [];

    /// <summary>The files selected in the list (it takes several, as in WinForms); Remove geo data acts on all of them.</summary>
    public void SetSelectedIndices(IEnumerable<int> indices)
    {
        _selectedIndices.Clear();
        _selectedIndices.AddRange(collection: indices);
    }

    private static string ApiResultMessage(bool found)
    {
        return HelperVariables.OperationAPIReturnedOKResponse
            ? found
                ? Localised(key: "mbx_FrmEditFileData_InfoDataUpdated", fallback: "Data Updated.")
                : Localised(key: "mbx_FrmEditFileData_InfoNoPlaceFound", fallback: "No place was found for this position.")
            : Localised(key: "mbx_FrmEditFileData_ErrorAPIError", fallback: "The app could not reach the web service.");
    }

    private static string Localised(string key,
                                    string fallback)
    {
        string text = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);
        return string.IsNullOrWhiteSpace(value: text) || text == key ? fallback : text;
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
            Message = Localised(key: "mbx_FrmEditFileData_WarningValuesNotValid", fallback: "Some values are not valid (marked red). Correct or clear them first.");
            return false;
        }

        // The list is locked while the edits move to the write queue (a save or a re-read must not interleave).
        FileLocking.FileListBeingUpdated = true;
        try
        {
            CommitLocked();
        }
        finally
        {
            FileLocking.FileListBeingUpdated = false;
        }

        _main.RefreshMap(); // the pin follows the new position (WinForms re-ran the list navigation here)
        return true;
    }

    private void CommitLocked()
    {
        // The taskbar button shows how far the files have come, as in WinForms.
        List<DirectoryElement> edited = _session.Files.Where(predicate: EditSession.HasPendingEdits).ToList();
        for (int done = 0; done < edited.Count; done++)
        {
            _ = _keywordSync.Sync(element: edited[done]);
            TaskbarProgress.SetValue(completed: done + 1, total: edited.Count);
        }

        _session.RememberHistory(attributes: _allFields.Where(predicate: candidate => candidate.HasHistory || candidate.IsList).Select(selector: candidate => candidate.Definition.Attribute));
        foreach (DirectoryElement file in _session.Commit())
        {
            _main.RefreshRow(directoryElement: file);
        }

        TaskbarProgress.SetState(state: UiTaskbarProgress.NoProgress);
    }

    /// <summary>
    ///     Called when the user leaves a location field (or a button changed the location): swaps the place-name keywords of
    ///     the current file for ones matching the location now, and redraws the keyword list. Does nothing when the
    ///     "sync geo keywords" setting is off.
    /// </summary>
    internal void SyncKeywords()
    {
        if (_current != null && _keywordSync.Sync(element: _current))
        {
            EditFieldViewModel keywords = FieldOf(attribute: ElementAttribute.IPTCKeywords);
            bool wasLoading = _loading;
            _loading = true;
            keywords?.Load(text: EditSession.GetText(file: _current, attribute: ElementAttribute.IPTCKeywords),
                isEdited: EditSession.IsEdited(file: _current, attribute: ElementAttribute.IPTCKeywords));
            _loading = wasLoading;
        }
    }

    /// <summary>True for the fields the keyword sync watches (see <see cref="EditKeywordSync.LocationAttributes" />).</summary>
    internal static bool IsLocationField(EditFieldViewModel field)
    {
        return EditKeywordSync.LocationAttributes.Contains(item: field.Definition.Attribute);
    }

    #region Templates and Load from Image

    /// <summary>What the current file shows now, as the values a template stores (empty when no file).</summary>
    internal Dictionary<ElementAttribute, string> CurrentValues()
    {
        return _current == null ? [] : EditTemplateGroups.Capture(element: _current);
    }

    /// <summary>Stages the ticked groups' values on the current file and redraws the dialog from them.</summary>
    internal void ApplyTemplateValues(IReadOnlyDictionary<ElementAttribute, string> values,
                                      IEnumerable<TemplateGroup> groups)
    {
        if (_current == null)
        {
            return;
        }

        EditTemplateGroups.StageOnFile(file: _current, values: values, groups: groups);
        _ = _keywordSync.Sync(element: _current);
        ShowFile(index: _session.Files.ToList().IndexOf(item: _current));
    }

    /// <summary>The caption of a button of the dialog without its "..." or mnemonic, for window titles.</summary>
    internal static string ButtonTitle(string key)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: key).TrimEnd('.');
    }

    /// <summary>Caption of the "Paste What" button (the WinForms "set current values for all images selected for editing").</summary>
    internal string PasteWhatCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_SetCurrentValues", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Set current values for all images selected for editing...");

    /// <summary>The Paste What dialog's model for the current file.</summary>
    internal PasteWhatViewModel NewPasteWhat()
    {
        return new PasteWhatViewModel(source: _current);
    }

    /// <summary>Pastes the ticked values of the current file onto the other files being edited, as pending edits.</summary>
    internal void PasteWhat(PasteWhatViewModel choice)
    {
        EditPaste.Apply(source: _current, targets: _session.Files, attributes: choice.Ticked, taken: choice.TakenMode, create: choice.CreateMode);
        Message = string.Empty;
    }

    internal string LoadFromTemplateCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_LoadFromTemplate", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Load from Template...");

    internal string LoadFromImageCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_LoadFromImage", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Load from Image...");

    internal string SaveAsTemplateCaption { get; } = EditFieldViewModel.LocalisedOr(controlName: "btn_SaveAsTemplate", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button, fallback: "Save as Template...");

    #endregion

    #region "..." menu of the free-text fields

    /// <summary>The fields that have the "..." menu, in tab order.</summary>
    internal IReadOnlyList<EditFieldViewModel> MenuFields => _allFields.Where(predicate: candidate => candidate.IsMenuTarget).ToList();

    /// <summary>The caption of a field in the menu: the field's own, with "Contact" in front on the Contact tab (where several read "City").</summary>
    internal string MenuCaption(EditFieldViewModel field)
    {
        bool contact = field.Definition.Attribute is ElementAttribute.Byline or ElementAttribute.BylineTitle or ElementAttribute.CreatorAddress or
            ElementAttribute.CreatorCity or ElementAttribute.CreatorPostalCode or ElementAttribute.CreatorRegion or ElementAttribute.CreatorCountry or
            ElementAttribute.CreatorPhone or ElementAttribute.CreatorEmail or ElementAttribute.CreatorURL;
        return contact
            ? $"{EditFieldViewModel.LocalisedOr(controlName: "lbl_ContactPrefix", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Contact")} {field.Caption}"
            : field.Caption;
    }

    /// <summary>What a field shows now as one piece of text (a list is its items joined by commas; blank is empty).</summary>
    internal string ValueOf(EditFieldViewModel field)
    {
        string text = field.IsList ? string.Join(separator: ", ", values: field.Items) : field.Text;
        return text == NullEquivalents.StringGeneric ? string.Empty : text.Trim();
    }

    /// <summary>
    ///     Puts text into a field as if the user typed it, which stages it. A list gains the comma-, semicolon- or
    ///     line-separated items it did not have; a single-line field takes the text on one line.
    /// </summary>
    internal void SetFieldValue(EditFieldViewModel field,
                                string text)
    {
        if (field.IsList)
        {
            TagList updated = TagList.From(items: field.Items);
            foreach (string item in text.Split(separator: [',', ';', '\r', '\n'], options: StringSplitOptions.RemoveEmptyEntries))
            {
                updated = updated.With(item: item.Trim());
            }

            field.StageItems(items: updated);
            return;
        }

        field.Text = field.IsMultiLine ? text : text.Replace(oldValue: "\r\n", newValue: " ").Replace(oldValue: "\n", newValue: " ");
    }

    /// <summary>The field of an attribute (for "Copy Selection to Keywords"), or null.</summary>
    internal EditFieldViewModel FieldOf(ElementAttribute attribute)
    {
        return _allFields.FirstOrDefault(predicate: field => field.Definition.Attribute == attribute);
    }

    #endregion

    /// <summary>Cancel: drops every pending edit.</summary>
    public void Cancel()
    {
        _keywordSync.Forget();
        _session.Cancel();
    }
}
