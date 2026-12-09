using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Model;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.IO;
using static System.Environment;

#pragma warning disable CS0649 // Field is never assigned to, and will always have its default value

namespace GeoTagNinja.Helpers;

internal static class HelperVariables
{
    /// <summary>
    ///     The UI language code (for example "en", "de"). Held here, not on the main form, so Core can read it.
    ///     Null until the start-up read of the language setting has run.
    /// </summary>
    internal static string AppLanguage { get; set; }

    /// <summary>
    ///     The language mapping table (see <see cref="SessionDataTables" />), read once per session.
    /// </summary>
    internal static DataTable DTLanguageMapping { get; set; }

    /// <summary>
    ///     The user's favourites, loaded from the settings database.
    /// </summary>
    internal static HashSet<Favourite> Favourites { get; set; } = [];

    /// <summary>
    ///     The default order of the file-list columns (name without prefix, to order id).
    /// </summary>
    internal static Dictionary<string, int> ColumnOrderDefaults { get; } = [];

    /// <summary>
    ///     The folder currently open in the file list.
    /// </summary>
    internal static string FolderName { get; set; }

    /// <summary>
    ///     Used to check whether files need re-parsing for toponomy data.
    /// </summary>
    internal static DataTable DTToponomySessionData { get; set; }

    /// <summary>
    ///     True while the file list shows the open folder and all its sub-folders as one flat list.
    /// </summary>
    internal static bool FlatMode { get; set; }

    /// <summary>
    ///     The list entry that stands for the folder above the open one.
    /// </summary>
    internal const string ParentFolder = "..";

    /// <summary>
    ///     The collection (.txt) file the app was started with, when it was started in collection mode.
    /// </summary>
    internal static string CollectionFileLocation { get; set; }

    /// <summary>
    ///     The elements of the currently opened directory.
    /// </summary>
    public static DirectoryElementCollection DirectoryElements { get; } = [];

    internal const int exifOrientationID = 0x112; //274
    internal const double MetreToFeet = 3.28084;
    internal const string DoubleQuoteStr = "\"";

    /// <summary>
    ///     Every column has this prefix for its name when it is created.
    /// </summary>
    public const string COL_NAME_PREFIX = "clh_";

    internal const string ControlItemNameNotGeneric = "Not Generic";
    internal const string ResourceNameForGenericControlItems = "Generic_Strings";

    #region User Defined (via Reflection)

    #region strings

    internal static string UserSettingArcGisApiKey;
    internal static string UserSettingGeoNamesUserName;
    internal static string UserSettingGeoNamesPwd;
    internal static string UserSettingMapColourMode; // DarkInverse or DarkPale (could be Normal too but not relevant)
    internal static string UserSettingImportGPXImportSource;
    internal static string UserSettingImportGPXTimeZoneToUse;

    #endregion

    #region bools

    /// <summary>
    /// Whether to use Zero values where coords are missing
    /// </summary>
    internal static bool UserSettingResetMapToZeroOnMissingValue;

    /// <summary>
    /// Whether to use dark mode
    /// </summary>
    internal static bool UserSettingUseDarkMode;

    /// <summary>
    /// Whether to check for pre-release GTN versions
    /// </summary>
    internal static bool UserSettingUpdatePreReleaseGTN;

    // ReSharper disable once FieldCanBeMadeReadOnly.Global
    internal static bool UserSettingOnlyShowFCodePPL = false;
    /// <summary>
    /// This relates to the user setting to whether we are in Details mode or Thumbnail mode for the ListView
    /// </summary>
    /// <summary>
    ///     Whether the file list shows as thumbnails (true) or the details list (false). Stored as the setting
    ///     <c>ckb_ShowThumbnails</c>; since the View menu replaced the Settings checkbox it is changed live, without a restart.
    /// </summary>
    internal static bool UserSettingShowThumbnails;

    /// <summary>
    ///     On-screen thumbnail edge in pixels. Stored as the setting <c>nud_ThumbnailSize</c> (0 = not stored yet; the
    ///     view then uses its default).
    /// </summary>
    internal static int UserSettingThumbnailSize;

    // ReSharper disable once FieldCanBeMadeReadOnly.Global
    internal static bool UserSettingUseImperial = false;

    internal static bool UserSettingRetainMapZoom = false;
    internal static bool UserSettingAlwaysRecenterMap = true;

    /// <summary>
    ///     When true, saving a changed (or removed) location also swaps the old place-name keywords and <c>geo:</c>
    ///     keywords of the photo for ones that match (see <c>GeoKeywordSync</c>). On by default.
    /// </summary>
    internal static bool UserSettingSyncGeoKeywords = true;

    /// <summary>
    ///     When true, the first start after an update shows what changed since the build last run (see
    ///     <c>ChangelogNotes</c>). On by default; the notes' own dialog can switch it off.
    /// </summary>
    internal static bool UserSettingShowChangelogAfterUpdate = true;

    /// <summary>
    ///     The user's "Check for updates" choice: on (the default) checks for a newer GeoTagNinja and ExifTool at most
    ///     once a week, off never does. Do not read it directly to decide whether to go online: ask
    ///     <c>UpdateCheckPolicy.IsEnabled</c>, which also applies the (not yet armed) Windows 7 override.
    /// </summary>
    internal static bool UserSettingCheckForUpdates = true;

    internal static bool UserSettingDoNotDownloadAltitude = false;

    /// <summary>
    ///     When true, saving to a file keeps the file's existing modification date (ExifTool's <c>-P</c>) instead of
    ///     stamping it with the time of the save. Off by default.
    /// </summary>
    internal static bool UserSettingPreserveFileModifiedDate = false;

    /// <summary>
    ///     Whether video files (MP4, MOV, ...) are listed. Experimental and read-only for now, so off unless the user asks.
    /// </summary>
    internal static bool UserSettingEnableVideoFiles = false;

    /// <summary>
    ///     Where ffmpeg is (the file, or the folder holding it), so video files can get a preview picture. Blank, or not a
    ///     working ffmpeg, means the platform's own thumbnail is used instead (see <see cref="Exif.VideoFrameProvider" />).
    /// </summary>
    internal static string UserSettingFfmpegPath = "";

    internal static bool UserSettingImportGPXUseParticularTimeZone;
    internal static bool UserSettingImportGPXUseDST;

    internal static bool UserSettingUseLastUsedFolderAsStartup;

    #endregion

    #region integers

    internal static int UserSettingImportGPXMaxInterpolation;
    internal static int UserSettingImportGPXMaxExtrapolation;

    #endregion

    #endregion

    internal static bool ApplicationIsClosing = false;
    internal static bool OperationChangeFolderIsOkay;
    internal static bool OperationAPIReturnedOKResponse = true;

    internal static bool OperationNowSelectingAllItems = false;

    //internal static string _sErrorMsg = "";
    internal static string _sOutputAndErrorMsg = "";
    internal static string HTMLAddMarker;
    internal static string HTMLCreatePoints;
    internal static string HTMLDefaultLayer = "lyr_streets_osm";
    internal static HashSet<(string strLat, string strLng)> HsMapMarkers = [];
    internal static List<(string strLat, string strLng)> LstTrackPath = [];
    internal static double? MinLat;
    internal static double? MinLng;
    internal static double? MaxLat;
    internal static double? MaxLng;
    internal static double? LastLat;
    internal static double? LastLng;
    internal static decimal CurrentExifToolVersionLocal;
    internal static decimal CurrentExifToolVersionCloud;
    internal static bool ToponomyReplace = false;
    internal static string ToponomyReplaceWithWhat = null;
    internal static string ToponyMaxRowsChoiceOfferCount = "1";
    internal static string ToponomyRadiusValue = "10";

    // this is needed bcs it can happen that a file has altitude, the api returns -32k and then we'd end up with something worse than what it was originally.
    internal static string? CurrentAltitudeAsString;

    internal static readonly string DefaultEnglishString = "en";
    internal static string APILanguageToUse;
    internal static DataTable DtCustomRules = new();
    internal static DataTable DtCustomCityLogic = new();

    internal static DataTable DtHelperDataApplicationSettingsPreQueue = new();
    internal static DataTable DtHelperDataApplicationSettings = new();
    internal static DataTable DtHelperDataApplicationLayout = new();

    internal static readonly string ResourcesFolderPath = GetResourcesFolderString();
    internal static readonly string UserDataFolderPath = GetRoamingFolderString();

    internal static readonly string SettingsDatabaseFilePath =
        GetSettingsDatabaseFilePath();

    internal static DataTable DtIsoCountryCodeMapping;
    internal static List<string> LstCityNameIsAdminName1 = [];
    internal static List<string> LstCityNameIsAdminName2 = [];
    internal static List<string> LstCityNameIsAdminName3 = [];
    internal static List<string> LstCityNameIsAdminName4 = [];
    internal static List<string> LstCityNameIsUndefined = [];

    internal static string ExifToolExeZippedPathRoamingTemp = string.Empty;

    internal static readonly string ExifToolExePathRoamingPerm =
        GetExifToolExePathRoamingPerm();

    private static readonly string ExifToolExePathSupplied = Path.Combine(
        path1: ResourcesFolderPath,
        path2: "exiftool.exe");

    internal static readonly string ExifToolExePathToUse = GetExifToolExePathToUse();

    internal static string UOMAbbreviated = "";
    // ConcurrentDictionary: populated/read from multiple threads at once during the parallelized folder-scan checksum pass.
    internal static ConcurrentDictionary<string, string> FileChecksumDictionary = [];

    internal static HashSet<string> errorsAlreadyShownHashSet = [];

    // this is a bug where, upon closing the app the "do you want to write the queue?" question comes up twice but i can't seem to track it properly so this is to avoid that happening.
    internal static bool AppIsClosingAndWriteFileQuestionHasBeenAsked = false;

    /// <summary>
    ///     Pulls (and creates if necessary) the Roaming/Users subfolder for the app.
    /// </summary>
    /// <returns>Path name of the Roaming/Users subfolder</returns>
    private static string GetRoamingFolderString()
    {
        // GEOTAGNINJA_DATA_DIR points the app at another settings/user-data folder (for testing against a scratch
        // database, or a portable set-up); normally the roaming profile's GeoTagNinja folder.
        string overridePath = Environment.GetEnvironmentVariable(variable: "GEOTAGNINJA_DATA_DIR");
        string userDataFolderPath = string.IsNullOrWhiteSpace(value: overridePath)
            ? Path.Combine(
                path1: GetFolderPath(folder: SpecialFolder.ApplicationData),
                path2: "GeoTagNinja")
            : overridePath;

        if (!Directory.Exists(path: userDataFolderPath))
        {
            _ = Directory.CreateDirectory(path: userDataFolderPath);
        }

        return userDataFolderPath;
    }

    /// <summary>
    ///     Gets the app's resources folder location.
    /// </summary>
    /// <returns>The app's resources folder location.</returns>
    private static string GetResourcesFolderString()
    {
        return
            Path.Combine(path1: AppDomain.CurrentDomain.BaseDirectory,
                path2: "Resources");
    }

    /// <summary>
    ///     Gets the SQLite file location containing the database info.
    /// </summary>
    /// <returns>The SQLite file location containing the database info</returns>
    private static string GetSettingsDatabaseFilePath()
    {
        return Path.Combine(
            path1: UserDataFolderPath, path2: "database.sqlite");
    }

    /// <summary>
    ///     Path name of the "normal" exiftool - file doesn't have to exist as such.
    /// </summary>
    /// <returns>Path name of the normal exiftool</returns>
    private static string GetExifToolExePathRoamingPerm()
    {
        return Path.Combine(
            path1: UserDataFolderPath,
            path2:
            "exiftool.exe");
    }

    /// <summary>
    ///     Establish what exiftool to use.
    /// </summary>
    /// <returns></returns>
    private static string GetExifToolExePathToUse()
    {
        // The app ships an ExifTool 13.x zip (13.x can open paths over 260 characters; the single-file 12.x cannot).
        // Unpack it into Roaming unless something at least as new is already there (e.g. from the online update).
        ExifToolInstaller.EnsureBundledVersionInstalled(
            resourcesFolder: ResourcesFolderPath,
            userDataFolder: UserDataFolderPath,
            installedExePath: ExifToolExePathRoamingPerm);

        if (File.Exists(
                path: ExifToolExePathRoamingPerm))
        {
            EnsureExifToolConfigFileHasBeenCopied();
            return ExifToolExePathRoamingPerm;
        }

        return ExifToolExePathSupplied;
    }

    /// <summary>
    ///     Copies the supplied exiftool config file to Roaming if 1) it doesn't exist or 2) exists but there's been an update
    ///     to the supplied one.
    /// </summary>
    private static void EnsureExifToolConfigFileHasBeenCopied()
    {
        string configFileName = ".ExifTool_config";

        FileInfo sourceConfigFileFi =
            new(fileName: Path.Combine(path1: ResourcesFolderPath,
                path2: configFileName));

        FileInfo destConfigFileFi =
            new(fileName: Path.Combine(path1: UserDataFolderPath,
                path2: sourceConfigFileFi.Name));
        if (destConfigFileFi.Exists)
        {
            if (sourceConfigFileFi.LastWriteTime > destConfigFileFi.LastWriteTime)
            {
                _ = sourceConfigFileFi.CopyTo(destFileName: destConfigFileFi.FullName,
                    overwrite: true);
            }
        }
        else
        {
            _ = sourceConfigFileFi.CopyTo(destFileName: destConfigFileFi.FullName,
                overwrite: true);
        }
    }
}
