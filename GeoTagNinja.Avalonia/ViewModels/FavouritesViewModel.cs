using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using TimeZoneConverter;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>One line of the favourites tree: a group (country, city and so on) or a favourite.</summary>
public sealed partial class FavouriteNode : ObservableObject
{
    public string Text { get; init; }

    /// <summary>The favourite, or null for a group.</summary>
    internal Favourite Favourite { get; init; }

    public ObservableCollection<FavouriteNode> Children { get; } = [];

    [ObservableProperty]
    private bool _isExpanded;
}

/// <summary>
///     The Manage Favourites dialog. It edits a working copy of the favourites (<see cref="HelperVariables.Favourites" />
///     is only replaced, and saved, by <see cref="TryCommit" /> when the user clicks OK), grouped in a tree. The rules
///     (what a valid edit is, what Duplicate or Add from photo make) are Core's <see cref="FavouriteEditing" />; this
///     class holds the state of the window.
/// </summary>
public sealed partial class FavouritesViewModel : ObservableObject
{
    private const int MaxNodesToExpandAll = 300;
    private const string NodePathSeparator = "\u001f";
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly List<Favourite> _favourites = [];
    private readonly HashSet<FavouriteGroupKey> _groupKeys = [.. FavouriteGrouping.DefaultKeys];
    private readonly Func<DirectoryElement> _selectedPhoto;

    private Favourite _current;
    private bool _loading;
    private bool _rebuilding;
    private bool _syncingCountry;
    private bool _editsPending;
    private bool _listChanged;
    private FavouriteNode _selectedNode;

    internal FavouritesViewModel(Func<DirectoryElement> selectedPhoto)
    {
        _selectedPhoto = selectedPhoto;
        foreach (Favourite favourite in HelperVariables.Favourites)
        {
            _favourites.Add(item: favourite.Clone());
        }

        Countries = Helpers.Localisation.Countries.GetCountries();
        CountryCodes = Helpers.Localisation.Countries.GetCountryCodes();
        TimeZoneIds = ["", .. TZConvert.KnownIanaTimeZoneNames.OrderBy(keySelector: name => name, comparer: StringComparer.Ordinal)];

        RebuildTree(select: null);
    }

    #region Captions

    private static string Cap(string key,
                              string fallback,
                              HelperControlAndMessageBoxHandling.FakeControlTypes type = HelperControlAndMessageBoxHandling.FakeControlTypes.Label)
    {
        return EditFieldViewModel.LocalisedOr(controlName: key, type: type, fallback: fallback);
    }

    private static string Msg(string key,
                              string fallback)
    {
        return Cap(key: key, fallback: fallback, type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);
    }

    public string Title { get; } = Cap(key: "FrmManageFavourites", fallback: "Manage Favourites", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Form);
    public string AllFavouritesCaption { get; } = Cap(key: "gbx_AllFavourites", fallback: "All Favourites");
    public string DetailsCaption { get; } = Cap(key: "gbx_FavouriteDetails", fallback: "Details");
    public string AdditionalInfoCaption { get; } = Cap(key: "gbx_FavouriteAdditionalInfo", fallback: "Additional Info");
    public string NameCaption { get; } = Cap(key: "lbl_FavouriteName", fallback: "Name:");
    public string CoordinatesCaption { get; } = Cap(key: "lbl_FavouriteCoordinates", fallback: "Coordinates:");
    public string RadiusCaption { get; } = Cap(key: "lbl_FavouriteRadius", fallback: "Radius [m]:");
    public string AutoAssignCaption { get; } = Cap(key: "ckb_FavouriteAutoAssign", fallback: "Auto Assign", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox);
    public string SnapCaption { get; } = Cap(key: "ckb_FavouriteSnap", fallback: "Snap Images to Favourite Position", type: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox);
    public string AltitudeCaption { get; } = Cap(key: "lbl_GPSAltitude", fallback: "Altitude");
    public string TimeZoneCaption { get; } = Cap(key: "lbl_FavouriteTimeZone", fallback: "Time Zone:");
    public string CountryCodeCaption { get; } = Cap(key: "lbl_CountryCode", fallback: "Country Code:");
    public string CountryCaption { get; } = Cap(key: "lbl_Country", fallback: "Country:");
    public string StateCaption { get; } = Cap(key: "lbl_State", fallback: "State/Province:");
    public string CityCaption { get; } = Cap(key: "lbl_City", fallback: "City:");
    public string SublocationCaption { get; } = Cap(key: "lbl_Sublocation", fallback: "Sublocation:");
    public string KeywordsCaption { get; } = Cap(key: "lbl_FavouriteKeywords", fallback: "Keywords:");
    public string GetFromWebCaption { get; } = Cap(key: "btn_FavouriteGetFromWeb", fallback: "Get from Web", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string ClearAllCaption { get; } = Cap(key: "btn_FavouriteClearAll", fallback: "Clear All Values", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string AcceptCaption { get; } = Cap(key: "btn_FavouriteAccept", fallback: "Accept", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string DiscardCaption { get; } = Cap(key: "btn_FavouriteDiscard", fallback: "Discard", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string AddKeywordCaption { get; } = Cap(key: "btn_FavouriteAddKeyword", fallback: "Add", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string RemoveKeywordCaption { get; } = Cap(key: "btn_FavouriteRemoveKeyword", fallback: "Remove", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Button);
    public string DuplicateCaption { get; } = Cap(key: "tsb_Duplicate", fallback: "Duplicate", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string DeleteCaption { get; } = Cap(key: "tsb_Delete", fallback: "Delete", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string AddFromPhotoCaption { get; } = Cap(key: "tsb_AddFromSelection", fallback: "Add from selected photo", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByCaption { get; } = Cap(key: "tsd_GroupBy", fallback: "Group By", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByCountryCodeCaption { get; } = Cap(key: "tmi_GroupByCountryCode", fallback: "Country Code", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByCountryCaption { get; } = Cap(key: "tmi_GroupByCountry", fallback: "Country", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByStateCaption { get; } = Cap(key: "tmi_GroupByState", fallback: "State/Province", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByCityCaption { get; } = Cap(key: "tmi_GroupByCity", fallback: "City", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByCoordinatesCaption { get; } = Cap(key: "tmi_GroupByCoordinates", fallback: "Coordinates", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string GroupByNoneCaption { get; } = Cap(key: "tmi_GroupByNone", fallback: "No Groupings", type: HelperControlAndMessageBoxHandling.FakeControlTypes.ToolStripMenuItem);
    public string OkCaption { get; } = Cap(key: "Generic_OK", fallback: "OK", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic);
    public string CancelCaption { get; } = Cap(key: "Generic_Cancel", fallback: "Cancel", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic);

    private static readonly string CountFormat = Cap(key: "lbl_FavouritesCount", fallback: "{0} items ({1} selected)");

    #endregion

    #region The list and the tree

    public string[] Countries { get; }
    public string[] CountryCodes { get; }
    public List<string> TimeZoneIds { get; }

    [ObservableProperty]
    private ObservableCollection<FavouriteNode> _nodes = [];

    public string CountText => string.Format(format: CountFormat, arg0: _favourites.Count, arg1: _current == null ? 0 : 1);

    public bool GroupByCountryCode { get => _groupKeys.Contains(item: FavouriteGroupKey.CountryCode); set => SetGroup(key: FavouriteGroupKey.CountryCode, on: value, property: nameof(GroupByCountryCode)); }
    public bool GroupByCountry { get => _groupKeys.Contains(item: FavouriteGroupKey.Country); set => SetGroup(key: FavouriteGroupKey.Country, on: value, property: nameof(GroupByCountry)); }
    public bool GroupByState { get => _groupKeys.Contains(item: FavouriteGroupKey.State); set => SetGroup(key: FavouriteGroupKey.State, on: value, property: nameof(GroupByState)); }
    public bool GroupByCity { get => _groupKeys.Contains(item: FavouriteGroupKey.City); set => SetGroup(key: FavouriteGroupKey.City, on: value, property: nameof(GroupByCity)); }
    public bool GroupByCoordinates { get => _groupKeys.Contains(item: FavouriteGroupKey.Coordinates); set => SetGroup(key: FavouriteGroupKey.Coordinates, on: value, property: nameof(GroupByCoordinates)); }

    private void SetGroup(FavouriteGroupKey key,
                          bool on,
                          string property)
    {
        if (on == _groupKeys.Contains(item: key))
        {
            return;
        }

        _ = on ? _groupKeys.Add(item: key) : _groupKeys.Remove(item: key);
        OnPropertyChanged(propertyName: property);
        RebuildTree(select: _current);
    }

    [RelayCommand]
    private void GroupByNone()
    {
        _groupKeys.Clear();
        foreach (string property in new[] { nameof(GroupByCountryCode), nameof(GroupByCountry), nameof(GroupByState), nameof(GroupByCity), nameof(GroupByCoordinates) })
        {
            OnPropertyChanged(propertyName: property);
        }

        RebuildTree(select: _current);
    }

    /// <summary>
    ///     Rebuilds the tree from the working copy, grouped as ticked, and selects a favourite in it. The details panel
    ///     is left alone, so edits pending on the selected favourite survive a regrouping.
    /// </summary>
    private void RebuildTree(Favourite select)
    {
        string blankLabel = Cap(key: "tmi_GroupByBlank", fallback: "(none)", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Generic);

        List<(Favourite Favourite, List<string> Path)> placed = FavouriteGrouping
           .InDisplayOrder(favourites: _favourites)
           .Select(selector: favourite => (Favourite: favourite,
                Path: FavouriteGrouping.PathFor(favourite: favourite, keys: _groupKeys, blankLabel: blankLabel)))
           .OrderBy(keySelector: item => string.Join(separator: NodePathSeparator, values: item.Path),
                comparer: StringComparer.CurrentCultureIgnoreCase)
           .ToList();

        _rebuilding = true;
        try
        {
            ObservableCollection<FavouriteNode> roots = [];
            Dictionary<string, FavouriteNode> groupNodes = new(comparer: StringComparer.CurrentCultureIgnoreCase);
            FavouriteNode selectNode = null;
            bool expandAll = placed.Count <= MaxNodesToExpandAll;

            foreach ((Favourite favourite, List<string> path) in placed)
            {
                ObservableCollection<FavouriteNode> level = roots;
                string key = "";
                foreach (string segment in path)
                {
                    key += NodePathSeparator + segment;
                    if (!groupNodes.TryGetValue(key: key, value: out FavouriteNode groupNode))
                    {
                        groupNode = new FavouriteNode { Text = segment, IsExpanded = expandAll };
                        level.Add(item: groupNode);
                        groupNodes[key: key] = groupNode;
                    }

                    level = groupNode.Children;
                }

                FavouriteNode leaf = new() { Text = favourite.FavouriteName, Favourite = favourite };
                level.Add(item: leaf);
                if (ReferenceEquals(objA: favourite, objB: select))
                {
                    selectNode = leaf;
                    // make sure the selected leaf is visible even in a big tree that starts collapsed
                    foreach (FavouriteNode group in groupNodes.Values)
                    {
                        if (group.Children.Contains(item: leaf))
                        {
                            group.IsExpanded = true;
                        }
                    }
                }
            }

            Nodes = roots;
            _selectedNode = selectNode;
            OnPropertyChanged(propertyName: nameof(SelectedNode));
        }
        finally
        {
            _rebuilding = false;
        }

        if (select == null || _selectedNode == null)
        {
            LoadFavourite(favourite: null);
        }
        else if (!ReferenceEquals(objA: _current, objB: select))
        {
            LoadFavourite(favourite: select);
        }

        OnPropertyChanged(propertyName: nameof(CountText));
    }

    /// <summary>The tree's selection. Moving to another favourite with edits pending asks what to do with them first.</summary>
    public FavouriteNode SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(objA: value, objB: _selectedNode))
            {
                return;
            }

            if (!_rebuilding && _editsPending && !ReferenceEquals(objA: value?.Favourite, objB: _current) && !ResolvePendingEdits())
            {
                // the user backed out: put the selection back once this change has been dealt with.
                FavouriteNode previous = _selectedNode;
                Dispatcher.UIThread.Post(action: () =>
                {
                    _selectedNode = previous;
                    OnPropertyChanged(propertyName: nameof(SelectedNode));
                });
                return;
            }

            _selectedNode = value;
            OnPropertyChanged();
            if (!_rebuilding)
            {
                LoadFavourite(favourite: value?.Favourite);
                OnPropertyChanged(propertyName: nameof(CountText));
            }
        }
    }

    #endregion

    #region The details panel

    public bool HasFavourite => _current != null;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _coordinatesText = "";

    [ObservableProperty]
    private decimal _radius;

    [ObservableProperty]
    private bool _autoAssign;

    [ObservableProperty]
    private bool _snap;

    [ObservableProperty]
    private string _altitude = "";

    [ObservableProperty]
    private string _timeZoneId = "";

    [ObservableProperty]
    private string _countryCode = "";

    [ObservableProperty]
    private string _country = "";

    [ObservableProperty]
    private string _state = "";

    [ObservableProperty]
    private string _city = "";

    [ObservableProperty]
    private string _sublocation = "";

    [ObservableProperty]
    private string _keywordInput = "";

    [ObservableProperty]
    private string _selectedKeyword;

    public ObservableCollection<string> Keywords { get; } = [];

    /// <summary>Snapping only means something for photos that are auto-assigned.</summary>
    public bool CanSnap => AutoAssign;

    public bool EditsPending => _editsPending;

    partial void OnNameChanged(string value) => Touched();
    partial void OnRadiusChanged(decimal value) => Touched();
    partial void OnSnapChanged(bool value) => Touched();
    partial void OnAltitudeChanged(string value) => Touched();
    partial void OnTimeZoneIdChanged(string value) => Touched();
    partial void OnStateChanged(string value) => Touched();
    partial void OnCityChanged(string value) => Touched();
    partial void OnSublocationChanged(string value) => Touched();

    partial void OnAutoAssignChanged(bool value)
    {
        OnPropertyChanged(propertyName: nameof(CanSnap));
        Touched();
    }

    partial void OnCountryChanged(string value)
    {
        if (_syncingCountry || _loading)
        {
            return;
        }

        // only a name from the list fills in its code; anything else (a typed or imported value) is kept as it is.
        if (Countries.Contains(value: value?.Trim(), comparer: StringComparer.OrdinalIgnoreCase))
        {
            SetCountry(code: "", name: value);
        }

        SetEditsPending(pending: true);
    }

    partial void OnCountryCodeChanged(string value)
    {
        if (_syncingCountry || _loading)
        {
            return;
        }

        if (CountryCodes.Contains(value: value?.Trim(), comparer: StringComparer.OrdinalIgnoreCase))
        {
            SetCountry(code: value, name: "");
        }

        SetEditsPending(pending: true);
    }

    private void Touched()
    {
        if (!_loading)
        {
            SetEditsPending(pending: true);
        }
    }

    private void SetEditsPending(bool pending)
    {
        _editsPending = pending && _current != null;
        OnPropertyChanged(propertyName: nameof(EditsPending));
        AcceptCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Fills the details panel from a favourite, or empties it for none.</summary>
    private void LoadFavourite(Favourite favourite)
    {
        _loading = true;
        try
        {
            _current = favourite;
            FavouriteDraft draft = FavouriteEditing.DraftOf(favourite: favourite);

            Name = draft.Name;
            CoordinatesText = FavouriteEditing.DescribePosition(favourite: favourite);
            Radius = draft.Radius;
            AutoAssign = draft.AutoAssign;
            Snap = draft.Snap;
            Altitude = draft.Altitude;
            TimeZoneId = draft.TimeZoneId;
            SetCountry(code: draft.CountryCode, name: draft.Country);
            State = draft.State;
            City = draft.City;
            Sublocation = draft.Sublocation;
            Keywords.Clear();
            foreach (string keyword in draft.Keywords)
            {
                Keywords.Add(item: keyword);
            }

            KeywordInput = "";
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(propertyName: nameof(HasFavourite));
        OnPropertyChanged(propertyName: nameof(CanSnap));
        DuplicateCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        GetFromWebCommand.NotifyCanExecuteChanged();
        ClearAllCommand.NotifyCanExecuteChanged();
        SetEditsPending(pending: false);
    }

    /// <summary>
    ///     Shows a country: the code and the name are looked up from one another, and whichever the favourite has that
    ///     is not on the lists is shown as it is rather than dropped.
    /// </summary>
    private void SetCountry(string code,
                            string name)
    {
        _syncingCountry = true;
        try
        {
            code = code?.Trim() ?? "";
            name = name?.Trim() ?? "";

            if (name.Length == 0 && code.Length > 0)
            {
                name = LanguageTZ.DataReadDTCountryCodesNames(queryWhat: LanguageMappingQueryOrReturnWhat.ISO_3166_1A3, inputVal: code,
                           returnWhat: LanguageMappingQueryOrReturnWhat.Country) ?? "";
            }
            else if (code.Length == 0 && name.Length > 0)
            {
                code = LanguageTZ.DataReadDTCountryCodesNames(queryWhat: LanguageMappingQueryOrReturnWhat.Country, inputVal: name,
                           returnWhat: LanguageMappingQueryOrReturnWhat.ISO_3166_1A3) ?? "";
            }

            CountryCode = code;
            Country = name;
        }
        finally
        {
            _syncingCountry = false;
        }
    }

    #endregion

    #region Accept and discard

    private bool CanAcceptOrDiscard() => _editsPending;

    [RelayCommand(CanExecute = nameof(CanAcceptOrDiscard))]
    private void Accept()
    {
        _ = TryAccept();
    }

    [RelayCommand(CanExecute = nameof(CanAcceptOrDiscard))]
    private void Discard()
    {
        LoadFavourite(favourite: _current);
    }

    /// <summary>Asks what to do with the edits pending on the selected favourite. False: the user backed out, or accepting failed.</summary>
    private bool ResolvePendingEdits()
    {
        if (!_editsPending)
        {
            return true;
        }

        switch (UiServices.ShowMessageBoxWithResult(message: Msg(key: "mbx_FrmManageFavourites_QuestionAcceptChanges", fallback: "Accept the changes to this favourite?"),
                    buttons: UiMessageButtons.YesNoCancel, icon: UiMessageIcon.Question))
        {
            case UiDialogResult.Yes:
                return TryAccept();
            case UiDialogResult.No:
                LoadFavourite(favourite: _current);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Checks the edited values and, if they are fine, copies them into the selected favourite. Tells the user why if not.</summary>
    private bool TryAccept()
    {
        if (_current == null)
        {
            return true;
        }

        FavouriteDraft draft = new()
        {
            Name = Name, Radius = (int)Radius, AutoAssign = AutoAssign, Snap = Snap, Altitude = Altitude, TimeZoneId = TimeZoneId,
            CountryCode = CountryCode, Country = Country, State = State, City = City, Sublocation = Sublocation, Keywords = [.. Keywords]
        };

        FavouriteProblem problem = FavouriteEditing.TryAccept(target: _current, draft: draft, all: _favourites);
        if (problem != FavouriteProblem.None)
        {
            Warn(message: problem switch
            {
                FavouriteProblem.NameBlank => Msg(key: "mbx_FrmMainApp_InfoFavouriteNameCannotBeBlank", fallback: "The favourite's name cannot be blank."),
                FavouriteProblem.NameTaken => Msg(key: "mbx_FrmManageFavourites_WarningNameTaken", fallback: "Another favourite already has this name."),
                _ => Msg(key: "mbx_FrmManageFavourites_WarningAltitudeInvalid", fallback: "The altitude must be a number.")
            });
            return false;
        }

        _listChanged = true;
        SetEditsPending(pending: false);

        // the name and the location may have moved it to another branch of the tree.
        RebuildTree(select: _current);
        return true;
    }

    private static void Warn(string message)
    {
        UiServices.ShowMessageBox(message: message, icon: UiMessageIcon.Warning, buttons: UiMessageButtons.OK);
    }

    #endregion

    #region Toolbar

    private bool HasCurrent() => _current != null;

    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private void Duplicate()
    {
        if (_current == null || !ResolvePendingEdits())
        {
            return;
        }

        AddAndSelect(favourite: FavouriteEditing.Duplicate(source: _current, all: _favourites));
    }

    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private void Delete()
    {
        if (_current == null ||
            UiServices.ShowMessageBoxWithResult(
                message: string.Format(format: Msg(key: "mbx_FrmManageFavourites_QuestionDelete", fallback: "Delete the favourite '{0}'?"), arg0: _current.FavouriteName),
                buttons: UiMessageButtons.YesNo, icon: UiMessageIcon.Question) != UiDialogResult.Yes)
        {
            return;
        }

        _ = _favourites.Remove(item: _current);
        _listChanged = true;
        _current = null;
        SetEditsPending(pending: false);
        RebuildTree(select: null);
    }

    /// <summary>Makes a new favourite from the photo selected in the main window.</summary>
    [RelayCommand]
    private void AddFromPhoto()
    {
        if (!ResolvePendingEdits())
        {
            return;
        }

        DirectoryElement photo = _selectedPhoto?.Invoke();
        if (photo == null)
        {
            Warn(message: Msg(key: "mbx_FrmMainApp_WarningNoItemSelected", fallback: "Please select a file in the main window first."));
            return;
        }

        Favourite favourite = FavouriteEditing.FromPhoto(directoryElement: photo, all: _favourites);
        if (favourite == null)
        {
            Warn(message: Msg(key: "mbx_FrmManageFavourites_WarningNoCoordinates", fallback: "The selected file has no coordinates, so there is no position to save."));
            return;
        }

        AddAndSelect(favourite: favourite);
        NameFocusRequested?.Invoke(sender: this, e: EventArgs.Empty);
    }

    /// <summary>Raised after a favourite was made from a photo, so the window can put the cursor in the name box.</summary>
    internal event EventHandler NameFocusRequested;

    private void AddAndSelect(Favourite favourite)
    {
        _favourites.Add(item: favourite);
        _listChanged = true;
        _current = null;
        RebuildTree(select: favourite);
    }

    #endregion

    #region Location, keywords and clearing

    /// <summary>
    ///     Fills country, state, city, sublocation and time zone from the web (the lookup and custom rules the Edit
    ///     dialog uses) for the favourite's position.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private async Task GetFromWebAsync()
    {
        if (!FavouriteMatcher.TryGetPosition(favourite: _current, latitude: out double latitude, longitude: out double longitude))
        {
            Warn(message: Msg(key: "mbx_FrmManageFavourites_WarningNoCoordinates", fallback: "This favourite has no valid coordinates."));
            return;
        }

        string lat = latitude.ToString(provider: CultureInfo.InvariantCulture);
        string lng = longitude.ToString(provider: CultureInfo.InvariantCulture);
        string fileName = Name;
        HelperVariables.OperationAPIReturnedOKResponse = true;

        DataTable toponomy;
        try
        {
            toponomy = await Task.Run(function: () => ReadExifData.DTFromAPIExifGetToponomyFromWebOrSQL(lat: lat, lng: lng, fileNameWithoutPath: fileName));
        }
        catch (Exception ex)
        {
            Log.Warn(exception: ex, message: "Favourite: web lookup failed");
            Warn(message: ex.Message);
            return;
        }

        if (toponomy == null || toponomy.Rows.Count == 0)
        {
            // a failed request has already told the user why; an empty answer has not.
            if (HelperVariables.OperationAPIReturnedOKResponse)
            {
                UiServices.ShowMessageBox(message: Msg(key: "mbx_FrmManageFavourites_InfoWebNothingFound", fallback: "The web service has nothing for this position."),
                    icon: UiMessageIcon.Information, buttons: UiMessageButtons.OK);
            }

            return;
        }

        DataRow row = toponomy.Rows[index: 0];
        SetCountry(code: Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.CountryCode),
            name: Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.Country));
        State = Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.State);
        City = Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.City);
        Sublocation = Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.Sublocation);

        string timeZone = Cell(row: row, item: DefaultColumnNamesFromElementAttributesForFileEditing.timezoneId);
        if (timeZone.Length > 0)
        {
            TimeZoneId = timeZone;
        }

        SetEditsPending(pending: true);
    }

    private static string Cell(DataRow row,
                               DefaultColumnNamesFromElementAttributesForFileEditing item)
    {
        string columnName = ToponomyColumns.DefaultEnglishNamesToColumnHeaders[
            key: ReadExifData.GetToponomyDataColumnName(itemName: item, useDefaultHardcodedEnglishValues: true)];

        return row.Table.Columns.Contains(name: columnName) ? $"{row[columnName: columnName]}".Trim() : "";
    }

    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private void ClearAll()
    {
        _loading = true;
        try
        {
            Radius = 0;
            AutoAssign = false;
            Snap = false;
            Altitude = "";
            TimeZoneId = "";
            SetCountry(code: "", name: "");
            State = "";
            City = "";
            Sublocation = "";
            Keywords.Clear();
            KeywordInput = "";
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(propertyName: nameof(CanSnap));
        SetEditsPending(pending: true);
    }

    [RelayCommand]
    private void AddKeyword()
    {
        string keyword = KeywordInput?.Trim() ?? "";
        if (keyword.Length == 0)
        {
            return;
        }

        if (!Keywords.Contains(value: keyword, comparer: StringComparer.OrdinalIgnoreCase))
        {
            Keywords.Add(item: keyword);
            SetEditsPending(pending: _current != null);
        }

        KeywordInput = "";
    }

    [RelayCommand]
    private void RemoveKeyword()
    {
        if (SelectedKeyword != null && Keywords.Remove(item: SelectedKeyword))
        {
            SetEditsPending(pending: _current != null);
        }
    }

    #endregion

    #region OK and Cancel

    /// <summary>Whether closing without OK would lose something.</summary>
    internal bool HasUnsavedChanges => _listChanged || _editsPending;

    /// <summary>The question to ask before closing without OK.</summary>
    internal static string DiscardQuestion => Msg(key: "mbx_FrmManageFavourites_QuestionDiscardAll", fallback: "Close without saving your changes to the favourites?");

    /// <summary>
    ///     OK: accepts the pending edit, then replaces the favourites and saves them. False (and the user told) if an
    ///     edit is not acceptable or the save failed; the favourites are then as they were.
    /// </summary>
    internal bool TryCommit()
    {
        if (_editsPending && !TryAccept())
        {
            return false;
        }

        try
        {
            FavouriteEditing.Commit(live: HelperVariables.Favourites, working: _favourites, persist: Favourites.DataWriteSQLiteClearAndUpdateFavourites);
        }
        catch (Exception ex)
        {
            Log.Error(exception: ex, message: "Could not save the favourites");
            UiServices.ShowMessageBox(message: ex.Message, icon: UiMessageIcon.Error, buttons: UiMessageButtons.OK);
            return false;
        }

        UiServices.ReloadFavouritesDropDown();
        return true;
    }

    #endregion
}
