using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Avalonia.Services;
using GeoTagNinja.Avalonia.Themes;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Helpers.Update;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Runtime.CompilerServices;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>A value with the text shown for it in a drop-down.</summary>
public sealed record Choice(string Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>One custom rule as a grid row (wraps <see cref="CustomRuleRow" />).</summary>
public sealed class RuleRowViewModel : ObservableObject
{
    internal CustomRuleRow Row { get; }

    internal RuleRowViewModel(CustomRuleRow row)
    {
        Row = row;
    }

    public string CountryCode { get => Row.CountryCode; set { Row.CountryCode = value ?? ""; OnPropertyChanged(); } }
    public string DataPointName { get => Row.DataPointName; set { Row.DataPointName = value ?? ""; OnPropertyChanged(); } }
    public string ConditionType { get => Row.ConditionType; set { Row.ConditionType = value ?? ""; OnPropertyChanged(); } }
    public string ConditionValue { get => Row.ConditionValue; set { Row.ConditionValue = value ?? ""; OnPropertyChanged(); } }
    public string TargetName { get => Row.TargetName; set { Row.TargetName = value ?? ""; OnPropertyChanged(); } }

    public string Outcome
    {
        get => Row.Outcome;
        set
        {
            Row.Outcome = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(propertyName: nameof(CustomEnabled));
        }
    }

    public string OutcomeCustom { get => Row.OutcomeCustom; set { Row.OutcomeCustom = value ?? ""; OnPropertyChanged(); } }

    /// <summary>The custom text only applies to the "Custom" outcome.</summary>
    public bool CustomEnabled => Row.Outcome == "Custom";
}

/// <summary>One country's city allocation as a grid row.</summary>
public sealed class CityRowViewModel : ObservableObject
{
    private string _allocation;

    internal CityRowViewModel(string countryCode,
                              string countryName,
                              string allocation)
    {
        CountryCode = countryCode;
        CountryName = countryName;
        _allocation = allocation;
    }

    public string CountryCode { get; }

    public string CountryName { get; }

    public string Allocation
    {
        get => _allocation;
        set => SetProperty(field: ref _allocation, newValue: value ?? "Undefined");
    }
}

/// <summary>
///     The Settings dialog. Everything the user edits lives in a copy (a <see cref="SettingsSnapshot" /> of the settings
///     table, working copies of the two rule tables); only <see cref="Apply" /> (OK) writes anything, so Cancel and
///     closing the window need no undo. The WinForms dialog queued settings but bound the rule grids straight to the live
///     tables, so rule edits took effect even after Cancel.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private const string App = "tpg_Application";
    private const string Rules = "tpg_CustomRules";
    private const string Files = SettingsSnapshot.FileOptionsTab;

    private readonly SettingsSnapshot _snapshot;
    private readonly CustomRulesWorkingCopy _rules;
    private readonly string _originalLanguage;
    private string _selectedExtension;
    private string _themeId;
    private string _originalThemeId = ThemeService.DefaultThemeId;
    private string _textSizeId;
    private string _originalTextSizeId = TextSizeScale.DefaultId;

    internal SettingsViewModel()
    {
        _snapshot = new SettingsSnapshot(settings: HelperVariables.DtHelperDataApplicationSettings);
        _rules = new CustomRulesWorkingCopy(table: HelperVariables.DtCustomRules);
        CityLogic = new CityLogicWorkingCopy(table: HelperVariables.DtCustomCityLogic);

        // The startup radios: a settings database from before the feature has neither ticked.
        if (!_snapshot.GetBool(tab: App, id: "rbt_SetStartup_Folder") && !_snapshot.GetBool(tab: App, id: "rbt_UseLastUsedFolder"))
        {
            _snapshot.SetBool(tab: App, id: "rbt_SetStartup_Folder", value: true);
        }

        RuleRows = new ObservableCollection<RuleRowViewModel>(collection: _rules.Rows.Select(selector: r => new RuleRowViewModel(row: r)));
        FillCityRows();

        Languages = LanguageManager.GetTranslatedLanguages().Select(selector: LanguageChoice).ToList();
        ApiLanguages = HelperVariables.DTLanguageMapping.AsEnumerable()
                                      .Select(selector: r => LanguageChoice(code: r.Field<string>(columnName: "languageCode")))
                                      .ToList();
        _originalLanguage = LanguageCode;
        Themes = ThemeService.Themes.Select(selector: t => new Choice(Value: t.Id, Text: LocalisedChoiceNames.Theme(theme: t))).ToList();
        TextSizes = TextSizeScale.Steps.Select(selector: t => new Choice(Value: t.Id, Text: LocalisedChoiceNames.TextSize(step: t))).ToList();

        Extensions = SupportedFileExtensions.AllCompatibleExtensions().ToList();
        _selectedExtension = ExtensionName(entry: Extensions.FirstOrDefault());
        RefreshCaptions();
        RefreshVideoFilter();
    }

    #region Captions

    /// <summary>Captions by resource key, in the current language (access keys removed).</summary>
    public Dictionary<string, string> Captions { get; } = [];

    // The key of every caption the dialog shows, with the English text used when a key has no entry.
    private static readonly (string Key, string Fallback)[] CaptionKeys =
    [
        ("tmi_Settings_Settings", "Settings"), ("tpg_Application", "Application"), ("tpg_GeoNames", "GeoNames"), ("tpg_FileOptions", "File Options"),
        ("tpg_CustomCityLogic", "City Assignment"), ("tpg_CustomRules", "Custom Rules"),
        ("gbx_AppSettings", "Application"), ("gbx_Startup_Folder", "Startup folder"), ("gbx_MapColourMode", "Map colour mode"),
        ("gbx_GeoNamesSettings", "GeoNames"), ("gbx_GeoNamesLanguageSettings", "GeoNames language"),
        ("ckb_AlwaysRecenterMap", "Always recentre map"), ("ckb_RetainMapZoom", "Retain map zoom"), ("ckb_ResetMapToZero", "Reset map when a value is missing"),
        ("ckb_UpdateCheckPreRelease", "Check for pre-releases"), ("ckb_UseImperialNotMetric", "Use imperial units"),
        ("ckb_RemoveGeoDataRemovesTimeOffset", "Removing geodata removes the time offset"), ("ckb_DoNotDownloadAltitude", "Do not download altitude"),
        ("ckb_PreserveFileModifiedDate", "Preserve the file's modified date"), ("ckb_SyncGeoKeywords", "Keep keywords in step with the location"),
        ("ckb_ShowChangelogAfterUpdate", "Show the changelog after an update"), ("ckb_CheckForUpdates", "Check for updates"),
        ("ckb_EnableVideoFiles", "Show video files (experimental)"), ("lbl_Language", "Language"),
        ("rbt_SetStartup_Folder", "Start in this folder"), ("rbt_UseLastUsedFolder", "Start in the last used folder"),
        ("rbt_MapColourModeNormal", "Normal"), ("rbt_MapColourModeDarkInverse", "Dark (inverse)"), ("rbt_MapColourModeDarkPale", "Dark (pale)"),
        ("lbl_FfmpegPath", "Path to ffmpeg (optional, for video previews)"), ("btn_FfmpegBrowse", "Browse..."),
        ("lbl_GeoNames_UserName", "GeoNames username"), ("lbl_GeoNames_Pwd", "GeoNames password"),
        ("Generic_ShowUserName", "Show username"), ("Generic_ShowPassword", "Show password"),
        ("ckb_PopulatedPlacesOnly", "Populated places only"), ("rbt_UseGeoNamesLocalLanguage", "Use the local language"), ("rbt_TryUseGeoNamesLanguage", "Try this language"),
        ("ckb_ReplaceBlankToponyms", "Replace blank toponyms with"), ("lbl_ChoiceRadius", "Search radius (km)"), ("lbl_ChoiceOfferCount", "Number of choices to offer"),
        ("ckb_ProcessOriginalFile", "Process the original file"), ("ckb_ResetFileDateToCreated", "Reset the file date to the created date"),
        ("ckb_AddXMPSideCar", "Add an XMP sidecar"), ("ckb_OverwriteOriginal", "Overwrite the original"),
        ("ckb_IncludePredeterminedCountries", "Include predetermined countries"), ("ckb_StopProcessingRules", "Stop processing rules once one has matched"),
        ("btn_ResetToDefaults", "Reset to Defaults"), ("btn_ExportSettings", "Export settings"), ("btn_ImportSettings", "Import settings"),
        ("Generic_OK", "OK"), ("Generic_Cancel", "Cancel"), ("Generic_Delete", "Delete"), ("Generic_Country", "Country"), ("Generic_Miles", "mi"),
        ("clh_DataPointName", "What"), ("clh_DataPointConditionType", "If"), ("clh_DataPointConditionValue", "Value"),
        ("clh_TargetPointName", "Then"), ("clh_TargetPointOutcome", "Becomes"), ("clh_TargetPointOutcomeCustom", "Custom Outcome"),
        ("clh_TargetPointNameCustomCityLogic", "Reads city from"),
        ("gbx_SettingsMap", "Map"), ("gbx_SettingsFiles", "Reading and writing files"), ("gbx_SettingsDisplay", "Language, units and appearance"),
        ("gbx_SettingsUpdates", "Updates"), ("gbx_SettingsVideo", "Video"),
        ("lbl_Theme", "Theme"), ("lbl_TextSize", "Text size"), ("btn_AddRule", "Add rule"), ("btn_MoveUp", "Move up"), ("btn_MoveDown", "Move down"),
        ("lbl_RulesAppliedOnOk", "Changes to the rules are applied when you click OK; Cancel discards them. To apply them to files you have already looked up, right-click the files and choose Remove Cached Data.")
    ];

    // Long explanations are Markdown (shown by MarkdownBlock); the English text is the fallback for a missing translation.
    private static readonly string[] LongTextKeys = ["lbl_CustomRulesExplanation", "lbl_CustomCityLogicExplanation", "lbl_RegisterGeoNames"];

    private void RefreshCaptions()
    {
        foreach ((string key, string fallback) in CaptionKeys)
        {
            Captions[key] = EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: fallback);
        }

        // Not through LocalisedOr: Markdown has its own markers and line breaks.
        foreach (string key in LongTextKeys)
        {
            Captions[key] = HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);
        }
    }

    #endregion

    #region Setting accessors

    private bool GetB(string id, bool fallback = false, string tab = App) => _snapshot.GetBool(tab: tab, id: id, fallback: fallback);

    private void SetB(string id, bool value, string tab = App, [CallerMemberName] string property = null)
    {
        _snapshot.SetBool(tab: tab, id: id, value: value);
        OnPropertyChanged(propertyName: property);
    }

    private string GetS(string id, string tab = App) => _snapshot.Get(tab: tab, id: id);

    private void SetS(string id, string value, string tab = App, [CallerMemberName] string property = null)
    {
        _snapshot.Set(tab: tab, id: id, value: value);
        OnPropertyChanged(propertyName: property);
    }

    #endregion

    #region Application tab

    public bool AlwaysRecenterMap { get => GetB(id: "ckb_AlwaysRecenterMap", fallback: true); set => SetB(id: "ckb_AlwaysRecenterMap", value: value); }
    public bool RetainMapZoom { get => GetB(id: "ckb_RetainMapZoom"); set => SetB(id: "ckb_RetainMapZoom", value: value); }
    public bool ResetMapToZero { get => GetB(id: "ckb_ResetMapToZero"); set => SetB(id: "ckb_ResetMapToZero", value: value); }
    public bool UpdateCheckPreRelease { get => GetB(id: "ckb_UpdateCheckPreRelease"); set => SetB(id: "ckb_UpdateCheckPreRelease", value: value); }
    public bool UseImperial { get => GetB(id: "ckb_UseImperialNotMetric"); set => SetB(id: "ckb_UseImperialNotMetric", value: value); }
    public bool RemoveGeoDataRemovesTimeOffset { get => GetB(id: "ckb_RemoveGeoDataRemovesTimeOffset"); set => SetB(id: "ckb_RemoveGeoDataRemovesTimeOffset", value: value); }
    public bool DoNotDownloadAltitude { get => GetB(id: "ckb_DoNotDownloadAltitude"); set => SetB(id: "ckb_DoNotDownloadAltitude", value: value); }
    public bool PreserveFileModifiedDate { get => GetB(id: "ckb_PreserveFileModifiedDate"); set => SetB(id: "ckb_PreserveFileModifiedDate", value: value); }
    public bool SyncGeoKeywords { get => GetB(id: "ckb_SyncGeoKeywords", fallback: true); set => SetB(id: "ckb_SyncGeoKeywords", value: value); }
    public bool ShowChangelogAfterUpdate { get => GetB(id: "ckb_ShowChangelogAfterUpdate", fallback: true); set => SetB(id: "ckb_ShowChangelogAfterUpdate", value: value); }

    /// <summary>Update checks can be locked off (old Windows); then the box shows unticked and is greyed out.</summary>
    public bool CheckForUpdates
    {
        get => !UpdateCheckPolicy.IsLockedOff && GetB(id: "ckb_CheckForUpdates", fallback: true);
        set => SetB(id: "ckb_CheckForUpdates", value: value);
    }

    public bool CanChangeUpdateCheck => !UpdateCheckPolicy.IsLockedOff;

    /// <summary>Raised when the video box is ticked, so the window can show the "experimental" warning.</summary>
    public event EventHandler VideoTicked;

    public bool EnableVideoFiles
    {
        get => GetB(id: "ckb_EnableVideoFiles");
        set
        {
            SetB(id: "ckb_EnableVideoFiles", value: value);
            RefreshVideoFilter();
            if (value)
            {
                VideoTicked?.Invoke(sender: this, e: EventArgs.Empty);
            }
        }
    }

    public IReadOnlyList<Choice> Themes { get; }

    /// <summary>The theme (replaces the old dark-mode box): applied on OK, no restart.</summary>
    public string ThemeId
    {
        get => _themeId ?? _originalThemeId;
        set => SetProperty(field: ref _themeId, newValue: value);
    }

    internal void SetCurrentTheme(string themeId)
    {
        _originalThemeId = themeId;
        _themeId = null;
        OnPropertyChanged(propertyName: nameof(ThemeId));
    }

    public IReadOnlyList<Choice> TextSizes { get; }

    /// <summary>The text size (Small, Medium, Large): applied on OK, no restart.</summary>
    public string TextSizeId
    {
        get => _textSizeId ?? _originalTextSizeId;
        set => SetProperty(field: ref _textSizeId, newValue: value);
    }

    internal void SetCurrentTextSize(string textSizeId)
    {
        _originalTextSizeId = textSizeId;
        _textSizeId = null;
        OnPropertyChanged(propertyName: nameof(TextSizeId));
    }

    public IReadOnlyList<Choice> Languages { get; }

    /// <summary>The ISO code of the app language (not the native name, which can be shared by two languages).</summary>
    public string LanguageCode
    {
        get
        {
            string saved = GetS(id: "cbx_Language");
            string code = (string.IsNullOrEmpty(value: saved) ? HelperVariables.AppLanguage ?? HelperVariables.DefaultEnglishString : saved).ToLowerInvariant();
            code = code.Length >= 2 ? code.Substring(startIndex: 0, length: 2) : code;
            return Languages.Any(predicate: l => l.Value == code) ? code : "en";
        }
        set => SetS(id: "cbx_Language", value: value);
    }

    public bool StartupUsesFolder
    {
        get => GetB(id: "rbt_SetStartup_Folder");
        set
        {
            _snapshot.SetBool(tab: App, id: "rbt_SetStartup_Folder", value: value);
            _snapshot.SetBool(tab: App, id: "rbt_UseLastUsedFolder", value: !value);
            OnPropertyChanged();
            OnPropertyChanged(propertyName: nameof(StartupUsesLastFolder));
        }
    }

    public bool StartupUsesLastFolder
    {
        get => !StartupUsesFolder;
        set => StartupUsesFolder = !value;
    }

    public string StartupFolder { get => GetS(id: "tbx_Startup_Folder"); set => SetS(id: "tbx_Startup_Folder", value: value); }

    /// <summary>"Normal", "DarkInverse" or "DarkPale": stored as three booleans, as before.</summary>
    public string MapColourMode
    {
        get => GetB(id: "rbt_MapColourModeDarkPale") ? "DarkPale" : GetB(id: "rbt_MapColourModeDarkInverse") ? "DarkInverse" : "Normal";
        set
        {
            foreach (string mode in new[] { "Normal", "DarkInverse", "DarkPale" })
            {
                _snapshot.SetBool(tab: App, id: $"rbt_MapColourMode{mode}", value: mode == value);
            }

            OnPropertyChanged();
            OnPropertyChanged(propertyName: nameof(MapColourNormal));
            OnPropertyChanged(propertyName: nameof(MapColourDarkInverse));
            OnPropertyChanged(propertyName: nameof(MapColourDarkPale));
        }
    }

    public bool MapColourNormal { get => MapColourMode == "Normal"; set { if (value) { MapColourMode = "Normal"; } } }
    public bool MapColourDarkInverse { get => MapColourMode == "DarkInverse"; set { if (value) { MapColourMode = "DarkInverse"; } } }
    public bool MapColourDarkPale { get => MapColourMode == "DarkPale"; set { if (value) { MapColourMode = "DarkPale"; } } }

    public string FfmpegPath
    {
        get => GetS(id: "tbx_FfmpegPath");
        set
        {
            SetS(id: "tbx_FfmpegPath", value: value);
            OnPropertyChanged(propertyName: nameof(FfmpegPathIsBad));
        }
    }

    /// <summary>A path that is set but does not lead to ffmpeg is shown in red.</summary>
    public bool FfmpegPathIsBad => !string.IsNullOrWhiteSpace(value: FfmpegPath) && VideoFrameProvider.ResolveFfmpegPath(configured: FfmpegPath) == null;

    #endregion

    #region GeoNames tab

    public string GeoNamesUserName { get => GetS(id: "tbx_GeoNames_UserName"); set => SetS(id: "tbx_GeoNames_UserName", value: value); }
    public string GeoNamesPassword { get => GetS(id: "tbx_GeoNames_Pwd"); set => SetS(id: "tbx_GeoNames_Pwd", value: value); }

    // not persisted: the two are masked until asked for, each time the dialog opens
    private bool _showUserName;
    private bool _showPassword;

    public bool ShowUserName
    {
        get => _showUserName;
        set
        {
            if (SetProperty(field: ref _showUserName, newValue: value))
            {
                OnPropertyChanged(propertyName: nameof(UserNameMask));
            }
        }
    }

    public bool ShowPassword
    {
        get => _showPassword;
        set
        {
            if (SetProperty(field: ref _showPassword, newValue: value))
            {
                OnPropertyChanged(propertyName: nameof(PasswordMask));
            }
        }
    }

    public char UserNameMask => _showUserName ? '\0' : '●';
    public char PasswordMask => _showPassword ? '\0' : '●';

    public bool PopulatedPlacesOnly { get => GetB(id: "ckb_PopulatedPlacesOnly"); set => SetB(id: "ckb_PopulatedPlacesOnly", value: value); }

    public IReadOnlyList<Choice> ApiLanguages { get; }

    public bool UseLocalApiLanguage
    {
        get => GetB(id: "rbt_UseGeoNamesLocalLanguage", fallback: true);
        set
        {
            _snapshot.SetBool(tab: App, id: "rbt_UseGeoNamesLocalLanguage", value: value);
            _snapshot.SetBool(tab: App, id: "rbt_TryUseGeoNamesLanguage", value: !value);
            OnPropertyChanged();
            OnPropertyChanged(propertyName: nameof(TryApiLanguage));
            OnPropertyChanged(propertyName: nameof(ApiLanguageEnabled));
        }
    }

    public bool TryApiLanguage
    {
        get => !UseLocalApiLanguage;
        set => UseLocalApiLanguage = !value;
    }

    /// <summary>The language drop-down is only available while "try this language" is chosen (computed from the value).</summary>
    public bool ApiLanguageEnabled => TryApiLanguage;

    public string ApiLanguageCode
    {
        get
        {
            string code = GetS(id: "cbx_TryUseGeoNamesLanguage");
            return ApiLanguages.Any(predicate: l => l.Value == code) ? code : "en";
        }
        set => SetS(id: "cbx_TryUseGeoNamesLanguage", value: value);
    }

    public bool ReplaceBlankToponyms
    {
        get => GetB(id: "ckb_ReplaceBlankToponyms");
        set
        {
            SetB(id: "ckb_ReplaceBlankToponyms", value: value);
            OnPropertyChanged(propertyName: nameof(ReplaceBlankTextEnabled));
        }
    }

    public bool ReplaceBlankTextEnabled => ReplaceBlankToponyms;

    public string ReplaceBlankToponymsText { get => GetS(id: "tbx_ReplaceBlankToponyms"); set => SetS(id: "tbx_ReplaceBlankToponyms", value: value); }

    public decimal ChoiceRadius
    {
        get => _snapshot.GetInt(tab: App, id: "nud_ChoiceRadius", fallback: 10);
        set
        {
            _snapshot.SetInt(tab: App, id: "nud_ChoiceRadius", value: (int)Math.Clamp(value: value, min: 1, max: 100));
            OnPropertyChanged();
            OnPropertyChanged(propertyName: nameof(RadiusInMiles));
        }
    }

    /// <summary>The radius in miles, beside the box (shown in the user's culture; stored invariantly).</summary>
    public string RadiusInMiles => $"= {(double)ChoiceRadius * 0.621371:0.#} {Captions.GetValueOrDefault(key: "Generic_Miles", defaultValue: "mi")}";

    public decimal ChoiceOfferCount
    {
        get => _snapshot.GetInt(tab: App, id: "nud_ChoiceOfferCount", fallback: 1);
        set
        {
            _snapshot.SetInt(tab: App, id: "nud_ChoiceOfferCount", value: (int)Math.Clamp(value: value, min: 1, max: 10));
            OnPropertyChanged();
        }
    }

    #endregion

    #region File options tab

    public IReadOnlyList<string> Extensions { get; }

    /// <summary>The extensions shown: video ones only while video files are enabled (in this dialog's copy of the setting).</summary>
    public ObservableCollection<string> VisibleExtensions { get; } = [];

    private void RefreshVideoFilter()
    {
        VisibleExtensions.Clear();
        foreach (string entry in Extensions)
        {
            if (EnableVideoFiles || !SupportedFileExtensions.IsVideoFile(fileNameOrExtension: ExtensionName(entry: entry)))
            {
                VisibleExtensions.Add(item: entry);
            }
        }
    }

    private static string ExtensionName(string entry) => entry?.Split('\t')[0];

    private static string GroupOf(string entry) => entry?.Split('\t').Last();

    /// <summary>The selected "ext&lt;tab&gt;group" entry.</summary>
    public string SelectedExtensionEntry
    {
        get => VisibleExtensions.FirstOrDefault(predicate: e => ExtensionName(entry: e) == _selectedExtension);
        set
        {
            if (value != null && ExtensionName(entry: value) != _selectedExtension)
            {
                _selectedExtension = ExtensionName(entry: value);
                OnPropertyChanged();
                foreach (string name in new[] { nameof(ProcessOriginalFile), nameof(ResetFileDateToCreated), nameof(AddXmpSidecar), nameof(OverwriteOriginal), nameof(ResetFileDateEnabled) })
                {
                    OnPropertyChanged(propertyName: name);
                }
            }
        }
    }

    private bool FileOption(string control)
    {
        string entry = Extensions.FirstOrDefault(predicate: e => ExtensionName(entry: e) == _selectedExtension);
        return _snapshot.GetBool(tab: Files, id: $"{_selectedExtension}_{control}",
                                 fallback: SettingsSnapshot.FileOptionDefault(controlName: control, extension: _selectedExtension, group: GroupOf(entry: entry)));
    }

    private void SetFileOption(string control, bool value, string property)
    {
        _snapshot.SetBool(tab: Files, id: $"{_selectedExtension}_{control}", value: value);
        OnPropertyChanged(propertyName: property);
        if (control == "ckb_ProcessOriginalFile")
        {
            OnPropertyChanged(propertyName: nameof(ResetFileDateEnabled));
        }
    }

    public bool ProcessOriginalFile { get => FileOption(control: "ckb_ProcessOriginalFile"); set => SetFileOption(control: "ckb_ProcessOriginalFile", value: value, property: nameof(ProcessOriginalFile)); }
    public bool ResetFileDateToCreated { get => FileOption(control: "ckb_ResetFileDateToCreated"); set => SetFileOption(control: "ckb_ResetFileDateToCreated", value: value, property: nameof(ResetFileDateToCreated)); }
    public bool AddXmpSidecar { get => FileOption(control: "ckb_AddXMPSideCar"); set => SetFileOption(control: "ckb_AddXMPSideCar", value: value, property: nameof(AddXmpSidecar)); }
    public bool OverwriteOriginal { get => FileOption(control: "ckb_OverwriteOriginal"); set => SetFileOption(control: "ckb_OverwriteOriginal", value: value, property: nameof(OverwriteOriginal)); }

    /// <summary>"Reset the file date" only makes sense when the original file is processed.</summary>
    public bool ResetFileDateEnabled => ProcessOriginalFile;

    #endregion

    #region Rules tabs

    public ObservableCollection<RuleRowViewModel> RuleRows { get; }

    public ObservableCollection<CityRowViewModel> CityRows { get; } = [];

    internal CityLogicWorkingCopy CityLogic { get; }

    public bool IncludePredeterminedCountries
    {
        get => GetB(id: "ckb_IncludePredeterminedCountries", tab: Rules);
        set
        {
            SetB(id: "ckb_IncludePredeterminedCountries", value: value, tab: Rules);
            OnPropertyChanged(propertyName: nameof(RuleCountries));
        }
    }

    public bool StopProcessingRules { get => GetB(id: "ckb_StopProcessingRules", tab: Rules); set => SetB(id: "ckb_StopProcessingRules", value: value, tab: Rules); }

    // The drop-downs show translated words, but the stored values stay the fixed English ones the rules code compares with.
    private static string Word(string key,
                               string fallback) =>
        EditFieldViewModel.LocalisedOr(controlName: key, type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: fallback);

    private static string ConditionText(string value) => value switch
    {
        "Is" => Word(key: "Generic_Is", fallback: "Is"),
        "Contains" => Word(key: "Generic_Contains", fallback: "Contains"),
        "StartsWith" => Word(key: "lbl_ConditionStartsWith", fallback: "Starts with"),
        "EndsWith" => Word(key: "lbl_ConditionEndsWith", fallback: "Ends with"),
        _ => value
    };

    private static string TargetText(string value) => value switch
    {
        "State" => Word(key: "Generic_State", fallback: "State"),
        "City" => Word(key: "Generic_City", fallback: "City"),
        "Sublocation" => Word(key: "Generic_Sublocation", fallback: "Sublocation"),
        _ => value
    };

    private static string OutcomeText(string value) => value switch
    {
        "Null (empty)" => Word(key: "lbl_OutcomeNullEmpty", fallback: "Nothing (empty)"),
        "Custom" => Word(key: "lbl_OutcomeCustom", fallback: "Custom text"),
        _ => value
    };

    private static string AllocationText(string value) => value == "Undefined" ? Word(key: "lbl_AllocationUndefined", fallback: "Undefined") : value;

    public IReadOnlyList<string> DataPointNames { get; } = CustomRulesMetadata.CustomRulesDataSources(isOutcome: false);
    public IReadOnlyList<Choice> Conditions { get; } = CustomRulesMetadata.CustomRulesDataConditions().Select(selector: v => new Choice(Value: v, Text: ConditionText(value: v))).ToList();
    public IReadOnlyList<Choice> Targets { get; } = CustomRulesMetadata.CustomRulesDataTargets().Select(selector: t => new Choice(Value: t.ToString(), Text: TargetText(value: t.ToString()))).ToList();
    public IReadOnlyList<Choice> Outcomes { get; } = CustomRulesMetadata.CustomRulesDataSources(isOutcome: true).Select(selector: v => new Choice(Value: v, Text: OutcomeText(value: v))).ToList();
    public IReadOnlyList<Choice> Allocations { get; } = CustomRulesMetadata.CustomCityLogicDataSources().Select(selector: v => new Choice(Value: v, Text: AllocationText(value: v))).ToList();

    private static string CountryName(string code)
    {
        return LanguageTZ.DataReadDTCountryCodesNames(queryWhat: LanguageMappingQueryOrReturnWhat.ISO_3166_1A3, inputVal: code, returnWhat: LanguageMappingQueryOrReturnWhat.Country);
    }

    /// <summary>The countries the rule grid offers: those without a fixed city level, or all of them if asked.</summary>
    public IReadOnlyList<Choice> RuleCountries =>
        CustomRulesWorkingCopy.CountryChoices(allCountryCodes: Countries.GetCountryCodes(),
                                              undefinedCityLogic: CityLogic.Rows.Where(predicate: r => r.Allocation == "Undefined").Select(selector: r => r.CountryCode),
                                              includePredetermined: IncludePredeterminedCountries)
                              .Union(second: RuleRows.Select(selector: r => r.CountryCode).Where(predicate: c => !string.IsNullOrEmpty(value: c)))
                              .Select(selector: c => new Choice(Value: c, Text: $"{CountryName(code: c)} ({c})"))
                              .OrderBy(keySelector: c => c.Text, comparer: StringComparer.CurrentCultureIgnoreCase)
                              .ToList();

    private void FillCityRows()
    {
        CityRows.Clear();
        foreach ((string code, string allocation) in CityLogic.Rows)
        {
            CityRows.Add(item: new CityRowViewModel(countryCode: code, countryName: CountryName(code: code), allocation: allocation));
        }
    }

    internal RuleRowViewModel AddRule()
    {
        CustomRuleRow row = new()
        {
            CountryCode = RuleCountries.FirstOrDefault()?.Value ?? "",
            DataPointName = "AdminName1",
            ConditionType = "Is",
            TargetName = "City",
            Outcome = "ToponymName"
        };
        _rules.Rows.Add(item: row);
        RuleRowViewModel vm = new(row: row);
        RuleRows.Add(item: vm);
        return vm;
    }

    internal void DeleteRule(RuleRowViewModel rule)
    {
        if (rule != null && _rules.Rows.Remove(item: rule.Row))
        {
            _ = RuleRows.Remove(item: rule);
        }
    }

    internal void MoveRule(RuleRowViewModel rule,
                           int delta)
    {
        int index = RuleRows.IndexOf(item: rule);
        if (index >= 0 && _rules.Move(index: index, delta: delta))
        {
            RuleRows.Move(oldIndex: index, newIndex: index + delta);
        }
    }

    /// <summary>"Reset to Defaults" on the city assignment: changes this copy only; OK stores it.</summary>
    internal void ResetCityLogic()
    {
        CityLogic.ResetToDefaults(allCountryCodes: Countries.GetCountryCodes());
        FillCityRows();
        OnPropertyChanged(propertyName: nameof(RuleCountries));
    }

    #endregion

    #region OK

    private static Choice LanguageChoice(string code)
    {
        string native = SessionDataTables.DataGetFirstOrDefaultFromDataTable(dataTableIn: HelperVariables.DTLanguageMapping, dataColumnFilter: "languageCode", dataColumnReturn: "languageNative", keyEqualsWhat: code);
        string english = SessionDataTables.DataGetFirstOrDefaultFromDataTable(dataTableIn: HelperVariables.DTLanguageMapping, dataColumnFilter: "languageCode", dataColumnReturn: "languageEnglish", keyEqualsWhat: code);
        return new Choice(Value: code, Text: $"{native} [{english}]");
    }

    /// <summary>What went wrong and where, if the dialog cannot be accepted.</summary>
    internal sealed record Refusal(string Message, RuleRowViewModel Row);

    /// <summary>Checks the rules; null if everything is fine.</summary>
    internal Refusal Validate()
    {
        for (int i = 0; i < _rules.Rows.Count; i++)
        {
            RuleProblem problem = CustomRulesWorkingCopy.Check(row: _rules.Rows[index: i]);
            if (problem is RuleProblem.ColumnEmpty or RuleProblem.UnknownValue)
            {
                return new Refusal(Message: Msg(key: "mbx_FrmSettings_dgv_CustomRules_ColumnCannotBeEmpty"), Row: RuleRows[index: i]);
            }

            if (problem == RuleProblem.CustomOutcomeEmpty)
            {
                return new Refusal(Message: Msg(key: "mbx_FrmSettings_dgv_CustomRules_CustomOutcomeCannotBeEmpty"), Row: RuleRows[index: i]);
            }
        }

        return null;
    }

    private static string Msg(string key) => HelperControlAndMessageBoxHandling.ReturnControlText(controlName: key, fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox);

    /// <summary>True if the language was changed (the window then re-translates itself).</summary>
    internal bool LanguageChanged { get; private set; }

    /// <summary>True if the units were changed, which needs a restart to take effect.</summary>
    internal bool NeedsRestart => _snapshot.IsChangedValue(tab: App, id: "ckb_UseImperialNotMetric");

    /// <summary>True if anything differs from when the dialog opened.</summary>
    internal bool IsChanged => _snapshot.IsChanged || ThemeId != _originalThemeId || TextSizeId != _originalTextSizeId || RulesChanged();

    private bool RulesChanged()
    {
        List<ToponomyRule> before = ToponomyRules.FromTable(table: HelperVariables.DtCustomRules);
        List<ToponomyRule> now = _rules.Rows.Select(selector: r => r.ToRule()).ToList();
        if (!before.SequenceEqual(second: now))
        {
            return true;
        }

        Dictionary<string, string> was = HelperVariables.DtCustomCityLogic.Rows.Cast<DataRow>()
                                                        .ToDictionary(keySelector: r => $"{r[columnName: "CountryCode"]}",
                                                                      elementSelector: r => $"{r[columnName: "TargetPointNameCustomCityLogic"]}");
        return CityRows.Count != was.Count ||
               CityRows.Any(predicate: r => !was.TryGetValue(key: r.CountryCode, value: out string a) || a != r.Allocation);
    }

    /// <summary>
    ///     Writes everything: the changed settings, then the rules, then the same refreshes the old dialog did (the
    ///     settings variables, language, toponomy options, the allocation lists). Call after <see cref="Validate" />.
    /// </summary>
    internal void Apply(ThemeService themeService)
    {
        // the city allocation rows were edited through the row view models
        for (int i = 0; i < CityRows.Count; i++)
        {
            CityLogic.Set(index: i, allocation: CityRows[index: i].Allocation);
        }

        LanguageChanged = LanguageCode != _originalLanguage;

        List<Model.AppSettingContainer> changed = _snapshot.ChangedRows();
        if (changed.Count > 0)
        {
            ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite: changed);
        }

        _rules.Commit();
        CityLogic.Commit();

        if (LanguageChanged)
        {
            _ = AppStartup.AppStartupReadAppLanguage();
        }

        _ = AppStartup.AppStartupReadAPILanguage();
        _ = AppStartup.AppStartupApplyDefaults(settingTabPage: App, actuallyRunningAtStartup: false);
        AppStartup.AppStartupGetOverwriteBlankToponomy();
        AppStartup.AppStartupGetToponomyRadiusAndMaxRows();
        HelperVariables.UserSettingUseLastUsedFolderAsStartup = !StartupUsesFolder;

        if (ThemeId != _originalThemeId)
        {
            themeService.Apply(themeId: ThemeId);
        }

        if (TextSizeId != _originalTextSizeId)
        {
            TextSizeService.Instance?.Apply(id: TextSizeId);
        }
    }

    #endregion
}
