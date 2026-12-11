using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GeoTagNinja.ViewModels;

/// <summary>Which of the two tabs of the Import/Export GPX dialog is shown.</summary>
public enum GpxDialogTab
{
    Import,
    Export
}

/// <summary>What the Import/Export GPX dialog asks for when it is closed with OK; the main window carries it out.</summary>
/// <param name="Export">True for "save the selected photos as a track file", false for "tag photos from a track".</param>
internal sealed record GpxDialogRequest(bool Export,
                                        string TrackFileLocationType,
                                        string TrackFileLocationVal,
                                        string CompareAgainst,
                                        string TimeZoneOffset,
                                        int MaxInterpolationSeconds,
                                        int MaxExtrapolationSeconds,
                                        bool DoNotReverseGeocode,
                                        bool LoadTrackOntoMap,
                                        bool OverlaySelectedDatesOnly,
                                        int TimeShiftSeconds,
                                        string SaveTrackTo,
                                        bool IncludeAltitude,
                                        string TimeStampType);

/// <summary>
///     View model of the Import/Export GPX dialog (the WinForms <c>FrmImportExportGpx</c>): where the track comes from, how
///     its clock relates to the camera's, and what to do with it; and, on the other tab, where to write a track made from the
///     selected photos. The last time shift, zone and "compare against" choice are remembered for the session (as in
///     WinForms); the source, limits and zone can be saved as defaults in the settings database.
/// </summary>
public sealed partial class GpxImportExportViewModel : ObservableObject
{
    private const string SettingsTab = "tpg_ImportExport_Import";

    // Remembered between openings of the dialog within a session.
    private static int _lastShiftSecond;
    private static int _lastShiftMinute;
    private static int _lastShiftHour;
    private static int _lastShiftDay;
    private static string _lastTimeZoneChoice;
    private static string _lastCompareAgainstChoice;

    private readonly string _currentFolder;

    /// <summary>False in collection mode, where the list has no folder to import from (the radio is disabled, as in WinForms).</summary>
    public bool HasCurrentFolder => _currentFolder != null;

    /// <param name="currentFolder">The folder the file list shows, for "import from the current folder".</param>
    internal GpxImportExportViewModel(string currentFolder)
    {
        _currentFolder = currentFolder;
        TimeZones = Helpers.Localisation.TimeZones.GetTimeZones().Where(predicate: zone => zone.Length > 0).ToList();
        TimeAgainstChoices = Enum.GetNames(enumType: typeof(ImportTimeAgainst));
        TimeStampTypeChoices = Enum.GetNames(enumType: typeof(ExportFileFMTTimeBasis));
        SelectedTimeAgainst = !string.IsNullOrWhiteSpace(value: _lastCompareAgainstChoice) ? _lastCompareAgainstChoice : TimeAgainstChoices[0];
        SelectedTimeStampType = TimeStampTypeChoices[0];
        SelectedTimeZone = DefaultTimeZoneEntry(entries: TimeZones);

        MaxInterpolationSeconds = HelperVariables.UserSettingImportGPXMaxInterpolation;
        MaxExtrapolationSeconds = HelperVariables.UserSettingImportGPXMaxExtrapolation;
        UseDst = HelperVariables.UserSettingImportGPXUseDST;
        UseTimeZone = HelperVariables.UserSettingImportGPXUseParticularTimeZone;
        if (UseTimeZone && !string.IsNullOrWhiteSpace(value: HelperVariables.UserSettingImportGPXTimeZoneToUse))
        {
            SelectedTimeZone = TimeZones.FirstOrDefault(predicate: zone => zone == HelperVariables.UserSettingImportGPXTimeZoneToUse) ?? SelectedTimeZone;
        }

        if (!string.IsNullOrWhiteSpace(value: _lastTimeZoneChoice))
        {
            UseTimeZone = true;
            SelectedTimeZone = TimeZones.FirstOrDefault(predicate: zone => zone == _lastTimeZoneChoice) ?? SelectedTimeZone;
        }

        switch (HelperVariables.UserSettingImportGPXImportSource)
        {
            case "rbt_importFromCurrentFolder" when HasCurrentFolder:
                IsCurrentFolder = true;
                break;
            case "rbt_importFromAnotherFolder":
                IsAnotherFolder = true;
                AnotherFolderPath = StoredPath(settingId: "lbl_importFromAnotherFolder");
                break;
            default:
                IsOneFile = true;
                OneFilePath = StoredPath(settingId: "lbl_importOneFile");
                break;
        }

        // The other source's stored path is still offered when the user switches to it.
        OneFilePath ??= StoredPath(settingId: "lbl_importOneFile");
        AnotherFolderPath ??= StoredPath(settingId: "lbl_importFromAnotherFolder");
    }

    // ---------------------------------------------------------------- import: source

    [ObservableProperty]
    private bool _isOneFile;

    [ObservableProperty]
    private bool _isCurrentFolder;

    [ObservableProperty]
    private bool _isAnotherFolder;

    [ObservableProperty]
    private string _oneFilePath;

    [ObservableProperty]
    private string _anotherFolderPath;

    // ---------------------------------------------------------------- import: time

    public IReadOnlyList<string> TimeAgainstChoices { get; }

    [ObservableProperty]
    private string _selectedTimeAgainst;

    [ObservableProperty]
    private decimal? _maxInterpolationSeconds;

    [ObservableProperty]
    private decimal? _maxExtrapolationSeconds;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraTimeText))]
    private decimal? _shiftDays = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraTimeText))]
    private decimal? _shiftHours = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraTimeText))]
    private decimal? _shiftMinutes = 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CameraTimeText))]
    private decimal? _shiftSeconds = 0;

    /// <summary>The zone entries, as <see cref="Helpers.Localisation.TimeZones.GetTimeZones" /> words them.</summary>
    public IReadOnlyList<string> TimeZones { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeZoneOffset))]
    private bool _useTimeZone;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeZoneOffset))]
    private bool _useDst;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeZoneOffset))]
    private string _selectedTimeZone;

    /// <summary>The offset the choice stands for (<c>+01:00</c>), blank while "use a time zone" is off.</summary>
    public string TimeZoneOffset => UseTimeZone
        ? Helpers.Localisation.TimeZones.OffsetFromChoice(choice: SelectedTimeZone, useDaylightSaving: UseDst)
        : string.Empty;

    /// <summary>"Now" on the camera's clock: the computer's time moved by the time shift (updated by the window's timer).</summary>
    public string CameraTimeText => DateTime.Now
                                            .AddDays(value: (double)(ShiftDays ?? 0))
                                            .AddHours(value: (double)(ShiftHours ?? 0))
                                            .AddMinutes(value: (double)(ShiftMinutes ?? 0))
                                            .AddSeconds(value: (double)(ShiftSeconds ?? 0))
                                            .ToString(format: "yyyy MMMM dd HH:mm:ss", provider: CultureInfo.CurrentCulture);

    /// <summary>Called once a second by the window so the clock moves.</summary>
    internal void Tick()
    {
        OnPropertyChanged(propertyName: nameof(CameraTimeText));
    }

    // ---------------------------------------------------------------- import: other settings

    [ObservableProperty]
    private bool _loadTrackOntoMap;

    [ObservableProperty]
    private bool _overlaySelectedDatesOnly;

    [ObservableProperty]
    private bool _doNotQueryApi;

    // ---------------------------------------------------------------- export

    [ObservableProperty]
    private string _saveTrackTo;

    public IReadOnlyList<string> TimeStampTypeChoices { get; }

    [ObservableProperty]
    private string _selectedTimeStampType;

    [ObservableProperty]
    private bool _includeAltitude;

    // ---------------------------------------------------------------- behaviour

    /// <summary>Puts the time shift of the last import back (WinForms "Pull most recent"); false when there is none.</summary>
    internal bool PullMostRecentShift()
    {
        if (_lastShiftSecond == 0 && _lastShiftMinute == 0 && _lastShiftHour == 0 && _lastShiftDay == 0)
        {
            return false;
        }

        ShiftSeconds = _lastShiftSecond;
        ShiftMinutes = _lastShiftMinute;
        ShiftHours = _lastShiftHour;
        ShiftDays = _lastShiftDay;
        return true;
    }

    /// <summary>Builds the import request, remembering the shift, zone and "compare against" for the session; false when the file or folder is not there.</summary>
    internal bool TryBuildImport(out GpxDialogRequest request)
    {
        string type;
        string value;
        if (IsOneFile)
        {
            type = "file";
            value = OneFilePath;
        }
        else
        {
            type = "folder";
            value = IsCurrentFolder ? _currentFolder : AnotherFolderPath;
        }

        request = null;
        bool exists = !string.IsNullOrWhiteSpace(value: value) &&
                      (type == "file" ? File.Exists(path: value) : Directory.Exists(path: value));
        if (!exists)
        {
            return false;
        }

        int shiftSeconds = (int)(ShiftDays ?? 0) * 86400 + (int)(ShiftHours ?? 0) * 3600 + (int)(ShiftMinutes ?? 0) * 60 + (int)(ShiftSeconds ?? 0);
        _lastShiftSecond = (int)(ShiftSeconds ?? 0);
        _lastShiftMinute = (int)(ShiftMinutes ?? 0);
        _lastShiftHour = (int)(ShiftHours ?? 0);
        _lastShiftDay = (int)(ShiftDays ?? 0);
        _lastCompareAgainstChoice = SelectedTimeAgainst;
        _lastTimeZoneChoice = UseTimeZone ? SelectedTimeZone : null;

        request = new GpxDialogRequest(
            Export: false,
            TrackFileLocationType: type,
            TrackFileLocationVal: value,
            CompareAgainst: SelectedTimeAgainst,
            TimeZoneOffset: TimeZoneOffset,
            MaxInterpolationSeconds: (int)(MaxInterpolationSeconds ?? 0),
            MaxExtrapolationSeconds: (int)(MaxExtrapolationSeconds ?? 0),
            DoNotReverseGeocode: DoNotQueryApi,
            LoadTrackOntoMap: LoadTrackOntoMap,
            OverlaySelectedDatesOnly: OverlaySelectedDatesOnly,
            TimeShiftSeconds: shiftSeconds,
            SaveTrackTo: null,
            IncludeAltitude: false,
            TimeStampType: null);
        return true;
    }

    /// <summary>The export request, or false when no file to write was chosen.</summary>
    internal bool TryBuildExport(out GpxDialogRequest request)
    {
        request = null;
        if (string.IsNullOrWhiteSpace(value: SaveTrackTo))
        {
            return false;
        }

        request = new GpxDialogRequest(
            Export: true,
            TrackFileLocationType: null,
            TrackFileLocationVal: null,
            CompareAgainst: null,
            TimeZoneOffset: null,
            MaxInterpolationSeconds: 0,
            MaxExtrapolationSeconds: 0,
            DoNotReverseGeocode: false,
            LoadTrackOntoMap: false,
            OverlaySelectedDatesOnly: false,
            TimeShiftSeconds: 0,
            SaveTrackTo: SaveTrackTo,
            IncludeAltitude: IncludeAltitude,
            TimeStampType: SelectedTimeStampType);
        return true;
    }

    /// <summary>Stores the import source, limits and time zone as defaults (the WinForms "Save Defaults").</summary>
    internal void SaveDefaults()
    {
        const string table = "settings";
        List<AppSettingContainer> toWrite = [];

        void Add(string id,
                 string value)
        {
            toWrite.Add(item: new AppSettingContainer { TableName = table, SettingTabPage = SettingsTab, SettingId = id, SettingValue = value });
        }

        static string Bool(bool value) => value ? "true" : "false";

        Add(id: "rbt_importOneFile", value: Bool(value: IsOneFile));
        Add(id: "rbt_importFromCurrentFolder", value: Bool(value: IsCurrentFolder));
        Add(id: "rbt_importFromAnotherFolder", value: Bool(value: IsAnotherFolder));
        if (IsOneFile && !string.IsNullOrWhiteSpace(value: OneFilePath))
        {
            Add(id: "lbl_importOneFile", value: OneFilePath);
        }

        if (IsAnotherFolder && !string.IsNullOrWhiteSpace(value: AnotherFolderPath))
        {
            Add(id: "lbl_importFromAnotherFolder", value: AnotherFolderPath);
        }

        Add(id: "nud_GeoMaxIntSecs", value: ((int)(MaxInterpolationSeconds ?? 0)).ToString(provider: CultureInfo.InvariantCulture));
        Add(id: "nud_GeoMaxExtSecs", value: ((int)(MaxExtrapolationSeconds ?? 0)).ToString(provider: CultureInfo.InvariantCulture));
        if (UseTimeZone && !string.IsNullOrWhiteSpace(value: SelectedTimeZone))
        {
            Add(id: "cbx_ImportUseTimeZone", value: SelectedTimeZone);
        }

        Add(id: "ckb_UseTimeZone", value: Bool(value: UseTimeZone));
        Add(id: "ckb_UseDST", value: Bool(value: UseDst));
        ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite: toWrite);
    }

    /// <summary>A stored path, or null when none (or a leftover copy of the old on-screen prompt) was saved.</summary>
    private static string StoredPath(string settingId)
    {
        string stored = ApplicationSettings.DataReadSQLiteSettings(
            dataTable: HelperVariables.DtHelperDataApplicationSettings,
            settingTabPage: SettingsTab,
            settingId: settingId,
            returnBlankIfNull: true);
        if (string.IsNullOrWhiteSpace(value: stored) || stored.StartsWith(value: "<--", comparisonType: StringComparison.Ordinal))
        {
            return null;
        }

        return stored;
    }

    /// <summary>The zone entry for the computer's own time zone: the one naming it, else the one with its base offset, else the first.</summary>
    private static string DefaultTimeZoneEntry(IReadOnlyList<string> entries)
    {
        string local;
        try
        {
            local = TimeZoneConverter.TZConvert.WindowsToIana(windowsTimeZoneId: TimeZoneInfo.Local.Id);
        }
        catch
        {
            local = "Europe/London";
        }

        string byName = entries.FirstOrDefault(predicate: entry => entry.Contains(value: local));
        if (byName != null)
        {
            return byName;
        }

        TimeSpan offset = TimeZoneInfo.Local.BaseUtcOffset;
        string wanted = $"({(offset < TimeSpan.Zero ? '-' : '+')}{offset.Duration():hh\\:mm}";
        return entries.FirstOrDefault(predicate: entry => entry.StartsWith(value: wanted, comparisonType: StringComparison.Ordinal)) ?? entries.FirstOrDefault();
    }
}
