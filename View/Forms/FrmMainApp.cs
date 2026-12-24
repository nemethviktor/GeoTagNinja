using AutoUpdaterDotNET;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.API;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.Map;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Helpers.Text;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Helpers.Update;
using GeoTagNinja.Model;
using GeoTagNinja.View.Dialogs;
using GeoTagNinja.View.FileList;
using Microsoft.Web.WebView2.Core;
using Microsoft.WindowsAPICodePack.Taskbar;
using NLog;
using NLog.Config;
using NLog.Targets;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using TimeZoneConverter;
using static GeoTagNinja.Model.SourcesAndAttributes;
using Application = System.Windows.Forms.Application;
using Path = System.IO.Path;
using Themer = WinFormsDarkThemerNinja.Themer;

#pragma warning disable CS8632 // The annotation for nullable reference types should only be used in code within a '#nullable' annotations context.

namespace GeoTagNinja.View.Forms;

[SuppressMessage(category: "ReSharper", checkId: "InconsistentNaming")]
public partial class FrmMainApp : Form
{
    #region Constants / Fields / Variables

    #region Constants

    internal const string DoubleQuote = "\"";

    internal const string ParentFolder = HelperVariables.ParentFolder;
    // The sentinels live in Model/NullEquivalents; these forward to them so this form's own code reads as before.
    internal const string NullStringEquivalentGeneric = NullEquivalents.StringGeneric;
    internal const string NullStringEquivalentBlank = NullEquivalents.StringBlank;
    internal const string NullStringEquivalentZero = NullEquivalents.StringZero;
    internal const int NullIntEquivalent = NullEquivalents.Int;
    internal const double NullDoubleEquivalent = NullEquivalents.Double;

    internal static readonly DateTime NullDateTimeEquivalent = NullEquivalents.DateTime;

    #endregion

    #region Fields

    /// <summary>
    ///     The EXIFTool used in this application.
    ///     Note that it must be disposed of (done by Form_Closing)!
    /// </summary>
    private readonly ExifTool _ExifTool = new();

    /// <summary>
    ///     The server that receives messages from clients via our named pipe.
    /// </summary>
    private readonly SingleInstance_PipeServer NamedPipeServer;

    /// <summary>
    ///     These two make the elements of the main listview accessible to other classes.
    /// </summary>
    public ListView.ListViewItemCollection ListViewItems => lvw_FileList.Items;

    public ListView.ColumnHeaderCollection ListViewColumnHeaders => lvw_FileList.Columns;

    /// <summary>
    ///     Returns the currently set application language for localization.
    /// </summary>
    private static string _AppLanguage => AppLanguage;

    /// <summary>
    ///     Returns the list of elements in the currently opened directory.
    /// </summary>
    public static DirectoryElementCollection DirectoryElements => HelperVariables.DirectoryElements;

    #endregion

    #region Variables

    // Session state now lives in Core (HelperVariables) so UI-free code can reach it; these forward to it.
    internal static DataTable DTLanguageMapping
    {
        get => HelperVariables.DTLanguageMapping;
        set => HelperVariables.DTLanguageMapping = value;
    }

    public static HashSet<Favourite> Favourites
    {
        get => HelperVariables.Favourites;
        set => HelperVariables.Favourites = value;
    }

    // CustomCityLogic

    internal static string FolderName
    {
        get => HelperVariables.FolderName;
        set => HelperVariables.FolderName = value;
    }

    internal static string AppLanguage // default to english
    {
        get => HelperVariables.AppLanguage;
        set => HelperVariables.AppLanguage = value;
    }

    private static bool _showLocToMapDialogChoice = true;
    private static bool _rememberLocToMapDialogChoice;
    private static int? _lastZoomLevel;

    // Last viewport reported by the Leaflet map. Selection changes use this to avoid
    // rebuilding/recentering the map when the selected image is already visible.
    private (double minLat, double minLng, double maxLat, double maxLng)? _currentMapBounds;
    private (double lat, double lng)? _currentMapCenter;
    private int? _currentMapZoomLevel;
    private bool _mapCanUpdateSelectionMarkersInPlace;

    // The coordinate set behind the last in-place marker update. Lets a re-selection of the
    // same point(s) skip touching the map entirely instead of re-plotting/recentering for no visible change.
    private List<(double lat, double lng)> _lastSelectionMarkerCoordinates = [];

    private FrmSettings FrmSettings;

    internal FrmEditFileData FrmEditFileData;

    private FrmImportExportGpx FrmImportExportGpx;

    private string _mapHtmlTemplateCode = "";
    private string _polylineDecoratorScriptCode = "";

    internal static bool RemoveGeoDataIsRunning;
    private static bool _StopProcessingRows;

    // this is for copy-paste
    // the elements are: EA, Value, Changed?
    internal static Dictionary<ElementAttribute, Tuple<string, bool>> CopyPoolDict = [];

    // this is for checking if files need to be re-parsed.
    internal static DataTable DTToponomySessionData
    {
        get => HelperVariables.DTToponomySessionData;
        set => HelperVariables.DTToponomySessionData = value;
    }

    internal static List<string> filesToEditGUIDStringList = [];

    internal static readonly TaskbarManager TaskbarManagerInstance =
        TaskbarManager.Instance;

    internal CancellationTokenSource _cts = new();
    private CancellationToken _token;
    internal static bool FlatMode
    {
        get => HelperVariables.FlatMode;
        set => HelperVariables.FlatMode = value;
    }

    private static bool _ignoreFlatMode;

    internal enum ListViewDisplayMode
    {
        Details,
        LargeIcons
    }

    internal ListViewDisplayMode listViewDisplayMode;

    private enum OpenInBrowserOptions
    {
        OpenCoordsInBrowserBing,
        OpenCoordsInBrowserGeoNamesAPI,
        OpenCoordsInBrowserGeoNamesMaps,
        OpenCoordsInBrowserGoogle,
        OpenCoordsInBrowserWeGoHere,
        OpenCoordsInBrowserOpenStreetMap
    }

    private string CurrentFolder;

    #endregion

    #endregion

    #region Form/App Related

    /// <summary>
    ///     The running main window, or <see langword="null" /> when there is not one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Half the application reaches the main form by looking it up in
    ///         <see cref="Application.OpenForms" /> by name. That lookup was previously written out at every call site
    ///         as a hard cast, which has two failure modes: it returns <see langword="null" /> before the form is shown,
    ///         and at <b>design time</b> it throws outright.
    ///     </para>
    ///     <para>
    ///         The designer never instantiates the form being designed - it instantiates its base class,
    ///         <see cref="Form" />, and applies the designer surface to that. So while a form called "FrmMainApp" is
    ///         indeed in <see cref="Application.OpenForms" /> while you have it open in the designer, it is a plain
    ///         <see cref="Form" />, and casting it blew up any control whose constructor performed the lookup - taking
    ///         the whole design surface with it.
    ///     </para>
    ///     <para>
    ///         Using <c>as</c> here means design time and not-yet-shown both yield <see langword="null" /> instead of an
    ///         exception. Callers that run only while the app is up can keep dereferencing it directly; anything that
    ///         can run from a control constructor must null-check.
    ///     </para>
    /// </remarks>
    internal static FrmMainApp Instance => Application.OpenForms[name: "FrmMainApp"] as FrmMainApp;

    internal static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private FrmSplashScreen frmSplashScreen = new();

    // Start-up reveal: the window stays at Opacity 0 until the startup tasks are done AND the saved layout is in place.
    private bool _startupTasksDone;
    private bool _startupLayoutRestored;
    private bool _startupFolderLoaded;
    private System.Windows.Forms.Timer? _revealSafetyTimer;

    /// <summary>
    ///     This is the main Form for the app. This particular section handles the initialisation of the form and loading
    ///     various defaults.
    /// </summary>
    public FrmMainApp()
    {
        #region Define Logging Config

        // Set up logging
        LoggingConfiguration config = new();

        string logFileLocation =
            Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "logfile.txt");
        if (File.Exists(path: logFileLocation))
        {
            File.Delete(path: logFileLocation);
        }

        FileTarget logfile = new(name: "logfile") { FileName = logFileLocation };
#if DEBUG
        config.AddRule(minLevel: LogLevel.Trace, maxLevel: LogLevel.Fatal,
            target: logfile);
#else
        config.AddRule(minLevel: LogLevel.Info, maxLevel: LogLevel.Fatal, target: logfile);
#endif

        logfile.Layout =
            @"${longdate}|${level:uppercase=true}|${callsite:includeNamespace=false:includeSourcePath=false:methodName=true}|${message:withexception=true}";
        ConsoleTarget logconsole = new(name: "logconsole");

        config.AddRule(minLevel: LogLevel.Info, maxLevel: LogLevel.Fatal,
            target: logconsole);

        // Apply config           
        LogManager.Configuration = config;

        #endregion

        // Logging has to be configured first: InitialiseApplication() runs the startup tasks (settings database,
        // defaults, ...) synchronously, and anything they log before the configuration exists is dropped.
        frmSplashScreen.Show();
        _ = InitialiseApplication();

        int procID = Process.GetCurrentProcess()
                            .Id;
        Log.Info(message: $"Constructor: Starting GTN with process ID {procID}");
        Log.Info(message: $"Collection mode: {Program.CollectionModeEnabled}");
        if (Program.CollectionModeEnabled)
        {
            Log.Info(message: $"Collection source: {Program.CollectionFileLocation}");
        }

        if (Program.SingleInstanceHighlander)
        {
            NamedPipeServer =
                new SingleInstance_PipeServer(messageCallback: PipeCmd_ShowMessage);
        }

        DirectoryElements.ExifTool = _ExifTool;

#if !DEBUG
        tmi_Debug.Visible = false;
#endif
        Log.Info(message: "Constructor: Done");
    }

    /// <summary>
    ///     Async method to force all startup elements into one group, which are then awaited.
    ///     The idea is that user shouldn't see stuff like "tmi_help" changing its shape into Help while waiting for the app to
    ///     boot up.
    /// </summary>
    /// <returns></returns>
    private async Task<Task> InitialiseApplication()
    {
        try
        {
            return await InitialiseApplicationCore();
        }
        catch (Exception ex)
        {
            // Called fire-and-forget from the constructor, so without this an exception is silently
            // swallowed and the user is left with an invisible form (Opacity 0) and a splash screen
            // that never closes - an unkillable zombie. Fail loudly and exit instead.
            AbortStartup(ex: ex);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    ///     Reports a fatal startup failure (e.g. a broken SQLite native library after a package update) to the user
    ///     and terminates the process, rather than leaving a half-initialised app running.
    /// </summary>
    /// <param name="ex">The exception that stopped startup.</param>
    private void AbortStartup(Exception ex)
    {
        try
        {
            Log.Fatal(exception: ex, message: "Startup failed");
            // NLog is only configured further down the constructor, so an early failure never reaches
            // the log; write the file directly so the message below tells the truth.
            File.AppendAllText(
                path: Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "logfile.txt"),
                contents: DateTime.Now + "|FATAL|Startup failed|" + ex + Environment.NewLine);
        }
        catch
        {
            // Logging must never stop us from exiting.
        }

        try
        {
            frmSplashScreen?.Close();
        }
        catch
        {
            // Splash may already be disposed.
        }

        // Plain MessageBox on purpose: ThemeHelper and the localised strings depend on the very
        // settings database that may be what failed.
        Exception root = ex.GetBaseException();
        _ = MessageBox.Show(
            text: "GeoTagNinja could not start and will now close." + Environment.NewLine + Environment.NewLine +
                  root.GetType().Name + ": " + root.Message + Environment.NewLine + Environment.NewLine +
                  "If you have just updated the SQLite package, check that SQLite.Interop.dll matches the package version." +
                  Environment.NewLine + "Details are in logfile.txt in the user data folder.",
            caption: "GeoTagNinja - startup error",
            buttons: MessageBoxButtons.OK,
            icon: MessageBoxIcon.Error);

        // Environment.Exit rather than Application.Exit: the message loop may not be running yet,
        // and background tasks must not be able to keep the process alive.
        Environment.Exit(exitCode: 1);
    }

    private async Task<Task> InitialiseApplicationCore()
    {
        // Application.Run(mainForm) forces Visible = true regardless of what we set here,
        // so Visible can't be used to hide the form while it's still untranslated. Opacity
        // isn't touched by Application.Run, so it's the only reliable way to keep the raw,
        // pre-translation control text off-screen until AppStartupAssignLabelsToObjects runs.
        Visible = false;
        Opacity = 0;
        SuspendLayout();
        Task[] tasks =
        [
            SessionDataTables.GenericCreateDataTables(),
            AppStartup.AppStartupCreateDatabaseFile(),
            AppStartup.AppStartupWriteDefaultSettings(),
            AppStartup.AppStartupReadSQLiteTables(),
            AppStartup.AppStartupReadAppLanguage(),
            AppStartup.AppStartupReadCustomCityLogic(),
            AppStartup.AppStartupReadAPILanguage(),
            AppStartup.AppStartupApplyDefaults(
                settingTabPage: "tpg_Application",
                actuallyRunningAtStartup: true),
            LanguageTZ.DataReadCountryCodeDataFromWikipediaData(),
            WebView2Check.Run(),
            AppStartupInitializeComponentFrmMainApp(),
            AppStartupSetAppTheme(),
            AppStartupEnableDoubleBuffering()
        ];

        List<Task> remainingTasks = [.. tasks];
        int eachTasksPointValue = 100 / remainingTasks.Count;
        frmSplashScreen.UpdateProgress(amount: eachTasksPointValue, close: false);
        while (remainingTasks.Count > 0)
        {
            Task completedTask = await Task.WhenAny(tasks: remainingTasks);
            _ = remainingTasks.Remove(item: completedTask);
            // WhenAny doesn't throw for a faulted task; awaiting it surfaces the exception.
            await completedTask;

            frmSplashScreen.UpdateProgress(
                amount: eachTasksPointValue,
                close: remainingTasks.Count == 0);
        }

        // All startup tasks (including AppStartupReadAppLanguage) have finished, so the
        // translated strings are ready to assign before the form is ever revealed.
        AppStartupAssignLabelsToObjects();

        ResumeLayout();
        Visible = true;

        // Don't reveal the window yet: the saved splitter positions can only be applied once the window has its final
        // (maximised) size, i.e. from the first paint of the split container, and revealing now would show the panels
        // visibly jumping into place. The reveal happens when that has been done (see RevealWhenLayoutRestored), with a
        // safety net so a missed paint can never leave the window invisible.
        _startupTasksDone = true;
        _revealSafetyTimer = new System.Windows.Forms.Timer { Interval = 6000 };
        _revealSafetyTimer.Tick += (_,
                                    _) =>
        {
            Log.Warn(message: "The saved layout or first folder was not ready in time; showing the window anyway.");
            _startupLayoutRestored = true;
            _startupFolderLoaded = true;
            RevealWhenLayoutRestored();
        };
        _revealSafetyTimer.Start();
        RevealWhenLayoutRestored();

        return Task.CompletedTask;
    }

    /// <summary>
    ///     Handles the initial loading - adds various elements and ensures the app functions.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void FrmMainApp_Load(object sender,
                                       EventArgs e)
    {
        Log.Info(message: "OnLoad: Starting");

        try
        {
            Operators.FsoCleanUpUserFolder();
        }
        catch (Exception ex)
        {
            Log.Error(message: $"Error: {ex.Message}");
        }

        SetUpLvwFileList();

        // can't log inside.
        Log.Debug(message: "Run CoreWebView2InitializationCompleted");
        wbv_MapArea.CoreWebView2InitializationCompleted += webView_CoreWebView2InitializationCompleted;

        if (!Program.CollectionModeEnabled)
        {
            tbx_FolderName.Text = AppStartup.AppSetupInitialiseStartupFolder(
                folderToLaunchIn: Program.FolderToLaunchIn);
        }

        // initialise webView2
        await InitialiseWebView();

        // load lvwFileList
        _ = lvw_FileList_LoadOrUpdate();

        splitContainerMain.Paint += splitContainerControl_Paint;
        splitContainerMain.Invalidate();

        Log.Trace(message: "Assign 'Enter' Key behaviour to tbx_lng");
        nud_lng.KeyPress += (sndr,
                             ev) =>
        {
            if (ev.KeyChar.Equals(obj: (char)13))
            {
                btn_NavigateMapGo.PerformClick();
                ev.Handled = true; // suppress default handling
            }
        };

        AppStartup.AppStartupLoadFavourites();
        AppStartup.AppStartupLoadCustomRules();
        AppStartupGetLastLatLngFromSettings();
        AppStartup.AppStartupGetOverwriteBlankToponomy();
        AppStartup.AppStartupGetToponomyRadiusAndMaxRows();
        Request_Map_NavigateGo();

        // while (await CheckFormIsOpen("FrmPleaseWaitBox"))
        // {
        //     await Task.Delay(500);
        // }
        // one-off "this changed" messages (and the what's-new notes) for users upgrading from older builds. They open a
        // dialog with a WebView2 in it, which needs the main window to be on screen and the map's own WebView2 to
        // have got going, so wait for both rather than opening it from inside OnLoad.
        await WaitUntilShownAsync();
        UpgradeNotices.ShowPendingNotices();
        // Windows that cannot run 2.0 (7, 8.x, 10 before 1809): once, "this is the last version for you"
        LegacyWindowsNotice.ShowIfNeeded();

        await APIVersionCheckers.CheckForNewVersions();

        // with update checks off AutoUpdater must not run either: it would offer whatever the last check left in
        // updateJsonData.json
        if (UpdateCheckPolicy.IsEnabled)
        {
            LaunchAutoUpdater();
        }
        Log.Info(message: "OnLoad: Done.");
    }

    /// <summary>
    /// Completes once the main window is visible, plus a short pause so the map's WebView2 can finish starting.
    /// </summary>
    private async Task WaitUntilShownAsync()
    {
        if (!Visible)
        {
            TaskCompletionSource<bool> shown = new();
            void OnShownOnce(object sender,
                             EventArgs e)
            {
                Shown -= OnShownOnce;
                _ = shown.TrySetResult(result: true);
            }

            Shown += OnShownOnce;
            await shown.Task;
        }

        await Task.Delay(millisecondsDelay: 1500);
    }

    /// <summary>
    /// Configures the file list view control according to the current user preferences for display mode and language
    /// settings.
    /// </summary>
    /// <remarks>Sets the list up as the details view, applies language-specific settings and refreshes the control,
    /// then creates the thumbnail view and the View menu and applies the user's stored mode. Any errors encountered
    /// during setup are logged, and an error message is displayed to the user.</remarks>
    private void SetUpLvwFileList()
    {
        // Setup the List View. It is always the details list; the thumbnails are a separate control that draws the same
        // items (see SetUpThumbnailView), so the two can be switched between without a restart.
        try
        {
            lvw_FileList.View = System.Windows.Forms.View.Details;

            lvw_FileList.ReadAndApplySetting(appLanguage: _AppLanguage);

            lvw_FileList.Invalidate();

            SetUpThumbnailView();
        }
        catch (Exception ex)
        {
            Log.Error(message: $"Error: {ex.Message}");
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorResizingColumns",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Error,
                    buttons: MessageBoxButtons.OK);
        }
    }

    /// <summary>
    /// Determines asynchronously whether a form with the specified name is currently open in the application.
    /// </summary>
    /// <remarks>This method searches all open forms in the application by their <see cref="Form.Name"/>
    /// property. It performs a case-insensitive comparison. If multiple forms share the same name, the method returns
    /// <see langword="true"/> as soon as a match is found.</remarks>
    /// <param name="formName">The name of the form to check for. Comparison is case-insensitive.</param>
    /// <returns>A task that represents the asynchronous operation. The task result is <see langword="true"/> if a form with the
    /// specified name is open; otherwise, <see langword="false"/>.</returns>
    private async Task<bool> CheckFormIsOpen(string formName)
    {
        FormCollection fc = Application.OpenForms;

        foreach (Form frm in fc)
        {
            //iterate through
            if (frm.Name.ToLower() == formName.ToLower())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Initializes and starts the application's automatic update process using the configured update information file.
    /// </summary>
    /// <remarks>This method sets up event handlers for update parsing and update checking, then launches the
    /// auto-updater with the update information located in the user's data folder. It should be called during
    /// application startup to enable automatic update functionality.</remarks>
    private static void LaunchAutoUpdater()
    {
#if DEBUG
        // AutoUpdater.InstalledVersion = new Version(version: "1.17.8646"); // here for testing only.
#endif
        AutoUpdater.Synchronous = true;
        AutoUpdater.ParseUpdateInfoEvent += AutoUpdaterCallbacks.OnParseUpdateInfo;
        AutoUpdater.CheckForUpdateEvent += AutoUpdaterCallbacks.OnCheckForUpdate;

        string updateJsonPath =
            Path.Combine(path1: HelperVariables.UserDataFolderPath,
                path2: "updateJsonData.json");
        AutoUpdater.Start(appCast: Path.Combine(updateJsonPath));
    }

    /// <summary>
    ///     When the app closes we want to make sure there's nothing in the write-queue.
    ///     ...once that's dealt with we write the details of the app layout (e.g. column widths) to SQLite.
    ///     The unsaved-data question (Yes/No/Cancel) is asked before anything is torn down, so Cancel can abort the
    ///     shutdown. The handler is async, so the close is always cancelled first and re-issued with
    ///     <see cref="_closeConfirmed" /> set once the user has answered and any save has finished.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Used to cancel the close while the question/save is pending, or when the user picks Cancel</param>
    private async void FrmMainApp_FormClosing(object sender,
                                              FormClosingEventArgs e)
    {
        if (_closeConfirmed)
        {
            Log.Debug(message: "OnClose: Starting");
            NamedPipeServer.stopServing();
            PerformAppClosingProcedure();
            return;
        }

        // Always hold the close: we can't await inside this event and let it proceed.
        e.Cancel = true;
        if (_closeCheckInProgress)
        {
            return;
        }

        _closeCheckInProgress = true;
        try
        {
            // this will trigger a write-to-file question/process
            await Operators.FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: true);
        }
        finally
        {
            _closeCheckInProgress = false;
        }

        if (HelperVariables.OperationChangeFolderIsOkay)
        {
            _closeConfirmed = true;
            Close();
        }
        else
        {
            // User picked Cancel: stay open, and allow the question again on the next close attempt.
            Log.Debug(message: "OnClose: Cancelled by user");
            HelperVariables.AppIsClosingAndWriteFileQuestionHasBeenAsked = false;
        }
    }

    private bool _closeConfirmed;
    private bool _closeCheckInProgress;

    // ReSharper disable once MemberCanBePrivate.Global
    /// <summary>
    ///     Writes column widths and app settings to the database, cleans up the image previews saved, kills ExifTool and
    ///     updates it if necessary
    /// </summary>
    /// <param name="extractNewExifTool"></param>
    internal void PerformAppClosingProcedure(bool extractNewExifTool = true)
    {
        // Write column widths to db
        Log.Trace(message: "Write column widths to db");
        lvw_FileList.PersistSettings();
        Helpers.HelperVariables.ApplicationIsClosing = true;

        // a thumbnail size changed in the last moments before closing (it is normally saved a short while after the change)
        PersistThumbnailSize();
        AppClosingPersistData();

        // Clean up
        Log.Trace(message: "Set pbx_imagePreview.Image = null");
        pbx_imagePreview.Image = null; // unlocks files. theoretically.
        ApplicationSettings.DataDeleteSQLiteSettingsCleanup();
        ApplicationSettings.DataVacuumDatabase();

        // Flush and close the persistent thumbnail cache (leaves a single tidy file; see ThumbnailStore)
        ThumbnailStore.Shutdown();

        // Shut down ExifTool
        Log.Debug(message: "OnClose: Dispose ExifTool");
        _ExifTool.Dispose();

        // Unzip new exiftool version if there is one
        if (File.Exists(path: HelperVariables.ExifToolExeZippedPathRoamingTemp) && extractNewExifTool)
        {
            // The ExifTool distribution is no longer a single file: the zip holds exiftool(-k).exe plus an exiftool_files
            // folder. ExifToolInstaller unpacks it, renames the launcher and records the version. If that fails and the
            // old install is already gone, the app reverts to the prepackaged exiftool.exe next time.
            if (ExifToolInstaller.ExtractZip(
                    zipPath: HelperVariables.ExifToolExeZippedPathRoamingTemp,
                    userDataFolder: HelperVariables.UserDataFolderPath,
                    installedExePath: HelperVariables.ExifToolExePathRoamingPerm))
            {
                try
                {
                    File.Delete(path: HelperVariables.ExifToolExeZippedPathRoamingTemp);
                }
                catch
                {
                    // nothing: FsoCleanUpUserFolder only keeps exiftool-*.zip, so a stray zip is retried or removed later
                }
            }
            else if (File.Exists(path: HelperVariables.ExifToolExeZippedPathRoamingTemp))
            {
                // a zip that will not unpack (cut short, say) would be armed and fail on every run: drop it, so the next
                // check downloads a fresh one
                try
                {
                    File.Delete(path: HelperVariables.ExifToolExeZippedPathRoamingTemp);
                }
                catch
                {
                    // nothing: retried or cleaned up later
                }
            }
        }

        // Clean up Roaming folder
        Operators.FsoCleanUpUserFolder();
        Log.Debug(message: "OnClose: Done.");
    }

    private void AppClosingPersistData()
    {
        // Write lat/long + visual settings for future reference to db
        Log.Debug(message: "Write lat/long + visual settings for future reference to db");
        List<AppSettingContainer> settingsToWrite = [];
        List<KeyValuePair<string, string>> persistDataSettingsListGeneric =
        [
            new KeyValuePair<string, string>(key: "lastLat", value: nud_lat.Text),
            new KeyValuePair<string, string>(key: "lastLng", value: nud_lng.Text),
            new KeyValuePair<string, string>(key: "splitContainerMainSplitterDistance",
                value: splitContainerMain.SplitterDistance.ToString(provider: CultureInfo.InvariantCulture)),
            new KeyValuePair<string, string>(key: "splitContainerLeftTopSplitterDistance",
                value: splitContainerLeftTop.SplitterDistance.ToString(provider: CultureInfo.InvariantCulture))
        ];

        List<KeyValuePair<string, string>> persistDataSettingsListApplication = [];

        if (HelperVariables.UserSettingUseLastUsedFolderAsStartup && !Program.CollectionModeEnabled)
        {
            persistDataSettingsListApplication.Add
            (
                new KeyValuePair<string, string>(key: "tbx_LastUsed_Folder", value: tbx_FolderName.Text)
            );
        }

        settingsToWrite.AddRange(collection: persistDataSettingsListGeneric.Select(selector: persistDataSetting =>
            new AppSettingContainer
            {
                TableName = "settings",
                SettingTabPage = "generic",
                SettingId = persistDataSetting.Key,
                SettingValue = persistDataSetting.Value
            }));

        if (persistDataSettingsListApplication.Count > 0)
        {
            settingsToWrite.AddRange(collection: persistDataSettingsListApplication.Select(selector: persistDataSetting =>
                new AppSettingContainer
                {
                    TableName = "settings",
                    SettingTabPage = "tpg_Application",
                    SettingId = persistDataSetting.Key,
                    SettingValue = persistDataSetting.Value
                }));
        }
        ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite: settingsToWrite);

        // Log stuff
        foreach (KeyValuePair<string, string> keyValuePair in persistDataSettingsListGeneric)
        {
            Log.Debug(
                message:
                $"Writing setting.settingId {keyValuePair.Key}, setting.settingValue {keyValuePair.Value}.");
        }
    }

    private void PipeCmd_ShowMessage(string text)
    {
        Themer.ShowMessageBox(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmMainApp_ErrorClearingFileDataQTables",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                ) +
                Environment.NewLine + $"Pipe Server has this message:\n{text}",
            icon: MessageBoxIcon.Information,
            buttons: MessageBoxButtons.OK);
    }

    #endregion

    #region Map Stuff

    /// <summary>
    ///     Provides an interaction layer between the map and the app. The reason why we're using string instead of proper
    ///     numbers
    ///     ... is that the API only deals with English-formatted numbers whereas we can't force that necessarily on the user
    ///     if they have
    ///     ... other Culture setting.
    ///     ... Also if the user zooms out too much they can click on a map-area (coordinate) that's not "real" so we are
    ///     dealing with that in this code.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void wbv_MapArea_WebMessageReceived(object sender,
                                                CoreWebView2WebMessageReceivedEventArgs e)
    {
        string jsonString = e.WebMessageAsJson;

        MapWebMessage mapWebMessage = JsonSerializer.Deserialize<MapWebMessage>(json: jsonString);

        if (mapWebMessage == null)
        {
            return;
        }

        int? zoomLevel = mapWebMessage.zoomLevel; // apparently defaults to zero
        // don't merge with the above -> this is only non-null when the user has zoomed.
        if (zoomLevel > 0 && HelperVariables.UserSettingRetainMapZoom)
        {
            _lastZoomLevel = zoomLevel;
            _currentMapZoomLevel = zoomLevel;
        }

        // Viewport-only messages keep our C# map state current without changing the coordinate inputs.
        if (mapWebMessage is
            {
                minLat: not null,
                minLng: not null,
                maxLat: not null,
                maxLng: not null
            })
        {
            _currentMapBounds =
                (mapWebMessage.minLat.Value,
                 mapWebMessage.minLng.Value,
                 mapWebMessage.maxLat.Value,
                 mapWebMessage.maxLng.Value);
        }

        if (mapWebMessage is
            {
                centerLat: not null,
                centerLng: not null
            })
        {
            _currentMapCenter = (mapWebMessage.centerLat.Value, mapWebMessage.centerLng.Value);
        }

        string layerName = mapWebMessage.layer;
        HelperVariables.HTMLDefaultLayer =
            MapLayers.GetMapLayers().FirstOrDefault(predicate: x => x.Value == layerName).Key ??
            HelperVariables.HTMLDefaultLayer;

        // Some map events only report zoom/layer/viewport data. Do not treat those as a click at 0,0.
        if (mapWebMessage.lat == null ||
            mapWebMessage.lng == null)
        {
            return;
        }

        string strLat = mapWebMessage.lat.Value.ToString(provider: CultureInfo.InvariantCulture);
        string strLng = mapWebMessage.lng.Value.ToString(provider: CultureInfo.InvariantCulture);
        bool isDragged = mapWebMessage.isDragged == true;
        _ = double.TryParse(
            s: strLat,
            style: NumberStyles.Any,
            provider: CultureInfo.InvariantCulture,
            result: out double dblLat); // trust me i hate this f...king culture thing as much as possible...
        _ = double.TryParse(
            s: strLng,
            style: NumberStyles.Any,
            provider: CultureInfo.InvariantCulture,
            result: out double dblLng); // trust me i hate this f...king culture thing as much as possible...
        // if the user zooms out too much they can encounter an "unreal" coordinate.

        double correctedDblLat =
            CoordinateParsing.GenericCorrectInvalidCoordinate(
                coordHalfPair: dblLat);
        double correctedDblLng =
            CoordinateParsing.GenericCorrectInvalidCoordinate(
                coordHalfPair: dblLng);
        nud_lat.Text = correctedDblLat.ToString(provider: CultureInfo.InvariantCulture);
        nud_lng.Text = correctedDblLng.ToString(provider: CultureInfo.InvariantCulture);

        nud_lat.Value = Convert.ToDecimal(value: correctedDblLat,
            provider: CultureInfo.InvariantCulture);
        nud_lng.Value = Convert.ToDecimal(value: correctedDblLng,
            provider: CultureInfo.InvariantCulture);

        if (isDragged && AskIfUserWantsToSaveDraggedMapData())
        {
            btn_loctToFile.PerformClick();
        }
    }

    /// <summary>
    ///     Needed for the proper functioning of webview2
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void webView_CoreWebView2InitializationCompleted(object sender,
                                                             CoreWebView2InitializationCompletedEventArgs e)
    {
    }

    /// <summary>
    ///     Checks if the user wants to have a "dragged datapoint" actioned to be sent onto selected files.
    /// </summary>
    /// <returns></returns>
    private bool AskIfUserWantsToSaveDraggedMapData()
    {
        return Themer.ShowMessageBoxWithResult(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmMainApp_QuestionAddDraggedDataPointToFiles",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: MessageBoxIcon.Question,
            buttons: MessageBoxButtons.YesNo)
            == DialogResult.Yes;
    }

    /// <summary>
    /// Handles the click event for the Navigate Map Go button, initiating navigation to the location specified in the
    /// input field.
    /// </summary>
    /// <remarks>Clears any existing track paths and map markers before adding a new marker based on the
    /// current input. This ensures navigation starts with a fresh state each time the button is clicked.</remarks>
    /// <param name="sender">The source of the event, typically the Navigate Map Go button.</param>
    /// <param name="e">An EventArgs instance containing event data.</param>
    private void btn_NavigateMapGo_Click(object sender,
                                         EventArgs e)
    {
        HelperVariables.LstTrackPath.Clear();
        HelperVariables.HsMapMarkers.Clear();
        _ = HelperVariables.HsMapMarkers.Add(item: ParseLatLngTextBox());
        Request_Map_NavigateGo();
    }

    /// <summary>
    ///     Handles the clicking on "ToFile" button. See comments above re: why we're using strings (culture-related issue)
    ///     This now also handles "btn_loctToFileDestination" click as well.
    /// </summary>
    /// <param name="sender">Name of the button that has been clicked</param>
    /// <param name="e">Unused</param>
    private async void btn_loctToFile_Click(object sender,
                                            EventArgs e)
    {
        // convert selected lat/long to str
        string strGPSLatitudeOnTheMap = nud_lat.Text.Replace(oldChar: ',', newChar: '.');
        string strGPSLongitudeOnTheMap = nud_lng.Text.Replace(oldChar: ',', newChar: '.');
        _StopProcessingRows = false;

        Button btn = (Button)sender;
        string senderName = btn.Name;

        // lat/long gets written regardless of update-toponomy-choice
        if (double.TryParse(s: strGPSLatitudeOnTheMap,
                style: NumberStyles.Any,
                provider: CultureInfo.InvariantCulture,
                result: out double _) &&
            double.TryParse(s: strGPSLongitudeOnTheMap,
                style: NumberStyles.Any,
                provider: CultureInfo.InvariantCulture,
                result: out double _))
        {
            if (lvw_FileList.SelectedItems.Count > 0)
            {
                FileLocking.FileListBeingUpdated = true;
                foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
                {
                    DirectoryElement dirElemFileToModify = lvi.Tag as DirectoryElement;
                    // don't do folders...
                    if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
                    {
                        string fileNameWithoutPath = dirElemFileToModify.ItemNameWithoutPath;

                        // check it's not in the read-queue.
                        while (FileLocking.GenericLockCheckLockFile(
                                   fileNameWithoutPath: fileNameWithoutPath))
                        {
                            await Task.Delay(millisecondsDelay: 10);
                        }

                        if (senderName == "btn_loctToFile")
                        {
                            string coordinatesToSet = GetCoordinatesFromValuesOnTheMap(strGPSLatitudeOnTheMap, strGPSLongitudeOnTheMap);

                            List<(ElementAttribute attribute, string value)> attributes =
                                [
                                    (ElementAttribute.GPSLatitude, strGPSLatitudeOnTheMap),
                                    (ElementAttribute.GPSLongitude, strGPSLongitudeOnTheMap),
                                    (ElementAttribute.Coordinates, coordinatesToSet)
                                ];
                            foreach ((ElementAttribute attribute, string value) in
                                     attributes)
                            {
                                dirElemFileToModify.SetAttributeValueAnyType(
                                    attribute: attribute,
                                    value: value,
                                    version: DirectoryElement.AttributeVersion
                                                             .Stage3ReadyToWrite,
                                    isMarkedForDeletion: false);
                            }

                            if (!_rememberLocToMapDialogChoice)
                            {
                                ShowLocToMapDialog();
                            }

                            DataTable dtToponomy = new();
                            DataTable dtAltitude = new();
                            if (_showLocToMapDialogChoice)
                            {
                                lvw_FileList_UpdateTagsFromWeb(
                                    strGPSLatitude: strGPSLatitudeOnTheMap,
                                    strGPSLongitude: strGPSLongitudeOnTheMap,
                                    lvi: lvi);
                            }
                        }
                        else if (senderName == "btn_loctToFileDestination")
                        {
                            string destCoordinatesToSet = GetCoordinatesFromValuesOnTheMap(strGPSLatitudeOnTheMap, strGPSLongitudeOnTheMap);

                            List<(ElementAttribute attribute, string value)>
                                attributesAndValues =
                                [
                                    (ElementAttribute.GPSDestLatitude, strGPSLatitudeOnTheMap),
                                    (ElementAttribute.GPSDestLongitude, strGPSLongitudeOnTheMap),
                                    (ElementAttribute.DestCoordinates, destCoordinatesToSet)
                                ];
                            foreach ((ElementAttribute attribute, string value) in
                                     attributesAndValues)
                            {
                                dirElemFileToModify.SetAttributeValueAnyType(
                                    attribute: attribute,
                                    value: value,
                                    version: DirectoryElement.AttributeVersion
                                                             .Stage3ReadyToWrite,
                                    isMarkedForDeletion: false);
                            }
                        }

                        await FileListViewReadWrite
                           .ListViewUpdateRowFromDEStage3ReadyToWrite(dirElemFileToModify: dirElemFileToModify);
                    }
                }

                FileLocking.FileListBeingUpdated = false;
            }
        }

        // Not logging this.
        FileListViewReadWrite.ListViewCountItemsWithGeoData();
        return;

        static void ShowLocToMapDialog()
        {
            Dictionary<string, string> checkboxDictionary = new()
            {
                {
                    HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "ckb_QuestionDontAskAgain",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox),
                    "_remember"
                }
            };
            Dictionary<string, string> buttonsDictionary = new()
            {
                {
                    HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "btn_Yes",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button),
                    "yes"
                },
                {
                    HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "btn_No",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button),
                    "no"
                }
            };

            // via https://stackoverflow.com/a/17385937/3968494
            List<string> getLocToMapDialogChoice =
                DialogWithOrWithoutCheckBox.DisplayAndReturnList(
                    labelText: HelperControlAndMessageBoxHandling.ReturnControlText(controlName: "lbl_QuestionAddToponomy",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label),
                    caption: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: HelperControlAndMessageBoxHandling.MessageBoxCaption.Question.ToString(),
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBoxCaption),
                    buttonsDictionary: buttonsDictionary,
                    orientation: "Horizontal", checkboxesDictionary: checkboxDictionary);

            _showLocToMapDialogChoice = getLocToMapDialogChoice.Contains(item: "yes");
            _rememberLocToMapDialogChoice =
                getLocToMapDialogChoice.Contains(item: "_remember");
        }

        /// Combines lat and lng to {lat};{lng}
        static string GetCoordinatesFromValuesOnTheMap(string lat, string lng)
        {
            return $"{lat};{lng}" !=
                ";"
                    ? $"{lat};{lng}"
                    : "";
        }
    }

    /// <summary>
    ///     Parses the tbx_lat and tbx_lng text boxes.
    ///     If the contents is a valid double, returns touple (lat, lng)
    ///     with values as string and dec separator ".".
    ///     Otherwise default "0" is returned for both.
    /// </summary>
    private (string, string) ParseLatLngTextBox()
    {
        Log.Trace(message: "Starting parseLatLngTextBox ...");

        // Default values if text field is empty
        string LatCoordinate = "0";
        string LngCoordinate = "0";

        // Get txtbox contents
        string strLatCoordinate = "";
        string strLngCoordinate = "";
        if (!string.IsNullOrEmpty(value: nud_lat.Text))
        {
            strLatCoordinate = nud_lat.Text.Replace(oldChar: ',', newChar: '.');
        }

        if (!string.IsNullOrEmpty(value: nud_lng.Text))
        {
            strLngCoordinate = nud_lng.Text.Replace(oldChar: ',', newChar: '.');
        }

        // Check if it's a valid double -> otherwise defaults above
        try
        {
            Log.Trace(message: "parseLatLngTextBox");
            // ReSharper disable once NotAccessedOutParameterVariable

            // ReSharper disable once NotAccessedOutParameterVariable

            if (double.TryParse(s: strLatCoordinate, style: NumberStyles.Any,
                    provider: CultureInfo.InvariantCulture,
                    result: out double parsedLat) &&
                double.TryParse(s: strLngCoordinate, style: NumberStyles.Any,
                    provider: CultureInfo.InvariantCulture,
                    result: out double parsedLng))
            {
                LatCoordinate = strLatCoordinate;
                LngCoordinate = strLngCoordinate;
                Log.Trace(message:
                    $"parseLatLngTextBox OK - LatCoordinate: {strLatCoordinate} - LngCoordinate: {strLngCoordinate}");
            }
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Error: {ex.Message}");
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorNavigateMapGoHTMLCode",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);

        }

        return (LatCoordinate, LngCoordinate);
    }

    /// <summary>
    ///     The map search box's own texts in the current app language, as a JSON object literal for map.html.
    /// </summary>
    private static string MapSearchTextsJson() =>
        JsonSerializer.Serialize(value: new Dictionary<string, string>
        {
            ["placeholder"] = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "lbl_MapSearch_Placeholder",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label),
            ["searching"] = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "lbl_MapSearch_Searching",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label),
            ["noResults"] = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "lbl_MapSearch_NoResults",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label),
            ["noSuggestions"] = HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "lbl_MapSearch_NoSuggestions",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label)
        });

    private void UpdateWebView(IDictionary<string, string> replacements)
    {
        string htmlCode = _mapHtmlTemplateCode;

        // Hand the place-search credentials to the page as JSON string literals, so a stray quote in a
        // username or key can't break out of the script. The GeoNames username is what the map search tries first.
        // The ArcGIS key is only used if the (currently disabled) ArcGIS provider in map.html is re-enabled.
        htmlCode = htmlCode.Replace(oldValue: "replaceGeoNamesUserName",
            newValue: JsonSerializer.Serialize(value: HelperVariables.UserSettingGeoNamesUserName ?? ""));
        htmlCode = htmlCode.Replace(oldValue: "replaceSearchLanguage",
            newValue: JsonSerializer.Serialize(value: HelperVariables.AppLanguage ?? ""));
        htmlCode = htmlCode.Replace(oldValue: "replaceSearchTexts",
            newValue: MapSearchTextsJson());
        htmlCode = htmlCode.Replace(oldValue: "replaceArcGisApiKey",
            newValue: JsonSerializer.Serialize(value: HelperVariables.UserSettingArcGisApiKey ?? ""));

        Log.Trace(message:
            $"Map search - GeoNames username set: {!string.IsNullOrEmpty(value: HelperVariables.UserSettingGeoNamesUserName)}, ArcGIS key set: {!string.IsNullOrEmpty(value: HelperVariables.UserSettingArcGisApiKey)}");

        foreach (KeyValuePair<string, string> replacement in replacements)
        {
            Log.Trace(message: string.Format(format: "Replace: {0} -> {1}",
                arg0: replacement.Key,
                arg1: replacement.Value));
            htmlCode =
                htmlCode.Replace(oldValue: replacement.Key, newValue: replacement.Value);
        }

        // show the decoded location on the map
        try
        {
            Log.Trace(message: "Calling wbv_MapArea.NavigateToString");
            wbv_MapArea.NavigateToString(htmlContent: htmlCode);
            Log.Trace(message: "Calling wbv_MapArea.NavigateToString - OK");
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Error: {ex.Message}");

            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewNavigateToStringInHTMLFile",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Error,
                    buttons: MessageBoxButtons.OK);

        }
#if DEBUG
        File.WriteAllText(
            path: Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "htmlCode.html"),
            contents: htmlCode);
#endif
    }

    /// <summary>
    ///     Handles the navigation to a coordinate on the map. Replaces hard-coded values w/ user-provided ones
    ///     ... and executes the navigation action.
    /// </summary>
    internal void Request_Map_NavigateGo()
    {
        Log.Info(message: "Starting");

        // Set up replacements
        IDictionary<string, string> htmlReplacements = new Dictionary<string, string>();

        HelperVariables.HTMLAddMarker = "";
        HelperVariables.HTMLCreatePoints = ""; // this is ok as-is, won't break the map if stays so.
        double dblLat = 0;
        double dblLng = 0;
        double dblMinLat = 180;
        double dblMinLng = 180;
        double dblMaxLat = -180;
        double dblMaxLng = -180;
        int selectionMarkerCount = 0;
        string layerInfo = string.Empty;
        (bool hasSelectedItems, List<(double lat, double lng)> selectedCoordinates) = GetSelectedCoordinateSet();
        bool hasSelectedCoordinates = selectedCoordinates.Count > 0;
        List<(double lat, double lng)> selectionMarkerCoordinates = selectedCoordinates.Distinct().ToList();
        bool mapHasRenderableCoordinates = HelperVariables.HsMapMarkers.Count > 0 ||
                                           HelperVariables.LstTrackPath.Count > 0;
        bool shouldRecenterMap = true;

        // Only recenter for selected items when at least one selected coordinate is outside the current view.
        // Missing coordinates deliberately preserve the user's current map position.
        if (hasSelectedItems && !HelperVariables.UserSettingAlwaysRecenterMap)
        {
            if (!hasSelectedCoordinates)
            {
                shouldRecenterMap = false;
            }
            else if (_currentMapBounds != null)
            {
                shouldRecenterMap = selectedCoordinates.Any(coordinate => !IsInsideCurrentViewport(coordinate: coordinate));
            }
        }

        // Add markers on map for every marker-item and
        // find viewing rect. for map (min / max of all markers to enclose all of them)
        if (HelperVariables.HsMapMarkers.Count > 0 ||
            HelperVariables.LstTrackPath.Count > 0)
        {
            if (HelperVariables.HsMapMarkers.Count > 0)
            {
                foreach ((string strLat, string strLng) locationCoord in HelperVariables.HsMapMarkers)
                {
                    AssignViewingRectangle(locationCoord: locationCoord, addMarker: true);
                }
            }

            htmlReplacements.Add(key: "{ HTMLAddMarker }",
                value: HelperVariables.HTMLAddMarker);

            if (HelperVariables.LstTrackPath.Count > 0)
            {
                foreach ((string strLat, string strLng) locationCoord in HelperVariables.LstTrackPath)
                {
                    {
                        AssignViewingRectangle(locationCoord: locationCoord, addMarker: false);
                    }
                }
            }

            HelperVariables.LastLat = dblLat;
            HelperVariables.LastLng = dblLng;

            HelperVariables.MinLat = dblMinLat;
            HelperVariables.MinLng = dblMinLng;
            HelperVariables.MaxLat = dblMaxLat;
            HelperVariables.MaxLng = dblMaxLng;
        }
        else
        {
            // No markers added
            htmlReplacements.Add(key: "{ HTMLAddMarker }", value: "");
        }

        // anyway....
        htmlReplacements.Add(key: " { HTMLSelectDefaultLayer }",
            value: "var map = L.map('map', { layers: [" + HelperVariables.HTMLDefaultLayer + "]});");

        layerInfo = "var baseMaps = {" + Environment.NewLine;
        layerInfo = MapLayers.GetMapLayers()
                                                     .Aggregate(seed: layerInfo, func: (current,
                                                              mapLayer) =>
                                                          current +
                                                          $"{DoubleQuote}{mapLayer.Value}{DoubleQuote}: {mapLayer.Key},{Environment.NewLine}");

        layerInfo += " };";
        htmlReplacements.Add(key: "{ HTMLSelectFirstLayer }",
            value: layerInfo);

        Log.Trace(message: $"Added {HelperVariables.HsMapMarkers.Count} map markers.");

        string createPointsStr = "";
        string showLinesStr = "";
        string showPointsStr = "";
        string showFOVStr = "";
        string showDestinationPolyLineStr = "";
        string multiCoordsDefaultStr = """
                                       var #multiCoordsNum# = [
                                           [#multiCoordsList#]
                                       ];
                                       var plArray = [];
                                       for(var i=0; i<#multiCoordsNum#.length; i++) {
                                           plArray.push(L.polyline(#multiCoordsNum#[i]).addTo(map));
                                       }
                                       try{
                                       
                                           L.polylineDecorator(#multiCoordsNum#, {
                                               patterns: [
                                                   {offset: 25, repeat: 50, symbol: L.Symbol.arrowHead({pixelSize: 15, pathOptions: {fillOpacity: 1, weight: 0}})}
                                               ]
                                           }).addTo(map);
                                       }catch(e){
                                        
                                       }
                                       """;
        string mapStyleFilter = HelperVariables.UserSettingMapColourMode switch
        {
            "DarkInverse" =>
                "filter: invert(100%) hue-rotate(180deg) brightness(95%) contrast(90%);",
            "DarkPale" => "filter: brightness(55%) contrast(90%);",
            _ => ""
        };

        string mapStyleCSS = """
                             #map {
                             	border: 3px !important;
                             	border-color: black;
                             	bottom: 0;
                             	height: 100% !important;
                             	left: 0;
                             	position: fixed;
                             	right: 0;
                             	top: 0;
                             	width: 100% !important;
                             	#replaceMe#
                             }
                             """.Replace(oldValue: "#replaceMe#",
            newValue: mapStyleFilter);

        // check there is one and only one DE selected and add ImgDirection if there's any
        // ... or that the gpx-import list has values
        ListView lvw = lvw_FileList;

        Dictionary<string, HashSet<string>>
            dictDestinations =
                []; // we use a HashSet here because i want to avoid unnecessary duplication

        AddTrackPathDataToDictDestinations(dictDestinations: dictDestinations);

        if (lvw.SelectedItems.Count == 1)
        {
            DirectoryElement directoryElement =
                lvw.SelectedItems[index: 0].Tag as DirectoryElement;
            // ReSharper disable once PossibleNullReferenceException
            double? imgDirection = directoryElement.GetAttributeValue<double>(
                attribute: ElementAttribute.GPSImgDirection,
                version: directoryElement.GetMaxAttributeVersion(
                    attribute: ElementAttribute.GPSImgDirection),
                notFoundValue: null);

            // If the data is copy-pasted then the value itself could be 0 with a mark-for-delete
            // GetMaxAttributeVersion returns null if IsMarkedForDeletion
            if (directoryElement
                   .GetMaxAttributeVersion(
                        attribute: ElementAttribute.GPSImgDirection) ==
                null)
            {
                imgDirection = null;
            }

            CalculateFOVLineAndCone(
                createPointsStr: ref createPointsStr,
                showLinesStr: ref showLinesStr,
                showPointsStr: ref showPointsStr,
                showFOVStr: ref showFOVStr,
                directoryElement: directoryElement,
                imgDirection: imgDirection);
        }

        // if we have more than one ListViewItem selected, check if there are any w/ Destination coords
        else
        {
            foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
            {
                DirectoryElement directoryElement = (DirectoryElement)lvi.Tag;
                // probably needs checking but de.Coordinates and de.DestCoordinates don't return anything here, so we're splitting it into four.
                string GPSLatitudeStr = directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GPSLatitude,
                    version: directoryElement.GetMaxAttributeVersion(
                        attribute: ElementAttribute.GPSLatitude),
                    notFoundValue: null,
                    context: ValueFormatContext.Display);

                string? GPSLongitudeStr = directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GPSLongitude,
                    version: directoryElement.GetMaxAttributeVersion(
                        attribute: ElementAttribute.GPSLongitude),
                    notFoundValue: null,
                    context: ValueFormatContext.Display);

                string GPSDestLatitudeStr = directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GPSDestLatitude,
                    version: directoryElement.GetMaxAttributeVersion(
                        attribute: ElementAttribute.GPSDestLatitude),
                    notFoundValue: null,
                    context: ValueFormatContext.Display);

                // If the data is copy-pasted then the value itself could be 0 with a mark-for-delete
                // GetMaxAttributeVersion returns null if IsMarkedForDeletion
                if (directoryElement
                       .GetMaxAttributeVersion(
                            attribute: ElementAttribute.GPSDestLatitude) ==
                    null)
                {
                    GPSDestLatitudeStr = null;
                }

                string? GPSDestLongitudeStr = directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GPSDestLongitude,
                    version: directoryElement.GetMaxAttributeVersion(
                        attribute: ElementAttribute.GPSDestLongitude),
                    notFoundValue: null,
                    context: ValueFormatContext.Display);

                // If the data is copy-pasted then the value itself could be 0 with a mark-for-delete
                // GetMaxAttributeVersion returns null if IsMarkedForDeletion
                if (directoryElement
                       .GetMaxAttributeVersion(
                            attribute: ElementAttribute.GPSDestLongitude) ==
                    null)
                {
                    GPSDestLongitudeStr = null;
                }

                if (!(string.IsNullOrWhiteSpace(value: GPSLatitudeStr) ||
                      string.IsNullOrWhiteSpace(value: GPSDestLatitudeStr) ||
                      string.IsNullOrWhiteSpace(value: GPSLongitudeStr) ||
                      string.IsNullOrWhiteSpace(value: GPSDestLongitudeStr)))
                {
                    string destCoords =
                        $"[{GPSDestLatitudeStr},{GPSDestLongitudeStr}]";
                    string gpsCoords = $"[{GPSLatitudeStr},{GPSLongitudeStr}]";
                    if (!dictDestinations.ContainsKey(key: destCoords))
                    {
                        dictDestinations[key: destCoords] = [];
                    }

                    _ = dictDestinations[key: destCoords]
                       .Add(item: gpsCoords);
                }
            }
        }

        if (dictDestinations.Count == 0 &&
            HelperVariables.LstTrackPath.Count == 0)
        {
            showDestinationPolyLineStr = ""; // reset if false alarm
        }
        else
        {
            // build a line of lines
            showDestinationPolyLineStr = BuildDestinationPolyLineStr(multiCoordsDefaultStr: multiCoordsDefaultStr);
        }

        bool currentRenderIsSelectionMarkersOnly = hasSelectedCoordinates &&
                                                   HelperVariables.HsMapMarkers.Count == selectionMarkerCoordinates.Count &&
                                                   HelperVariables.LstTrackPath.Count == 0 &&
                                                   dictDestinations.Count == 0 &&
                                                   string.IsNullOrEmpty(value: createPointsStr) &&
                                                   string.IsNullOrEmpty(value: showLinesStr) &&
                                                   string.IsNullOrEmpty(value: showPointsStr) &&
                                                   string.IsNullOrEmpty(value: showFOVStr) &&
                                                   string.IsNullOrEmpty(value: showDestinationPolyLineStr);

        // No coordinates means there is no new location to show. Clear the old marker in-place to avoid
        // both a stale marker and a full WebView reload flicker.
        if (!shouldRecenterMap &&
            _mapCanUpdateSelectionMarkersInPlace &&
            hasSelectedItems &&
            !hasSelectedCoordinates &&
            HelperVariables.HsMapMarkers.Count == 0 &&
            HelperVariables.LstTrackPath.Count == 0 &&
            dictDestinations.Count == 0 &&
            string.IsNullOrEmpty(value: createPointsStr) &&
            string.IsNullOrEmpty(value: showLinesStr) &&
            string.IsNullOrEmpty(value: showPointsStr) &&
            string.IsNullOrEmpty(value: showFOVStr) &&
            string.IsNullOrEmpty(value: showDestinationPolyLineStr) &&
            TryQueueClearSelectionMarkersInPlace())
        {
            _mapCanUpdateSelectionMarkersInPlace = true;
            _lastSelectionMarkerCoordinates = [];
            return;
        }

        // Re-selecting the exact same point(s) as last time (e.g. re-clicking the same row) changes
        // nothing visible, whether or not a recenter would normally be triggered - fitBounds/setView
        // would just recompute the same target view. Skip touching the map entirely.
        if (_mapCanUpdateSelectionMarkersInPlace &&
            currentRenderIsSelectionMarkersOnly &&
            selectionMarkerCoordinates.SequenceEqual(second: _lastSelectionMarkerCoordinates))
        {
            return;
        }

        // When there are no extra overlays to redraw, update the selection marker layer (panning/zooming
        // the existing map if a recenter is actually needed) instead of rebuilding the whole WebView
        // document. This is what avoids the full-page reload flicker on every click.
        if (_mapCanUpdateSelectionMarkersInPlace &&
            currentRenderIsSelectionMarkersOnly &&
            TryQueueSelectionMarkersUpdateInPlace(coordinates: selectionMarkerCoordinates))
        {
            _mapCanUpdateSelectionMarkersInPlace = true;
            _lastSelectionMarkerCoordinates = selectionMarkerCoordinates;
            return;
        }

        string mapInitialViewScript = BuildMapInitialViewScript();

        List<(string key, string value)> replacements =
        [
            ("replaceLat", HelperVariables.LastLat.ToString()
                                          .Replace(oldChar: ',', newChar: '.')),
            ("replaceLng", HelperVariables.LastLng.ToString()
                                          .Replace(oldChar: ',', newChar: '.')),
            ("replaceMinLat", HelperVariables.MinLat.ToString()
                                             .Replace(oldChar: ',', newChar: '.')),
            ("replaceMinLng", HelperVariables.MinLng.ToString()
                                             .Replace(oldChar: ',', newChar: '.')),
            ("replaceMaxLat", HelperVariables.MaxLat.ToString()
                                             .Replace(oldChar: ',', newChar: '.')),
            ("replaceMaxLng", HelperVariables.MaxLng.ToString()
                                             .Replace(oldChar: ',', newChar: '.')),
            ("{ HTMLMapStyleCSS }", mapStyleCSS),
            ("{ HTMLCreatePoints }", createPointsStr),
            ("{ HTMLShowLines }", showLinesStr),
            ("{ HTMLShowPoints }", showPointsStr),
            ("{ HTMLShowFOVPolygon }", showFOVStr),
            ("{ HTMLShowPolyLine }", showDestinationPolyLineStr),
            ("{ HTMLMapInitialView }", mapInitialViewScript),
            ("{ HTMLPolylineDecoratorScript }", _polylineDecoratorScriptCode)
        ];
        foreach ((string key, string value) in replacements)
        {
            htmlReplacements.Add(key: key, value: value);
        }

        UpdateWebView(replacements: htmlReplacements);
        _mapCanUpdateSelectionMarkersInPlace = currentRenderIsSelectionMarkersOnly;
        _lastSelectionMarkerCoordinates = currentRenderIsSelectionMarkersOnly ? selectionMarkerCoordinates : [];
        return;

        (bool hasSelectedItems, List<(double lat, double lng)> selectedCoordinates) GetSelectedCoordinateSet()
        {
            List<(double lat, double lng)> coordinates = [];
            ListView selectedListView = lvw_FileList;

            if (selectedListView.SelectedItems.Count == 0)
            {
                return (false, coordinates);
            }

            foreach (ListViewItem selectedItem in selectedListView.SelectedItems)
            {
                if (selectedItem.Tag is not DirectoryElement directoryElement)
                {
                    continue;
                }

                DirectoryElement.AttributeVersion? latVersion = directoryElement.GetMaxAttributeVersion(
                    attribute: ElementAttribute.GPSLatitude);
                DirectoryElement.AttributeVersion? lngVersion = directoryElement.GetMaxAttributeVersion(
                    attribute: ElementAttribute.GPSLongitude);

                if (latVersion == null ||
                    lngVersion == null)
                {
                    continue;
                }

                double dataLat = (double)directoryElement.GetAttributeValue<double>(
                    attribute: ElementAttribute.GPSLatitude,
                    version: latVersion,
                    notFoundValue: 0.0);

                double dataLng = (double)directoryElement.GetAttributeValue<double>(
                    attribute: ElementAttribute.GPSLongitude,
                    version: lngVersion,
                    notFoundValue: 0.0);

                if (dataLat == 0.0 &&
                    dataLng == 0.0)
                {
                    continue;
                }

                coordinates.Add(item: (dataLat, dataLng));
            }

            return (true, coordinates);
        }

        bool IsInsideCurrentViewport((double lat, double lng) coordinate)
        {
            if (_currentMapBounds == null)
            {
                return false;
            }

            const double Epsilon = 0.0000001;
            return coordinate.lat >= _currentMapBounds.Value.minLat - Epsilon &&
                   coordinate.lat <= _currentMapBounds.Value.maxLat + Epsilon &&
                   coordinate.lng >= _currentMapBounds.Value.minLng - Epsilon &&
                   coordinate.lng <= _currentMapBounds.Value.maxLng + Epsilon;
        }

        // fitBounds always recalculates its own zoom to fit the markers, which would silently
        // override the user's "retain zoom" preference every time the selection changes. When
        // a zoom level has actually been captured, pan to the same center point instead but
        // keep the current zoom. Shared by the full-page rebuild and the in-place update paths so
        // both recenter identically. The fit is capped at zoom 18 (the old map limit) because the map itself now
        // zooms to 21 (#241) and a single photo would otherwise open at street-corner level.
        string BuildRecenterMapScript()
        {
            int? retainedZoomLevel = _currentMapZoomLevel ?? _lastZoomLevel;
            if (HelperVariables.UserSettingRetainMapZoom && retainedZoomLevel != null)
            {
                double centerLat = (dblMinLat + dblMaxLat) / 2;
                double centerLng = (dblMinLng + dblMaxLng) / 2;
                return $"map.setView([{centerLat.ToString(provider: CultureInfo.InvariantCulture)}, {centerLng.ToString(provider: CultureInfo.InvariantCulture)}], {retainedZoomLevel.Value});";
            }

            char curlyOpen = '{';
            char curlyClose = '}';
            return $"map.fitBounds([[{dblMinLat.ToString(provider: CultureInfo.InvariantCulture)}, {dblMinLng.ToString(provider: CultureInfo.InvariantCulture)}], [{dblMaxLat.ToString(provider: CultureInfo.InvariantCulture)}, {dblMaxLng.ToString(provider: CultureInfo.InvariantCulture)}]], {curlyOpen}padding: [50, 50], maxZoom: 18{curlyClose});";
        }

        string BuildMapInitialViewScript()
        {
            // Full redraws still use the existing fitBounds behavior when a recenter is actually needed.
            if (shouldRecenterMap && mapHasRenderableCoordinates)
            {
                return BuildRecenterMapScript();
            }

            // If the map is being redrawn for non-location changes, restore the current viewport instead of
            // falling back to the previously selected image location.
            if (_currentMapCenter != null)
            {
                int zoomLevelToUse = _currentMapZoomLevel ?? _lastZoomLevel ?? 10;
                return $"map.setView([{_currentMapCenter.Value.lat.ToString(provider: CultureInfo.InvariantCulture)}, {_currentMapCenter.Value.lng.ToString(provider: CultureInfo.InvariantCulture)}], {zoomLevelToUse});";
            }

            if (HelperVariables.LastLat != null &&
                HelperVariables.LastLng != null)
            {
                int zoomLevelToUse = _currentMapZoomLevel ?? _lastZoomLevel ?? 10;
                return $"map.setView([{HelperVariables.LastLat.Value.ToString(provider: CultureInfo.InvariantCulture)}, {HelperVariables.LastLng.Value.ToString(provider: CultureInfo.InvariantCulture)}], {zoomLevelToUse});";
            }

            return string.Empty;
        }

        bool TryQueueClearSelectionMarkersInPlace()
        {
            if (wbv_MapArea?.CoreWebView2 == null)
            {
                return false;
            }

            const string script = """
                                  (() => {
                                      if (typeof map === 'undefined' || !map) {
                                          return false;
                                      }

                                      if (typeof selectionMarkerLayer === 'undefined' || !selectionMarkerLayer) {
                                          selectionMarkerLayer = L.layerGroup().addTo(map);
                                      }

                                      selectionMarkerLayer.clearLayers();
                                      marker = null;
                                      return true;
                                  })();
                                  """;

            try
            {
                // Queue the script and return immediately; waiting here can deadlock the UI thread.
                _ = wbv_MapArea.CoreWebView2.ExecuteScriptAsync(javaScript: script);
                return true;
            }
            catch
            {
                return false;
            }
        }

        bool TryQueueSelectionMarkersUpdateInPlace(List<(double lat, double lng)> coordinates)
        {
            if (wbv_MapArea?.CoreWebView2 == null)
            {
                return false;
            }

            // Move the existing map instead of reloading the whole WebView document when a recenter
            // is actually needed (e.g. the newly selected point is outside the current view).
            string recenterScript = shouldRecenterMap && mapHasRenderableCoordinates
                ? BuildRecenterMapScript()
                : "";

            string coordinateArray = string.Join(separator: ", ",
                values: coordinates.Select(selector: coordinate =>
                    $"[{coordinate.lat.ToString(provider: CultureInfo.InvariantCulture)}, {coordinate.lng.ToString(provider: CultureInfo.InvariantCulture)}]"));
            string script = $$"""
                              (() => {
                                  if (typeof map === 'undefined' || !map) {
                                      return false;
                                  }

                                  {{recenterScript}}

                                  if (typeof selectionMarkerLayer === 'undefined' || !selectionMarkerLayer) {
                                      selectionMarkerLayer = L.layerGroup().addTo(map);
                                  }

                                  if (typeof attachPrimaryMarkerDragHandlers !== 'function') {
                                      attachPrimaryMarkerDragHandlers = function(primaryMarker) {
                                          primaryMarker.on("drag", function(e) {
                                              var position = e.target.getLatLng();
                                              window.chrome.webview.postMessage({ "lat": position.lat, "lng": position.lng, "isDragged": false });
                                          });

                                          primaryMarker.on("dragend", function(e) {
                                              var position = e.target.getLatLng();
                                              window.chrome.webview.postMessage({ "lat": position.lat, "lng": position.lng, "isDragged": true });
                                          });
                                      };
                                  }

                                  if (typeof addSelectionMarker !== 'function') {
                                      addSelectionMarker = function(latLng, isPrimary) {
                                          var selectionMarker = L.marker(latLng, { draggable: isPrimary, autoPan: true }).addTo(selectionMarkerLayer);
                                          if (isPrimary) {
                                              marker = selectionMarker;
                                              attachPrimaryMarkerDragHandlers(marker);
                                              marker.openPopup();
                                          }

                                          return selectionMarker;
                                      };
                                  }

                                  var coordinates = [{{coordinateArray}}];
                                  selectionMarkerLayer.clearLayers();
                                  marker = null;

                                  for (var i = 0; i < coordinates.length; i++) {
                                      addSelectionMarker(coordinates[i], i === 0);
                                  }

                                  return true;
                              })();
                              """;

            try
            {
                // Queue the script and return immediately; waiting here can deadlock the UI thread.
                _ = wbv_MapArea.CoreWebView2.ExecuteScriptAsync(javaScript: script);
                return true;
            }
            catch
            {
                return false;
            }
        }

        void AddTrackPathDataToDictDestinations(Dictionary<string, HashSet<string>> dictDestinations)
        {
            if (HelperVariables.LstTrackPath.Count != 0)
            {
                // bit of a trick here and also to make coding easier. 
                // i'm faking HelperVariables.LstTrackPath into dictDestinations

                // dictDestinations:
                // key: "[51.493224,0.121858]"
                // value: "[[51.491087,0.119283], [51.491915,0.121091], [51.493224,0.121858]]"

                // logically then the last item in the list (which is formatted differently) is the key
                string destCoords =
                    $"[{HelperVariables.LstTrackPath.Last().strLat},{HelperVariables.LstTrackPath.Last().strLng}]";
                if (!dictDestinations.ContainsKey(key: destCoords))
                {
                    dictDestinations[key: destCoords] = [];
                }

                for (int i = 0; i < HelperVariables.LstTrackPath.Count; i++)
                {
                    string gpsCoords =
                        $"[{HelperVariables.LstTrackPath[index: i].strLat},{HelperVariables.LstTrackPath[index: i].strLng}]";
                    _ = dictDestinations[key: destCoords]
                       .Add(item: gpsCoords);
                }
            }
        }

        double GetMinLatitude(double dLat)
        {
            return Math.Min(val1: dblMinLat, val2: dLat);
        }

        double GetMaxLatitude(double dLat)
        {
            return Math.Max(val1: dblMaxLat, val2: dLat);
        }

        double GetMinLongitude(double dLng)
        {
            return Math.Min(val1: dblMinLng, val2: dLng);
        }

        double GetMaxLongitude(double dLng)
        {
            return Math.Max(val1: dblMaxLng, val2: dLng);
        }

        void AssignViewingRectangle((string strLat, string strLng) locationCoord,
                                    bool addMarker)
        {
            if (addMarker)
            {
                bool isPrimaryMarker = selectionMarkerCount == 0;
                HelperVariables.HTMLAddMarker +=
                    $"addSelectionMarker([{locationCoord.strLat}, {locationCoord.strLng}], {isPrimaryMarker.ToString().ToLowerInvariant()});\n";
                selectionMarkerCount++;

                Log.Trace(message:
                    $"Added marker: strLatCoordinate: {locationCoord.strLat} / strLngCoordinate:{locationCoord.strLng}");
            }

            // Update viewing rectangle if needed
            dblLat = double.Parse(s: locationCoord.strLat,
                provider: CultureInfo.InvariantCulture);
            dblLng = double.Parse(s: locationCoord.strLng,
                provider: CultureInfo.InvariantCulture);

            dblMinLat = GetMinLatitude(dLat: dblLat);
            dblMaxLat = GetMaxLatitude(dLat: dblLat);
            dblMinLng = GetMinLongitude(dLng: dblLng);
            dblMaxLng = GetMaxLongitude(dLng: dblLng);
        }

        string BuildDestinationPolyLineStr(string multiCoordsDefaultStr)
        {
            // for each (numbered) destination group...
            for (int dictDestinationCounter = 0;
                 dictDestinationCounter < dictDestinations.Count;
                 dictDestinationCounter++)
            {
                string multiCoordsListStr = "";
                string multiCoordsNum = dictDestinationCounter.ToString();
                string multiCoordsStr = multiCoordsDefaultStr.Replace(
                    oldValue: "#multiCoordsNum#",
                    newValue: $"multiCoords{multiCoordsNum}");
                foreach (string gpsCoord in dictDestinations
                                           .ElementAt(index: dictDestinationCounter)
                                           .Value)
                {
                    multiCoordsListStr += $"{gpsCoord},";
                }

                multiCoordsListStr += dictDestinations
                                     .ElementAt(index: dictDestinationCounter)
                                     .Key;

                multiCoordsStr = multiCoordsStr.Replace(
                    oldValue: "#multiCoordsList#", newValue: multiCoordsListStr);
                showDestinationPolyLineStr += multiCoordsStr;
            }

            return showDestinationPolyLineStr;
        }
    }

    /// <summary>
    /// Calculates the field of view (FOV) line and cone based on the provided GPS coordinates, image direction, and
    /// focal length information, and generates JavaScript code snippets for visualizing these elements on a map.
    /// </summary>
    /// <param name="createPointsStr">A reference to a string that will be populated with JavaScript code for creating map points representing the FOV
    /// origin and target.</param>
    /// <param name="showLinesStr">A reference to a string that will be populated with JavaScript code for displaying a line between the FOV origin
    /// and target points on the map.</param>
    /// <param name="showPointsStr">A reference to a string that will be populated with JavaScript code for rendering the FOV points on the map.</param>
    /// <param name="showFOVStr">A reference to a string that will be populated with JavaScript code for displaying the FOV polygon or triangle
    /// on the map, if sufficient focal length information is available.</param>
    /// <param name="directoryElement">An instance of DirectoryElement containing the GPS coordinates, focal length, and other metadata required for
    /// FOV calculation.</param>
    /// <param name="imgDirection">The image direction in degrees, representing the compass heading of the image. If null, FOV calculation is not
    /// performed.</param>
    private static void CalculateFOVLineAndCone(
        ref string createPointsStr,
        ref string showLinesStr,
        ref string showPointsStr,
        ref string showFOVStr,
        DirectoryElement directoryElement,
        double? imgDirection)
    {
        double? GPSLatitude = directoryElement.GetAttributeValue<double>(
            attribute: ElementAttribute.GPSLatitude,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.GPSLatitude),
            notFoundValue: null);

        double? GPSLongitude = directoryElement.GetAttributeValue<double>(
            attribute: ElementAttribute.GPSLongitude,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.GPSLongitude),
            notFoundValue: null);

        string GPSLatitudeStr = directoryElement.GetAttributeValueAsString(
            attribute: ElementAttribute.GPSLatitude,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.GPSLatitude),
            notFoundValue: null);

        string? GPSLongitudeStr = directoryElement.GetAttributeValueAsString(
            attribute: ElementAttribute.GPSLongitude,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.GPSLongitude),
            notFoundValue: null);

        double? FocalLength = directoryElement.GetAttributeValue<double>(
            attribute: ElementAttribute.FocalLength,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.FocalLength),
            notFoundValue: 50);

        double? FocalLengthIn35mmFormat = directoryElement.GetAttributeValue<double>(
            attribute: ElementAttribute.FocalLengthIn35mmFormat,
            version: directoryElement.GetMaxAttributeVersion(
                attribute: ElementAttribute.FocalLengthIn35mmFormat),
            notFoundValue: 50);

        if (imgDirection != null
            && GPSLatitude != null
            && GPSLongitude != null)
        {
            // this is for the line
            (double, double) targetCoordinates =
                    GeoCalculations.CalculateTargetCoordinates(
                        startLatitude: (double)GPSLatitude,
                        startLongitude: (double)GPSLongitude,
                        gpsImgDirection: (double)imgDirection,
                        distance: 10)
                ;

            // this is for the FOV cone
            createPointsStr = string.Format(format: """
                                                        /* Create points */
                                                        let points = [
                                                            {{
                                                                type: 'point',
                                                                coordinates: L.latLng({0}),
                                                                color: '#27ae60',
                                                                priority: 1,
                                                            }},
                                                            {{
                                                                type: 'point',
                                                                coordinates: L.latLng({1}),
                                                                color: '#f44334',
                                                                priority: 2,
                                                            }},
                                                        ];
                                                        """,
                arg0: $"{GPSLatitudeStr},{GPSLongitudeStr}",
                arg1: $"{targetCoordinates.Item1
                                          .ToString(
                                               provider: CultureInfo
                                                  .InvariantCulture)
                                          .Replace(
                                               oldChar: ',',
                                               newChar: '.')},{targetCoordinates.Item2
                                              .ToString(
                                                   provider: CultureInfo
                                                      .InvariantCulture)
                                              .Replace(
                                                   oldChar: ',',
                                                   newChar: '.')}");

            showLinesStr = """
                               /* Show lines */
                               const line = points.map(point => point.coordinates);
                               L.polyline(line, {color: '#178a00'}).addTo(map);
                               """;

            showPointsStr = """
                                /* Show points */
                                points.sort((a, b) => a.priority - b.priority);

                                points.forEach(point => {
                                	switch (point.type) {
                                		case 'point':
                                			L.circleMarker(point.coordinates, {
                                				radius: 8,
                                				fillColor: point.color,
                                				fillOpacity: 1,
                                				color: '#fff',
                                				weight: 3,
                                			}).addTo(map);
                                			break;
                                
                                	}
                                });
                                """;

            if (FocalLength != null &&
                FocalLengthIn35mmFormat != null)
            {
                (List<(double, double)>, List<(double, double)>) FOVCoordinates =
                        GeoCalculations
                           .CalculateFovCoordinatesFromSensorSize(
                                startLatitude: (double)GPSLatitude,
                                startLongitude: (double)GPSLongitude,
                                gpsImgDirection: (double)imgDirection,
                                sensorSize: GeoCalculations
                                   .EstimateSensorSize(
                                        focalLength: (double)FocalLength,
                                        focalLengthIn35mmFilm:
                                        (double)FocalLengthIn35mmFormat),
                                focalLength: (double)FocalLength,
                                distance: 1)
                    ;
                showFOVStr = string.Format(format: """
                                                       /* Show polygon/triangle */
                                                       var polygon = L.polygon([
                                                           [{0}],
                                                           [{1}],
                                                           [{2}]
                                                       ]).addTo(map);
                                                       """,
                    arg0: $"{GPSLatitudeStr},{GPSLongitudeStr}",
                    arg1: GeoCalculations
                       .ConvertFOVCoordListsToString(sourceList: FOVCoordinates.Item1),
                    arg2: GeoCalculations
                       .ConvertFOVCoordListsToString(sourceList: FOVCoordinates.Item2));
            }
        }
    }

    /// <summary>
    ///     Initialises the map in the app and browses to the default or last-used location.
    /// </summary>
    /// <returns></returns>
    private async Task InitialiseWebView()
    {
        Log.Info(message: "Starting");

        // Create Browser Connection
        try
        {
            // silly thing dumps the folder by default right into Program Files where it can't write further due to permission issues
            // need to move it elsewhere.
            Log.Trace(message: "await CoreWebView2Environment");
            CoreWebView2Environment c2Wv = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: Path.GetTempPath(),
                options: new CoreWebView2EnvironmentOptions(
                    additionalBrowserArguments: null, language: "en"));
            await wbv_MapArea.EnsureCoreWebView2Async(environment: c2Wv);
            // 1. Set a filter so we only intercept OSM tile requests (saves performance)
            wbv_MapArea.CoreWebView2.AddWebResourceRequestedFilter(
                uri: "https://*.tile.openstreetmap.org/*",
                Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.Image
            );
            // ... and the OSM-run search services used by the map's search box. Their usage policies ask for
            // an identifying Referer, and a page loaded via NavigateToString has none.
            foreach (string searchUri in new[]
                     {
                         "https://nominatim.openstreetmap.org/*",
                         "https://photon.komoot.io/*"
                     })
            {
                wbv_MapArea.CoreWebView2.AddWebResourceRequestedFilter(
                    uri: searchUri,
                    Microsoft.Web.WebView2.Core.CoreWebView2WebResourceContext.All
                );
            }

            // 2. Handle the request
            wbv_MapArea.CoreWebView2.WebResourceRequested += (object sender, CoreWebView2WebResourceRequestedEventArgs args) =>
            {
                // Check if the header already exists; if so, remove it to avoid duplicates
                CoreWebView2HttpRequestHeaders headers = args.Request.Headers;

                // Force the Referer header
                headers.SetHeader(name: "Referer", value: "https://www.geotagninja.com/");
            };
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Error: {ex.Message}");
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewEnsureCoreWebView2Async",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);
        }

        // Initialize WebView
        try
        {
            if (wbv_MapArea.CoreWebView2 != null)
            {
                Log.Trace(message: "CoreWebView2.Settings.IsWebMessageEnabled");
                wbv_MapArea.CoreWebView2.Settings.IsWebMessageEnabled = true;
            }
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Error: {ex.Message}");
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewIsWebMessageEnabled",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);

        }

        // read the "map.html" file.
        try
        {
            Log.Trace(message: "Read map.html file");
            _mapHtmlTemplateCode = File.ReadAllText(
                path: Path.Combine(path1: HelperVariables.ResourcesFolderPath,
                    path2: "map.html"));
            Log.Trace(message: "Read map.html file OK");
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Read map.html file - Error: {ex.Message}");
            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewReadHTMLFile",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                    ) +
                    Environment.NewLine + $"{ex.Message}",
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);
        }

        // read the "leaflet.polylineDecorator.js" file.
        // NB: this is inlined into the HTML (rather than loaded via <script src>) because
        // wbv_MapArea.NavigateToString() gives the document a null/about:blank origin, so a
        // relative local file path never resolves and the script silently fails to load.
        try
        {
            Log.Trace(message: "Read leaflet.polylineDecorator.js file");
            _polylineDecoratorScriptCode = File.ReadAllText(
                path: Path.Combine(path1: HelperVariables.ResourcesFolderPath,
                    path2: "leaflet.polylineDecorator.js"));
            Log.Trace(message: "Read leaflet.polylineDecorator.js file OK");
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Read leaflet.polylineDecorator.js file - Error: {ex.Message}");
            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewReadHTMLFile",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                    ) +
                    Environment.NewLine + $"{ex.Message}",
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);
        }

        // Get the GeoNames username (the map search tries GeoNames first)
        if (string.IsNullOrEmpty(value: HelperVariables.UserSettingGeoNamesUserName))
        {
            HelperVariables.UserSettingGeoNamesUserName =
                ApplicationSettings.DataReadSQLiteSettings(
                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                    settingTabPage: "tpg_Application",
                    settingId: "tbx_GeoNames_UserName",
                    returnBlankIfNull: true);
            Log.Trace(message: "UserSettingGeoNamesUserName obtained from SQLite OK");
        }

        // Get the ArcGis API Key (dormant - only used if the ArcGIS provider in map.html is re-enabled)
        if (string.IsNullOrEmpty(value: HelperVariables.UserSettingArcGisApiKey))
        {
            HelperVariables.UserSettingArcGisApiKey =
                ApplicationSettings.DataReadSQLiteSettings(
                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                    settingTabPage: "tpg_Application",
                    settingId: "tbx_ARCGIS_APIKey",
                    returnBlankIfNull: true);
            Log.Trace(message: "UserSettingArcGisApiKey obtained from SQLite OK");
        }

        // Parse coords from lat/lng text box
        (string LatCoordinate, string LngCoordinate) = ParseLatLngTextBox();

        // Set up replacements
        IDictionary<string, string> htmlReplacements = new Dictionary<string, string>();
        htmlReplacements.Add(key: "replaceLat", value: LatCoordinate);
        htmlReplacements.Add(key: "replaceLng", value: LngCoordinate);

        // Show on Map
        UpdateWebView(replacements: htmlReplacements);

        // Set up event handler for clicks in map
        try
        {
            Log.Trace(message: "wbv_MapArea.WebMessageReceived");
            wbv_MapArea.WebMessageReceived += wbv_MapArea_WebMessageReceived;
        }
        catch (Exception ex)
        {
            Log.Fatal(message: $"Error:{ex.Message}");

            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorInitializeWebViewWebMessageReceived",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                    ) +
                    Environment.NewLine + $"{ex.Message}",
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);
        }
    }

    #endregion

    #region File (that is, the "File" menu tree)

    /// <summary>
    /// Handles the Save All command from the File menu, saving all modified files asynchronously.
    /// </summary>
    /// <remarks>This method waits for any ongoing file updates or save operations to complete before
    /// proceeding. All modified files are saved, and any current selections in the file list are cleared. The operation
    /// is performed asynchronously to avoid blocking the UI thread.</remarks>
    /// <param name="sender">The source of the event, typically the menu item that was clicked.</param>
    /// <param name="e">An EventArgs instance containing event data.</param>
    private async void tmi_File_SaveAll_Click(object sender,
                                              EventArgs e)
    {
        // i think having an Item active can cause a lock on it
        while (FileLocking.FileListBeingUpdated ||
               FileLocking.FilesAreBeingSaved)
        {
            await Task.Delay(millisecondsDelay: 10);
        }

        lvw_FileList.SelectedItems.Clear();
        // also the problem here is that the exiftoolAsync can still be running and locking the file.

        HashSet<string> distinctGUIDs = FrmMainApp.DirectoryElements.FindDirtyElements();
        await WriteSaveToFile.ExifWriteExifToFile(distinctGUIDs: distinctGUIDs);

        FileLocking.FilesAreBeingSaved = false;
    }

    /// <summary>
    /// Handles the click event for saving selected files in the file list. Initiates the process to write updated
    /// metadata to the selected files after ensuring no conflicting file operations are in progress.
    /// </summary>
    /// <remarks>This method waits for any ongoing file updates or save operations to complete before
    /// proceeding. Only files represented by selected items in the file list are processed. If external processes are
    /// locking files, saving may be delayed until those locks are released.</remarks>
    /// <param name="sender">The source of the event, typically the menu item that was clicked.</param>
    /// <param name="e">An EventArgs instance containing event data.</param>
    private async void tmi_File_SaveSelected_Click(object sender, EventArgs e)
    {
        while (FileLocking.FileListBeingUpdated ||
               FileLocking.FilesAreBeingSaved)
        {
            await Task.Delay(millisecondsDelay: 10);
        }

        // also the problem here is that the exiftoolAsync can still be running and locking the file.

        List<DirectoryElement> directoryElements = [];
        foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
        {
            if ((lvi.Tag as DirectoryElement) == null)
            {
                continue;
            }

            DirectoryElement itemDe = (DirectoryElement)lvi.Tag;
            if (itemDe.Type == DirectoryElement.ElementType.File)
            {
                directoryElements.Add(itemDe);
            }
        }
        HashSet<string> distinctGUIDs = FrmMainApp.DirectoryElements.FindDirtyElements(optionalListOfDEs: directoryElements);
        await WriteSaveToFile.ExifWriteExifToFile(distinctGUIDs: distinctGUIDs);

        FileLocking.FilesAreBeingSaved = false;
    }

    /// <summary>
    ///     Handles the tmi_File_EditFiles_Click event -> opens the File Edit Form
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_File_EditFiles_Click(object sender,
                                          EventArgs e)
    {
        filesToEditGUIDStringList.Clear();

        ListView lvw = lvw_FileList;
        foreach (ListViewItem lvi in lvw.SelectedItems)
        {
            DirectoryElement directoryElement =
                lvi.Tag as DirectoryElement;

            filesToEditGUIDStringList.Add(
                item: directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GUID,
                    version: DirectoryElement.AttributeVersion
                                             .Original, // GUIDs don't change
                    notFoundValue: null,
                    context: ValueFormatContext.Display));
        }

        EditFileFormLauncher.ShowFrmEditFileData();
    }

    /// <summary>
    ///     Handles the tmi_File_CopyGeoData_Click event -> triggers ListViewCopyGeoData
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_File_CopyGeoData_Click(object sender,
                                            EventArgs e)
    {
        FileListViewCopyPaste.ListViewCopyGeoData();
    }

    /// <summary>
    ///     Handles the tmi_File_PasteGeoData_Click event -> triggers ListViewPasteGeoData
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_File_PasteGeoData_Click(object sender,
                                             EventArgs e)
    {
        FileListViewCopyPaste.ListViewPasteGeoData();
    }

    /// <summary>
    /// Open the GPX import/export dialog after verifying metadata is ready and, when in flat mode, obtaining user
    /// confirmation.
    /// </summary>
    /// <remarks>Returns without action if metadata is not ready. When running in flat mode, prompts the user before
    /// proceeding. Creates and shows the FrmImportExportGpx dialog with localized text.</remarks>
    /// <param name="sender">The event source.</param>
    /// <param name="e">Event arguments.</param>
    private void tmi_File_ImportExportGPX_Click(object sender,
                                                EventArgs e)
    {
        // Disallow running while parsing is still in progress
        if (!EnsureMetadataIsReadyAndWarnUserIfNot())
        {
            return;
        }

        // Warn user that this is a bad idea in flatmode.
        if (!FlatMode ||
            (FlatMode && Themer.ShowMessageBoxWithResult(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmMainApp_QuestionRunImportExportInFlatMode",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: MessageBoxIcon.Question,
            buttons: MessageBoxButtons.YesNo)
            == DialogResult.Yes))
        {
            FrmImportExportGpx = new FrmImportExportGpx
            {
                Text = HelperControlAndMessageBoxHandling.ReturnControlText(
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Form,
                    controlName: "FrmImportExportGpx"
                )
            };
            _ = FrmImportExportGpx.ShowDialog();
        }
    }

    /// <summary>
    ///     Handles the tmi_File_Quit_Click event -> cleans the user-folder then quits the app
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_File_Quit_Click(object sender,
                                     EventArgs e)
    {
        Operators.FsoCleanUpUserFolder();
        Application.Exit();
    }

    /// <summary>
    ///     Fires if FlatMode is on and the folder is being changed/refreshed.
    /// </summary>
    /// <returns></returns>
    private bool AskIfUserWantsToDisableFlatMode()
    {
        return Themer.ShowMessageBoxWithResult(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmMainApp_QuestionDisableFlatMode",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: MessageBoxIcon.Question,
            buttons: MessageBoxButtons.YesNo)
            == DialogResult.Yes;
    }

    private void tmi_File_FlatMode_Click(object sender,
                                                        EventArgs e)
    {
        FlatMode = !FlatMode;
        _ignoreFlatMode = true;
        tsb_Refresh_lvwFileList.PerformClick();
        _ignoreFlatMode = false;
    }

    #endregion

    #region Edit (that is, the "Edit" menu item)

    /// <summary>
    /// Handles the Select All command from the Edit menu, selecting all items in the file list view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the Edit menu item that was clicked.</param>
    /// <param name="e">An <see cref="EventArgs"/> object that contains the event data.</param>
    private void tmi_Edit_SelectAll_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectAllItems();
    }

    /// <summary>
    /// Handles the Click event for the 'Select None' menu item, clearing any selection in the file list view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the 'Select None' menu item.</param>
    /// <param name="e">An EventArgs instance containing event data.</param>
    private void tmi_Edit_SelectNone_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectNoItems();
    }

    /// <summary>
    /// Handles the click event for the Invert Selection menu item, inverting the selection of items in the file list
    /// view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the Invert Selection menu item.</param>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    private void tmi_Edit_InvertSelection_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectInverseItems();
    }

    #endregion

    #region Debug (that is, the "Debug" menu item)
    private void tmi_Debug_CustomiseWinformControls_Click(object sender, EventArgs e)
    {
        FrmCustomiseFormControls frmCustomiseFormControls = new();
        frmCustomiseFormControls.SetCustomiseControls(Controls);
        frmCustomiseFormControls.Show();
    }
    #endregion

    #region FrmMainApp's TaskBar Stuff

    /// <summary>
    ///     Handles the tsb_Refresh_lvwFileList_Click event -> checks if there is anything in the write-Q
    ///     ... then cleans up the user-folder and triggers lvw_FileList_LoadOrUpdate
    ///     Also checks if FlatMode is on and asks the user if they want to turn it off.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void tsb_Refresh_lvwFileList_Click(object sender,
                                                     EventArgs e)
    {
        Log.Info(message: "Starting");
        CancelActiveOperations(); // Kill the old one
        _cts = new CancellationTokenSource(); // Create the new one
        _ = _cts.Token;

        CurrentFolder ??= Path.GetFullPath(path: tbx_FolderName.Text);
        try
        {
            string CurrentFoldersParent = Operators.FsoGetParent(path: CurrentFolder);
        }
        catch
        {
            _ = StringOperations.Coalesce(
                Directory.GetDirectoryRoot(path: CurrentFolder)
              , "C:"
            );
        }

        if (lvw_FileList.SelectedItems.Count > 0)
        {
            lvw_FileList.LastScrollDict[CurrentFolder.TrimEnd('\\')] = lvw_FileList.SelectedItems[0].Tag as DirectoryElement;
        }
        HelperVariables.OperationChangeFolderIsOkay = false;
        if (FlatMode && !_ignoreFlatMode)
        {
            FlatMode = !AskIfUserWantsToDisableFlatMode();
        }

        await Operators
           .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
        if (HelperVariables.OperationChangeFolderIsOkay)
        {
            if (!Program.CollectionModeEnabled)
            {
                if (Directory.Exists(path: tbx_FolderName.Text))
                {
                    if (!tbx_FolderName.Text.EndsWith(value: "\\"))
                    {
                        tbx_FolderName.Text += "\\";
                    }

                    try
                    {
                        lvw_FileList.ClearData();
                        // DirectoryElements.Clear();
                        Operators.FsoCleanUpUserFolder();
                        FolderName = tbx_FolderName.Text;
                        await lvw_FileList_LoadOrUpdate();
                    }
                    catch (Exception ex)
                    {
                        ShowInvalidFolderMessage(exceptionMessage: ex.Message);
                    }
                }
                else if (tbx_FolderName.Text == Environment.SpecialFolder.MyComputer.ToString())
                {
                    await lvw_FileList_LoadOrUpdate();
                }

                else
                {
                    ShowInvalidFolderMessage();
                }
            }
            else
            {
                await lvw_FileList_LoadOrUpdate();
            }
        }

        void ShowInvalidFolderMessage(string exceptionMessage = "")
        {
            if (!string.IsNullOrEmpty(value: exceptionMessage))
            {
                ThemeHelper.ShowMessageBox(message: exceptionMessage);
            }

            string CurrentFoldersParent;
            try
            {
                CurrentFoldersParent =
                    Operators.FsoGetParent(path: CurrentFolder);
            }
            catch
            {
                CurrentFoldersParent = StringOperations.Coalesce(
                    Directory.GetDirectoryRoot(path: CurrentFolder)
                  , "C:"
                );
            }

            DialogResult dialogResult =
                Themer.ShowMessageBoxWithResult(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_FrmMainApp_ErrorInvalidFolder",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Question,
                    buttons: MessageBoxButtons.YesNo);

            if (dialogResult == DialogResult.Yes)
            {
                tbx_FolderName.Text = @"C:\";
                tbx_FolderName.Select();
                SendKeys.Send(keys: "{ENTER}");
            }
            else
            {
                if (Directory.Exists(path: CurrentFolder))
                {
                    tbx_FolderName.Text = CurrentFolder;
                    tbx_FolderName.Select();
                    SendKeys.Send(keys: "{ENTER}");
                    tsb_Refresh_lvwFileList_Click(sender: null, e: null);
                }
                else if (Directory.Exists(path: CurrentFoldersParent))
                {
                    tbx_FolderName.Text = CurrentFoldersParent;
                    tbx_FolderName.Select();
                    SendKeys.Send(keys: "{ENTER}");
                    tsb_Refresh_lvwFileList_Click(sender: null, e: null);
                }
            }
        }
    }

    /// <summary>
    ///     Performs a pull of Toponomy & Altitude info for all of the selected files.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void tsb_GetAllFromWeb_Click(object sender,
                                               EventArgs e)
    {
        HelperVariables.OperationAPIReturnedOKResponse = true;
        _StopProcessingRows = false;
        FrmMainApp frmMainAppInstance = FrmMainApp.Instance;
        if (frmMainAppInstance != null)
        {
            ListView lvw = frmMainAppInstance.lvw_FileList;
            if (lvw.SelectedItems.Count > 0)
            {
                foreach (ListViewItem lvi in
                         frmMainAppInstance.lvw_FileList.SelectedItems)
                {
                    DirectoryElement dirElemFileToModify = lvi.Tag as DirectoryElement;
                    // don't do folders...
                    if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
                    {
                        string fileNameWithoutPath =
                            dirElemFileToModify.ItemNameWithoutPath;

                        // check it's not in the read-queue.
                        while (FileLocking.GenericLockCheckLockFile(
                                   fileNameWithoutPath: fileNameWithoutPath))
                        {
                            // ReSharper disable once MethodSupportsCancellation
                            await Task.Delay(millisecondsDelay: 10);
                        }

                        string strGpsLatitude = lvi.SubItems[
                                                        index: lvw
                                                              .Columns[
                                                                   key: HelperVariables.COL_NAME_PREFIX +
                                                                        FileListColumns
                                                                           .GPS_LATITUDE]
                                                              .Index]
                                                   .Text.ToString(
                                                        provider: CultureInfo
                                                           .InvariantCulture);
                        string strGpsLongitude = lvi.SubItems[
                                                         index: lvw
                                                               .Columns[
                                                                    key: HelperVariables.COL_NAME_PREFIX +
                                                                         FileListColumns
                                                                            .GPS_LONGITUDE]
                                                               .Index]
                                                    .Text.ToString(
                                                         provider: CultureInfo
                                                            .InvariantCulture);
                        if (double.TryParse(s: strGpsLatitude,
                                style: NumberStyles.Any,
                                provider: CultureInfo.InvariantCulture,
                                result: out double _) &&
                            double.TryParse(s: strGpsLongitude,
                                style: NumberStyles.Any,
                                provider: CultureInfo.InvariantCulture,
                                result: out double _))
                        {
                            lvw_FileList_UpdateTagsFromWeb(
                                strGPSLatitude: strGpsLatitude,
                                strGPSLongitude: strGpsLongitude, lvi: lvi);
                        }
                    }
                }
            }
        }

        //done
        HandlerUpdateLabelText(label: lbl_ParseProgress, text: "");
    }

    /// <summary>
    ///     Generally similar to the above.(btn_Refresh_lvwFileList_Click)
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void btn_ts_Refresh_lvwFileList_Click(object sender,
                                                        EventArgs e)
    {
        Log.Info(message: "Starting");

        HelperVariables.OperationChangeFolderIsOkay = false;
        await Operators
           .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
        Log.Trace(message: $"OperationChangeFolderIsOkay: {HelperVariables.OperationChangeFolderIsOkay}");

        if (HelperVariables.OperationChangeFolderIsOkay)
        {
            tsb_Refresh_lvwFileList_Click(sender: this, e: EventArgs.Empty);
        }
    }

    /// <summary>
    ///     Handles the btn_OneFolderUp_Click event -> Ensures the write-Q is emtpy, that the parent folder exists and
    ///     ... if all's well then moves folder. On error moves to C:\
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void btn_OneFolderUp_Click(object sender,
                                             EventArgs e)
    {
        Log.Info(message: "Starting");

        HelperVariables.OperationChangeFolderIsOkay = false;
        await Operators
           .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
        Log.Trace(message: $"OperationChangeFolderIsOkay: {HelperVariables.OperationChangeFolderIsOkay}");

        if (HelperVariables.OperationChangeFolderIsOkay)
        {
            // this is a bit derp but alas
            if (tbx_FolderName.Text.EndsWith(value: "\\"))
            {
                string tmpStrParent;
                try
                {
                    tmpStrParent =
                        Operators.FsoGetParent(path: tbx_FolderName.Text);
                }
                catch
                {
                    tmpStrParent = StringOperations.Coalesce(
                        Directory.GetDirectoryRoot(path: tbx_FolderName.Text)
                      , "C:"
                    );
                }

                string tmpStrRoot = StringOperations.Coalesce(
        Directory.GetDirectoryRoot(path: tbx_FolderName.Text),
        "C:"
    );
                // After the load, the parent shows the folder we have just left selected and scrolled into view
                // (lvw_FileList_LoadOrUpdate restores from LastScrollDict). Set here rather than relying on the
                // selection saved when entering: that is only stored on some paths (CurrentFolder is not kept up to
                // date by Enter / Backspace) and not at all when the folder was typed in or opened at start-up.
                string leftFolder = tbx_FolderName.Text.TrimEnd('\\');
                string newFolder = StringOperations.Coalesce(tmpStrParent, tmpStrRoot);
                if (leftFolder.Length > 0 &&
                    !string.Equals(a: leftFolder, b: newFolder.TrimEnd('\\'), comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    lvw_FileList.LastScrollDict[newFolder.TrimEnd('\\')] = new DirectoryElement(
                        itemNameWithoutPath: Path.GetFileName(path: leftFolder),
                        type: DirectoryElement.ElementType.SubDirectory,
                        fileNameWithPath: leftFolder);
                }

                tbx_FolderName.Text = newFolder;
            }

            Application.DoEvents();
            FolderName = tbx_FolderName.Text;

            Log.Trace(message: $"FolderName: {FolderName}");

            btn_ts_Refresh_lvwFileList_Click(sender: this, e: EventArgs.Empty);
        }
    }

    /// <summary>
    ///     Handles the tsb_EditFile_Click event -> shows the Edit File Form
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tsb_EditFile_Click(object sender,
                                    EventArgs e)
    {
        filesToEditGUIDStringList.Clear();

        ListView lvw = lvw_FileList;

        foreach (ListViewItem lvi in lvw.SelectedItems)
        {
            DirectoryElement directoryElement = lvi.Tag as DirectoryElement;

            filesToEditGUIDStringList.Add(
                item: directoryElement.GetAttributeValueAsString(
                    attribute: ElementAttribute.GUID,
                    version: DirectoryElement.AttributeVersion
                                                .Original, // GUIDs don't change
                    notFoundValue: null,
                    context: ValueFormatContext.Display));
        }

        EditFileFormLauncher.ShowFrmEditFileData();
    }

    /// <summary>
    ///     Handles the tsb_RemoveGeoData_Click event -> calls HelperStatic.ExifRemoveLocationData to remove GeoData from all
    ///     selected files
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void tsb_RemoveGeoData_Click(object sender,
                                           EventArgs e)
    {
        try
        {
            // if user is impatient and hammer-spams the button it could create a very long queue of nothing-useful.
            if (!RemoveGeoDataIsRunning)
            {
                RemoveGeoDataIsRunning = true;

                List<DirectoryElement> directoryElements = [];
                FileLocking.FileListBeingUpdated = true;
                FrmMainApp.RemoveGeoDataIsRunning = true;

                DataPointInteractions.NotifyIfKeywordsWillRemain(
                    directoryElements: lvw_FileList.SelectedItems.Cast<ListViewItem>()
                                                   .Select(selector: item => item.Tag as DirectoryElement)
                                                   .Where(predicate: element => element != null));

                foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
                {
                    DirectoryElement dirElemFileToModify = lvi.Tag as DirectoryElement;

                    while (FileLocking.GenericLockCheckLockFile(
                                       fileNameWithoutPath: dirElemFileToModify.ItemNameWithoutPath))
                    {
                        await Task.Delay(millisecondsDelay: 10);
                    }

                    // then put a blocker on
                    FileLocking.GenericLockLockFile(
                        fileNameWithoutPath: dirElemFileToModify.ItemNameWithoutPath);

                    await DataPointInteractions.ExifRemoveLocationData(
                     dirElemFileToModify: dirElemFileToModify,
                     attributeVersion: DirectoryElement.AttributeVersion.Stage3ReadyToWrite);

                    FileLocking.GenericLockUnLockFile(
                               fileNameWithoutPath: dirElemFileToModify.ItemNameWithoutPath);

                    await FileListViewReadWrite
                              .ListViewUpdateRowFromDEStage3ReadyToWrite(dirElemFileToModify: dirElemFileToModify);
                }
                FileLocking.FileListBeingUpdated = false;
                RemoveGeoDataIsRunning = false;
                RemoveCachedData(displayMessage: false); // remove cache. otherwise the app will report silly things.
                FileListViewReadWrite.ListViewCountItemsWithGeoData();
            }
        }
        catch (Exception ex)
        {
            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorRemoveGeoDataFailed",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                    ) +
                    Environment.NewLine + $"{ex.Message}",
                icon: MessageBoxIcon.Error,
                buttons: MessageBoxButtons.OK);
        }
    }
    /// <summary>
    ///     Handles the tsb_ImportGPX_Click event -> shows the FrmImportExportGpx Form on its Import tab
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tsb_ImportGPX_Click(object sender,
                                     EventArgs e)
    {
        ShowImportExportFromToolbar(tabName: "tpg_ImportExport_Import");
    }

    /// <summary>
    ///     Handles the tsb_ExportGPX_Click event -> shows the FrmImportExportGpx Form on its Export tab
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tsb_ExportGPX_Click(object sender,
                                     EventArgs e)
    {
        ShowImportExportFromToolbar(tabName: "tpg_ImportExport_Export");
    }

    /// <summary>
    ///     Shows the FrmImportExportGpx Form on the requested tab, provided at least one file is selected.
    /// </summary>
    /// <param name="tabName">Name of the TabPage to open: tpg_ImportExport_Import or tpg_ImportExport_Export</param>
    private void ShowImportExportFromToolbar(string tabName)
    {
        bool validFilesToImport = false;
        foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
        {
            DirectoryElement dirElemFileToModify =
                lvi.Tag as DirectoryElement;
            if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
            {
                validFilesToImport = true;
                break;
            }
        }

        if (validFilesToImport)
        {
            FrmImportExportGpx frmImportGpx = new()
            {
                StartPosition = FormStartPosition.CenterScreen
            };
            frmImportGpx.SelectTab(tabName: tabName);
            _ = frmImportGpx.ShowDialog();
        }
        else
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmImportExportGpx_NoFileSelected",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
        }
    }

    /// <summary>
    ///     Handles various keypress events. -> currently for tbx_FolderName when pressing Enter it will move to the folder
    ///     ... if value is a folder subject to the usual "move folder" requirements.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void tbx_FolderName_KeyDown(object sender,
                                              KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            HelperVariables.OperationChangeFolderIsOkay = false;
            await Operators
               .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
            if (HelperVariables.OperationChangeFolderIsOkay)
            {
                btn_ts_Refresh_lvwFileList_Click(sender: this, e: new EventArgs());
            }
        }
    }

    /// <summary>
    ///     This handles the event when the user clicks into the textbox -> current value gets selected.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tbx_FolderName_Enter(object sender,
                                      EventArgs e)
    {
        tbx_FolderName.SelectAll();
    }

    /// <summary>
    ///     Handles the tsb_SaveFiles_Click event -> triggers ExifWriteExifToFile
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void tsb_SaveFiles_Click(object sender,
                                           EventArgs e)
    {
        while (FileLocking.FileListBeingUpdated ||
               FileLocking.FilesAreBeingSaved)
        {
            await Task.Delay(millisecondsDelay: 10);
        }

        // i think having an Item active can cause a lock on it
        lvw_FileList.SelectedItems.Clear();
        // also the problem here is that the exiftoolAsync can still be running and locking the file.

        HashSet<string> distinctGUIDs = FrmMainApp.DirectoryElements.FindDirtyElements();
        await WriteSaveToFile.ExifWriteExifToFile(distinctGUIDs: distinctGUIDs);

        FileLocking.FilesAreBeingSaved = false;
        //DtFileDataToWriteStage3ReadyToWrite.Rows.Clear();
    }

    #endregion

    #region lvw_FileList Interaction

    /// <summary>
    ///     Pulls data from the various APIs and fills up the listView
    /// </summary>
    /// <param name="strGPSLatitude">Latitude as string</param>
    /// <param name="strGPSLongitude">Longitude as string</param>
    /// <param name="lvi">ListViewItem in the the main grid</param>
    private void lvw_FileList_UpdateTagsFromWeb(string strGPSLatitude,
                                                string strGPSLongitude,
                                                ListViewItem lvi)
    {
        if (!_StopProcessingRows)
        {
            DirectoryElement dirElemFileToModify =
                lvi.Tag as DirectoryElement;
            string fileNameWithoutPath = dirElemFileToModify.ItemNameWithoutPath;

            HelperVariables.CurrentAltitudeAsString = null;
            HelperVariables.CurrentAltitudeAsString = lvw_FileList
                                             .FindItemWithText(text: fileNameWithoutPath)
                                             .SubItems[
                                                  index: lvw_FileList
                                                        .Columns[
                                                             key: HelperVariables.COL_NAME_PREFIX +
                                                                  FileListColumns.GPS_ALTITUDE]
                                                        .Index]
                                             .Text.ToString(
                                                  provider: CultureInfo.InvariantCulture);

            DataTable dtToponomy =
                ReadExifData.DTFromAPIExifGetToponomyFromWebOrSQL(
                    lat: strGPSLatitude,
                    lng: strGPSLongitude,
                    fileNameWithoutPath: fileNameWithoutPath);
            if (dtToponomy.Rows.Count > 0)
            {
                // Send off to the local datatable
                // since we _are_ reading from dtTopoomy the columns should be standardised
                List<(ElementAttribute attribute, string toponomyOverwriteVal)>
                    toponomyOverwrites =
                    [
                        (ElementAttribute.CountryCode, dtToponomy.Rows[index: 0][
                            columnName: ToponomyColumns.DefaultEnglishNamesToColumnHeaders[
                                ReadExifData.GetToponomyDataColumnName(DefaultColumnNamesFromElementAttributesForFileEditing.CountryCode, true)]].ToString()),
                        (ElementAttribute.Country, dtToponomy.Rows[index: 0][
                            columnName: ToponomyColumns.DefaultEnglishNamesToColumnHeaders[
                                ReadExifData.GetToponomyDataColumnName(DefaultColumnNamesFromElementAttributesForFileEditing.Country, true)]].ToString())
                    ];

                // there's only four in there.
                foreach (ElementAttribute attribute in CustomRulesMetadata.ToponomyReplaces())
                {
                    string colName = attribute switch
                    {
                        ElementAttribute.City => "clh_City",
                        ElementAttribute.State => "clh_State",
                        ElementAttribute.Sublocation => "clh_Sublocation",
                        ElementAttribute.GPSAltitude => "clh_GPSAltitude",
                        _ => throw new NotImplementedException(),
                    };

                    string settingVal = ReadExifData.ReplaceBlankToponomy(
                        settingId: attribute,
                        settingValue: dtToponomy.Rows[index: 0][columnName: colName]
                                                .ToString());
                    toponomyOverwrites.Add(item: (attribute, settingVal));
                }

                // timeZone is a bit special but that's just how we all love it....not.
                string TZ = dtToponomy.Rows[index: 0][columnName:
                    ToponomyColumns.DefaultEnglishNamesToColumnHeaders[
                        ReadExifData.GetToponomyDataColumnName(DefaultColumnNamesFromElementAttributesForFileEditing.timezoneId, true)]].ToString();

                // The cell text was rendered for the user, so it has to be read back in their culture. The previous
                // InvariantCulture argument was applied to ToString of a string and therefore had no effect, while
                // the parse itself silently used the current culture anyway.
                _ = AttributeValueFormatter.TryParseDateTime(
                    value: lvi.SubItems[index: lvw_FileList
                                              .Columns[key: HelperVariables.COL_NAME_PREFIX +
                                                            FileListColumns.CREATE_DATE]
                                              .Index]
                              .Text,
                    context: ValueFormatContext.Display,
                    result: out DateTime createDate);

                try
                {
                    string IANATZ = TZConvert.IanaToWindows(ianaTimeZoneName: TZ);
                    string TZOffset;
                    TimeZoneInfo tst = TimeZoneInfo.FindSystemTimeZoneById(id: IANATZ);

                    TZOffset = tst.GetUtcOffset(dateTime: createDate)
                                  .ToString()
                                  .Substring(startIndex: 0, length: tst
                                                                   .GetUtcOffset(dateTime: createDate)
                                                                   .ToString()
                                                                   .Length -
                                                                    3);
                    toponomyOverwrites.Add(
                        item: !TZOffset.StartsWith(value: NullStringEquivalentGeneric)
                            ? (ElementAttribute.OffsetTime, $"+{TZOffset}")
                            : (ElementAttribute.OffsetTime, TZOffset));
                }
                catch
                {
                    // don't do anything.
                }

                foreach ((ElementAttribute attribute, string toponomyOverwriteVal) in toponomyOverwrites)
                {
                    dirElemFileToModify.SetAttributeValueAnyType(
                        attribute: attribute,
                        value: toponomyOverwriteVal,
                        version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite,
                        isMarkedForDeletion: false);

                    lvi.SubItems[index: lvw_FileList
                                       .Columns[
                                            key: GetElementAttributesColumnHeader(
                                                attributeToFind:
                                                attribute)]
                                       .Index]
                       .Text = toponomyOverwriteVal;
                }

                if (lvi.Index % 10 == 0)
                {
                    Application.DoEvents();
                    // not adding the xmp here because the current code logic would pull a "unified" data point.                         

                    lvw_FileList.ScrollToDataPoint(itemText: fileNameWithoutPath);
                }

                HandlerUpdateLabelText(label: lbl_ParseProgress,
                    text: $"Processing: {fileNameWithoutPath}");
                lvw_FileList.UpdateDirectoryElementItemColour(directoryElement: dirElemFileToModify, color: Color.Red);
            }
            else
            {
                Dictionary<string, string> checkboxDictionary = new()
                {
                    {
                        HelperControlAndMessageBoxHandling.ReturnControlText(
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.CheckBox,
                            controlName: "ckb_QuestionStopProcessingRows"
                        ),
                        "_stopprocessing"
                    }
                };
                Dictionary<string, string> buttonsDictionary = new()
                {
                    {
                        HelperControlAndMessageBoxHandling.ReturnControlText(
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button,
                            controlName: "btn_Yes"
                        ),
                        "yes"
                    },
                    {
                        HelperControlAndMessageBoxHandling.ReturnControlText(
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Button,
                            controlName: "btn_No"
                        ),
                        "no"
                    }
                };

                List<string> APIHandlingChoice =
                    DialogWithOrWithoutCheckBox.DisplayAndReturnList(
                        labelText: HelperControlAndMessageBoxHandling.ReturnControlText(
                            controlName: "mbx_FrmMainApp_QuestionNoRowsFromAPI",
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                        caption: HelperControlAndMessageBoxHandling.ReturnControlText(
                            controlName: HelperControlAndMessageBoxHandling.MessageBoxCaption.Question.ToString(),
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBoxCaption),
                        buttonsDictionary: buttonsDictionary,
                        orientation: "Horizontal",
                        checkboxesDictionary: checkboxDictionary);

                if (APIHandlingChoice.Contains(value: "yes"))
                {
                    List<(ElementAttribute attribute, string toponomyOverwriteVal)>
                        toponomyOverwrites = [];
                    toponomyOverwrites.Add(item: (ElementAttribute.CountryCode, null));
                    toponomyOverwrites.Add(item: (ElementAttribute.Country, null));

                    foreach (ElementAttribute attribute in
                             CustomRulesMetadata.ToponomyReplaces())
                    {
                        toponomyOverwrites.Add(item: (attribute, null));
                    }

                    foreach ((ElementAttribute attribute, string toponomyOverwriteVal) in toponomyOverwrites)
                    {
                        dirElemFileToModify.SetAttributeValueAnyType(
                            attribute: attribute,
                            value: toponomyOverwriteVal,
                            version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite,
                            isMarkedForDeletion: false);

                        lvi.SubItems[index: lvw_FileList
                                           .Columns[
                                                key: GetElementAttributesColumnHeader(
                                                    attributeToFind: attribute)]
                                           .Index]
                           .Text = toponomyOverwriteVal;
                    }
                }

                // nothing
                if (APIHandlingChoice.Contains(value: "_stopprocessing"))
                {
                    _StopProcessingRows = true;
                }
            }
        }
    }

    /// <summary>
    /// Loads or updates the file list from a folder or collection file, streams discovered items into the list view, and
    /// initiates background metadata hydration.
    /// </summary>
    /// <remarks>Sets up a CancellationTokenSource and token, clears helper collections, and marks the file list as
    /// being updated. Respects collection mode by using the collection file path and disabling folder editing. Performs UI
    /// BeginUpdate and ClearData before streaming, calls ParseFolderOrFileListToDEsAsync to enumerate items and add them to
    /// the list view as they are found, and starts background metadata reads via StartBackgroundMetadataRead. Handles
    /// OperationCanceledException for user cancellation, logs other exceptions, and in all cases resets
    /// FileListBeingUpdated, updates the parse progress label, and triggers a final count update of items with
    /// geodata.</remarks>
    /// <returns>A Task that represents the asynchronous load or update operation.</returns>
    private async Task lvw_FileList_LoadOrUpdate()
    {
        Log.Info(message: "Starting LoadOrUpdate Process");

        // 1. Setup Cancellation
        _cts = new CancellationTokenSource();
        _token = _cts.Token;

        HelperVariables.LstTrackPath.Clear();
        FileLocking.FilesBeingProcessed.Clear();
        FileLocking.FileListBeingUpdated = true;
        RemoveGeoDataIsRunning = false;

        #region FrmPleaseWaitBox

        FrmPleaseWaitBox frmPleaseWaitBox = new();
        Enabled = false;
        frmPleaseWaitBox.Show();

        #endregion

        if (!Program.CollectionModeEnabled)
        {
            // this shouldn't really happen but just in case
            Log.Trace(message: $"FolderName: {FolderName}");
            if (FolderName is null)
            {
                if (!Directory.Exists(path: tbx_FolderName.Text ?? ""))
                {
                    tbx_FolderName.Text = @"C:\";
                }

                FolderName = tbx_FolderName.Text;
                Log.Trace(message: $"FolderName [was null, now updated]: {FolderName}");
            }
        }

        tbx_FolderName.Enabled = !Program.CollectionModeEnabled;
        string targetPath = Program.CollectionModeEnabled ? Program.CollectionFileLocation : FolderName;

        if (Program.CollectionModeEnabled)
        {
            Log.Trace(message: "FolderName: disabled - using collectionModeEnabled");
            tbx_FolderName.Text = @"** collectionMode enabled **";
        }

        _discoveryComplete = false;
        try
        {
            lvw_FileList.BeginUpdate();
            lvw_FileList.ClearData();

            // With a sorter attached the list re-sorts on every added row, which made each row slower than the last (a
            // folder of 3,000 files took about 20 s to list). Sort once when the rows are all in.
            lvw_FileList.SuspendColumnSorting();

            // A new folder: drop thumbnail work left over from the last one. Thumbnails don't depend on metadata, so they
            // are queued as files are found and made on worker threads, visible rows first - independent of the
            // (strictly sequential) ExifTool read pass below. (Does nothing while the details list is showing.)
            thumbnailView?.RestartGeneration();
            StartVisibleRowPrioritisation(ct: _token);

            // 1. Scan and Stream Files to the UI
            await DirectoryElements.ParseFolderOrFileListToDEsAsync(
                folderOrCollectionFileName: targetPath,
                processSubFolders: FlatMode,
                updateProgressHandler: (string text) => HandlerUpdateLabelText(label: lbl_ParseProgress, text: text),
                collectionModeEnabled: Program.CollectionModeEnabled,
                cts: _cts,
                onElementFound: (DirectoryElement de) =>
                {
                    _ = lvw_FileList.AddListItem(directoryElement: de);
                    thumbnailView?.QueueForGeneration(directoryElement: de);
                }
            );

            _discoveryComplete = true;
            lvw_FileList.ResumeColumnSorting();

            frmPleaseWaitBox.Close();

            // 2. Start Background Hydration with Live Counting
            // We use a lambda to perform multiple actions when a file is updated.
            CancellationToken loadToken = _token;
            Task hydrationTask = DirectoryElements.StartBackgroundMetadataRead(
                onUpdated: (DirectoryElement de) =>
                {
                    // Action A: Update the specific row in the ListView (GPS data, dates, etc.)
                    lvw_FileList.UpdateListItemData(de: de);

                    // Action B: Re-calculate the global counts for the status label
                    FileListViewReadWrite.ListViewCountItemsWithGeoData();

                    // Action C: If the photo lies inside a favourite that is set to auto-assign, stage that favourite's details.
                    AutoAssignFavourites(directoryElement: de);
                },
                ct: _token,
                onProgress: (int completed, int total) =>
                {
                    // Hydration continues off the UI thread; the taskbar COM call must run on it.
                    void Report()
                    {
                        if (total == 0)
                        {
                            TaskbarManagerInstance.SetProgressState(state: TaskbarProgressBarState.NoProgress);
                            return;
                        }

                        TaskbarManagerInstance.SetProgressState(state: TaskbarProgressBarState.Normal);
                        TaskbarManagerInstance.SetProgressValue(currentValue: completed, maximumValue: total);
                    }

                    // Every report is queued, even from the UI thread. The final (0, 0) comes from there, and running it at
                    // once would overtake the still-queued reports of the last files, leaving the bar stuck part-way
                    // ("1 of 2") after a fast read.
                    if (IsHandleCreated)
                    {
                        _ = BeginInvoke(method: Report);
                    }
                    else
                    {
                        Report();
                    }
                }
            );

            // Rows were sorted before their metadata arrived, so a click on a metadata column header during the read
            // (or a remembered sort) only ordered the rows read so far. Sort again once every value is in. The read is
            // not awaited here (the list must be shown at once and fill in), so this runs when the task completes, back
            // on the UI thread. A re-sort straight after starting it would only see the few rows read so far.
            _ = hydrationTask.ContinueWith(
                continuationAction: _ =>
                {
                    if (IsDisposed)
                    {
                        return;
                    }

                    if (!loadToken.IsCancellationRequested)
                    {
                        lvw_FileList.ResortAfterHydration();
                    }

                    // The status bar showed the read's progress; this turns it back to "Ready" with the final counts.
                    FileListViewReadWrite.ListViewCountItemsWithGeoData();
                },
                scheduler: TaskScheduler.FromCurrentSynchronizationContext());

            lvw_FileList.EndUpdate();
            try
            {
                _ = lvw_FileList.LastScrollDict.TryGetValue(tbx_FolderName.Text.TrimEnd('\\'), out DirectoryElement? directoryElement);

                if (directoryElement is not null)
                {
                    // Look up by the unique FileNameWithPath key we just set as the 'Name'
                    ListViewItem? targetItem = lvw_FileList.Items[directoryElement.FileNameWithPath];

                    if (targetItem is not null)
                    {
                        targetItem.Selected = true;
                        targetItem.Focused = true;

                        // Use a better scrolling method
                        lvw_FileList.ScrollToItemCentred(targetItem);
                        thumbnailView?.EnsureVisible(item: targetItem);
                    }
                }
            }
            catch
            {
                // nothing
            }
        }
        catch (OperationCanceledException)
        {
            Log.Info(message: "Operation canceled by user.");
            HandlerUpdateLabelText(label: lbl_ParseProgress, text: "Canceled.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, message: "Error during file streaming.");
        }
        finally
        {
            // lets the prioritisation timer stop even if loading failed part-way
            _discoveryComplete = true;
            lvw_FileList.ResumeColumnSorting();

            FileLocking.FileListBeingUpdated = false;
            HandlerUpdateLabelText(lbl_ParseProgress, $"{HelperControlAndMessageBoxHandling.ReturnControlText("Generic_Ready", HelperControlAndMessageBoxHandling.FakeControlTypes.Generic)}.");

            // Final count update
            FileListViewReadWrite.ListViewCountItemsWithGeoData();

            // The list only paints once EndUpdate has run (above), so this is the first moment the grid is complete: the
            // window is revealed now, and the metadata cells fill in afterwards. (Also covers an empty or failed load.)
            _startupFolderLoaded = true;
            RevealWhenLayoutRestored();
        }
    }

    /// <summary>
    ///     Stages the details of the auto-assign favourite (see <see cref="FavouriteAutoAssign" />) whose area a photo
    ///     falls in, once its metadata has been read. Runs on the UI thread, because it reads the favourites list and
    ///     updates the list row; the metadata read calls it from a worker.
    /// </summary>
    /// <param name="directoryElement">The photo that has just been read.</param>
    private void AutoAssignFavourites(DirectoryElement directoryElement)
    {
        if (InvokeRequired)
        {
            _ = BeginInvoke(method: new Action(() => AutoAssignFavourites(directoryElement: directoryElement)));
            return;
        }

        try
        {
            if (!Favourites.Any(predicate: favourite => favourite.AutoAssign) ||
                !FavouriteAutoAssign.TryApply(directoryElement: directoryElement, favourites: Favourites))
            {
                return;
            }

            lvw_FileList.UpdateListItemData(de: directoryElement);
            _ = FileListViewReadWrite.ListViewUpdateRowFromDEStage3ReadyToWrite(dirElemFileToModify: directoryElement);
        }
        catch (Exception ex)
        {
            // never let a favourite get in the way of showing the folder.
            Log.Error(ex, message: $"Auto-assigning favourites failed for {directoryElement?.FileNameWithPath}");
        }
    }

    /// <summary>
    /// While metadata is being read, keeps the read pointed at the rows the user can see (then the next screenful below
    /// and above), whichever view is showing. A UI timer is used instead of hooking scroll messages because the list can
    /// move for many reasons (scroll bar, wheel, keyboard, sorting, resizing) and the check is cheap. It only
    /// re-prioritises when the visible rows change, and stops itself once the read is done or cancelled. (The thumbnail
    /// view prioritises its own thumbnails.)
    /// </summary>
    private void StartVisibleRowPrioritisation(CancellationToken ct)
    {
        System.Windows.Forms.Timer timer = new() { Interval = 150 };
        DirectoryElement? lastFirst = null;
        int lastCount = -1;

        timer.Tick += (_, _) =>
        {
            // HydrationTask is assigned synchronously right after discovery, so once discovery is complete it is this
            // folder's task (not the previous one's).
            if (ct.IsCancellationRequested ||
                (_discoveryComplete && DirectoryElements.HydrationTask is { IsCompleted: true }))
            {
                timer.Stop();
                timer.Dispose();
                return;
            }

            List<DirectoryElement> wanted = thumbnailView is { Visible: true }
                ? thumbnailView.GetVisibleAndNearbyElements()
                : lvw_FileList.GetVisibleAndNearbyElements();
            DirectoryElement? first = wanted.FirstOrDefault();
            if (first == lastFirst &&
                wanted.Count == lastCount)
            {
                return;
            }

            lastFirst = first;
            lastCount = wanted.Count;
            DirectoryElements.PrioritiseHydration(elements: wanted);
        };

        timer.Start();
    }

    /// <summary>
    /// Cancels the active CancellationTokenSource, disposes it, clears the reference, and logs the cancellation.
    /// </summary>
    /// <remarks>Safe to call when no CancellationTokenSource is active. Cancellation is cooperative;
    /// operations must observe the cancellation token to stop. Disposal releases resources associated with the token
    /// source.</remarks>
    private void CancelActiveOperations()
    {
        if (_cts != null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
            Log.Info("Background operations cancelled.");
        }
    }

    /// <summary>
    /// Validates if the application is ready for user actions that require fully parsed metadata. Shows a warning if the metadata parse is not ready.
    /// </summary>
    /// <returns>True if the action can proceed; otherwise, false.</returns>
    internal bool EnsureMetadataIsReadyAndWarnUserIfNot()
    {
        if (DirectoryElements.IsHydrating)
        {
            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_WarningDataParseStillInProgress",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox
                    ),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
            return false;
        }
        return true;
    }
    #endregion

    #region Events

    /// <summary>
    /// Overrides the behaviour for ESC key, namely that it acts as a CancellationToken
    /// </summary>
    /// <param name="msg"></param>
    /// <param name="keyData"></param>
    /// <returns></returns>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            CancelActiveOperations();
            // Optional: Update status bar to tell user it stopped
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>
    ///     Handles the lvw_FileList_MouseDoubleClick event -> if user clicked on a folder then enter, if a file then edit
    ///     ... else warn and don't do anything.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void lvw_FileList_MouseDoubleClick(object sender,
                                                     MouseEventArgs e)
    {
        Log.Info(message: "Starting");

        ListViewHitTestInfo info = lvw_FileList.HitTest(x: e.X, y: e.Y);
        await OpenListItem(item: info.Item, sender: sender);
    }

    /// <summary>
    ///     Opens a list item: a folder or drive is entered, ".." goes up, a file opens the edit form. Shared by the details
    ///     list (double-click) and the thumbnail view.
    /// </summary>
    /// <param name="item">The item that was activated, or null if there was none (warns and clears the selection).</param>
    /// <param name="sender">Passed on to the handlers that are reused.</param>
    private async Task OpenListItem(ListViewItem item,
                                    object sender)
    {
        if (item == null)
        {
            lvw_FileList.SelectedItems.Clear();
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_WarningNoItemSelected",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
            return;
        }

        DirectoryElement directoryElement = (DirectoryElement)item.Tag;
        Log.Trace(message: $"item: {item.Text}");

        switch (directoryElement.Type)
        {
            // if .. (parent) then do a folder-up
            case DirectoryElement.ElementType.ParentDirectory:
                btn_OneFolderUp_Click(sender: sender, e: EventArgs.Empty);
                break;

            // if this is a folder or drive, enter
            case DirectoryElement.ElementType.SubDirectory:
            case DirectoryElement.ElementType.MyComputer:
            case DirectoryElement.ElementType.Drive:
                // check for outstanding files first and save if user wants
                HelperVariables.OperationChangeFolderIsOkay = false;
                await Operators
                   .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
                CurrentFolder = tbx_FolderName.Text;
                if (HelperVariables.OperationChangeFolderIsOkay)
                {
                    if (Directory.Exists(
                            path: Path.Combine(path1: tbx_FolderName.Text,
                                path2: item.Text)))
                    {
                        tbx_FolderName.Text =
                            Path.Combine(path1: tbx_FolderName.Text, path2: item.Text);
                    }
                    else
                    {
                        // itemText.Text here will be something like "C_Windows_320GB_M2_nVME (C:\)"
                        // so just extract whatever is in the parentheses
                        tbx_FolderName.Text = $@"{item.Text.Split('(')
                                                      .Last()
                                                      .Split(')')
                                                      .FirstOrDefault()}\";
                    }

                    btn_ts_Refresh_lvwFileList_Click(sender: this, e: EventArgs.Empty);
                }

                break;

            // Edit file
            case DirectoryElement.ElementType.File:
                Log.Trace(message: "Trigger FrmEditFileData");
                filesToEditGUIDStringList.Clear();

                filesToEditGUIDStringList.Add(
                    item: directoryElement.GetAttributeValueAsString(
                        attribute: ElementAttribute.GUID,
                        version: DirectoryElement.AttributeVersion
                                                 .Original, // GUIDs don't change
                        notFoundValue: null,
context: ValueFormatContext.Display));

                Log.Trace(message: "Add File To lvw_FileListEditImages");
                EditFileFormLauncher.ShowFrmEditFileData();
                break;
        }
    }

    /// <summary>
    ///     Handles an update of map location and image preview based on selected file
    /// </summary>
    private async Task lvw_HandleSelectionChange()
    {
        if (lvw_FileList.FocusedItem != null)
        {
            FileListViewMapNavigation.ListViewItemClickNavigate();

            lvw_ExifData.Items.Clear();

            // it's easier to call the create-preview here than in the other one because focusedItems misbehave/I don't quite understand it/them
            // also we'll push the DE/Exif data into lvw_ExifData here.
            if (lvw_FileList.SelectedItems.Count > 0)
            {
                _ = lvw_FileList.SelectedItems[index: 0];
                DirectoryElement dirElemFileToModify =
                    lvw_FileList.SelectedItems[index: 0].Tag as DirectoryElement;

                await UpdateLvwExifDataItems(directoryElement: dirElemFileToModify);
                _ = dirElemFileToModify.FileNameWithPath;

                if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
                {
                    await ReadGetImagePreviews.GenericCreateImagePreview(
                        directoryElement: dirElemFileToModify,
                        initiator: ReadGetImagePreviews.Initiator.FrmMainAppPictureBox);
                }
                else
                {
                    pbx_imagePreview.Image = null;
                }
            }

            Request_Map_NavigateGo();
            // pbx_imagePreview.Image = null;
        }
    }

    /// <summary>
    ///     This updates the listview with the information gathered from the files
    /// </summary>
    /// <param name="directoryElement"></param>
    /// <returns></returns>
    private Task UpdateLvwExifDataItems(DirectoryElement directoryElement)
    {
        // fill lvw_ExifData
        foreach (ElementAttribute attribute in (ElementAttribute[])Enum.GetValues(
                     enumType: typeof(ElementAttribute)))

        {
            List<ElementAttribute> attributesWithValidOrderIDs =
                Enum.GetValues(enumType: typeof(ElementAttribute))
                    .Cast<ElementAttribute>()
                    .Where(predicate: attribute =>
                         GetElementAttributesOrderID(
                             attributeToFind
                             : attribute) >
                         0)
                    .ToList();

            if (attributesWithValidOrderIDs.Contains(item: attribute))
            {
                ListViewItem lvi = new()
                {
                    Text = GetElementAttributesName(attributeToFind: attribute)
                };
                _ = lvi.SubItems.Add(text: directoryElement.GetAttributeValueAsString(
                    attribute: attribute,
                    version: DirectoryElement.AttributeVersion.Original,
                    notFoundValue: null,
                    context: ValueFormatContext.Display));
                _ = lvi.SubItems.Add(text: directoryElement.GetAttributeValueAsString(
                    attribute: attribute,
                    version: DirectoryElement.AttributeVersion
                                             .Stage3ReadyToWrite,
                    notFoundValue: null,
                    context: ValueFormatContext.Display));
                _ = lvw_ExifData.Items.Add(value: lvi);
            }
        }

        foreach (ColumnHeader columnHeader in lvw_ExifData.Columns)
        {
            columnHeader.Width = -2;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    ///     Technically same as lvw_FileList_KeyDown but movement is a bit b...chy with "Down".
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void lvw_FileList_KeyUp(object sender,
                                          KeyEventArgs e)
    {
        if (
            e.KeyCode is Keys.PageUp or
            Keys.PageDown or
            Keys.Up or
            Keys.Down or
            Keys.Home or
            Keys.End
        )
        {
            await lvw_HandleSelectionChange();
        }
    }

    /// <summary>
    ///     Handles the various keypress combinations. See inline comments for details.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">The key pressed</param>
    private async void lvw_FileList_KeyDown(object sender,
                                            KeyEventArgs e)
    {
        // control A -> select all
        if (e.Modifiers == Keys.Control &&
            e.KeyCode == Keys.A)
        {
            SelectAllListViewItems();
        }

        // Shift Ctrl C -> copy details
        else if (e.Control &&
                 e.Shift &&
                 e.KeyCode == Keys.C)
        {
            FileListViewCopyPaste.ListViewCopyGeoData();
        }

        // Shift Ctrl V -> paste details
        else if (e.Control &&
                 e.Shift &&
                 e.KeyCode == Keys.V)
        {
            FileListViewCopyPaste.ListViewPasteGeoData();
        }

        // Shift A -> select all (file) items
        else if (e.Shift &&
                 e.KeyCode == Keys.A)
        {
            lvw_FileList.SelectAllItems();
        }

        // Ctrl Enter -> Edit File
        else if (e.Modifiers == Keys.Control &&
                 e.KeyCode == Keys.Enter)
        {
            filesToEditGUIDStringList.Clear();

            ListView lvw = lvw_FileList;
            foreach (ListViewItem lvi in lvw.SelectedItems)
            {
                DirectoryElement directoryElement =
                    lvi.Tag as DirectoryElement;

                filesToEditGUIDStringList.Add(
                    item: directoryElement.GetAttributeValueAsString(
                        attribute: ElementAttribute.GUID,
                        version: DirectoryElement.AttributeVersion
                                                 .Original, // GUIDs don't change
                        notFoundValue: null,
                        context: ValueFormatContext.Display));
            }

            EditFileFormLauncher.ShowFrmEditFileData();
        }

        // Backspace -> Up one folder
        else if (e.KeyCode == Keys.Back)
        {
            btn_OneFolderUp_Click(sender: sender, e: EventArgs.Empty);
        }

        // Enter  -> enter if folder / drive
        else if (e.KeyCode == Keys.Enter)
        {
            if (lvw_FileList.SelectedItems.Count == 1)
            {
                ListViewItem lvi = lvw_FileList.SelectedItems[index: 0];
                DirectoryElement dirElemFileToModify =
                    lvi.Tag as DirectoryElement;

                // if .. (parent) then do a folder-up
                if (dirElemFileToModify.Type ==
                    DirectoryElement.ElementType.ParentDirectory)
                {
                    btn_OneFolderUp_Click(sender: sender, e: EventArgs.Empty);
                }
                // if this is a folder or drive, enter
                else if (dirElemFileToModify.Type ==
                         DirectoryElement.ElementType.SubDirectory)
                {
                    // check for outstanding files first and save if user wants
                    HelperVariables.OperationChangeFolderIsOkay = false;
                    await Operators
                       .FsoCheckOutstandingFileDataOkayToChangeFolderAsync(isTheAppClosing: false);
                    if (HelperVariables.OperationChangeFolderIsOkay)
                    {
                        if (Directory.Exists(path: dirElemFileToModify.FileNameWithPath))
                        {
                            tbx_FolderName.Text = dirElemFileToModify.FileNameWithPath;
                        }

                        btn_ts_Refresh_lvwFileList_Click(
                            sender: this, e: EventArgs.Empty);
                    }
                }
            }
        }

        // F5 -> Refresh folder
        else if (e.KeyCode == Keys.F5)
        {
            tsb_Refresh_lvwFileList_Click(sender: sender, e: EventArgs.Empty);
            e.Handled = true;
        }

        // Control S -> Save files
        else if (e.Control &&
                 e.KeyCode == Keys.S)
        {
            while (FileLocking.FileListBeingUpdated ||
                   FileLocking.FilesAreBeingSaved)
            {
                await Task.Delay(millisecondsDelay: 10);
            }

            // i think having an Item active can cause a lock on it
            lvw_FileList.SelectedItems.Clear();

            HashSet<string> distinctGUIDs = FrmMainApp.DirectoryElements.FindDirtyElements();
            await WriteSaveToFile.ExifWriteExifToFile(distinctGUIDs: distinctGUIDs);

            FileLocking.FilesAreBeingSaved = false;
            //DtFileDataToWriteStage3ReadyToWrite.Rows.Clear();
        }
    }

    internal void SelectAllListViewItems()
    {
        HelperVariables.OperationNowSelectingAllItems = true;

        for (int i = 0; i < lvw_FileList.Items.Count; i++)
        {
            lvw_FileList.Items[index: i]
                        .Selected = true;
            // so because there is no way to do a proper "select all" w/o looping i only want to run the "navigate" (which is triggered on select-state-change at the end)
            if (i == lvw_FileList.Items.Count - 1)
            {
                HelperVariables.OperationNowSelectingAllItems = false;
                FileListViewMapNavigation.ListViewItemClickNavigate();
                Request_Map_NavigateGo();
            }
        }

        // just in case...
        HelperVariables.OperationNowSelectingAllItems = false;
    }

    /// <summary>
    ///     Watches for the user to lift the mouse button while over the listview. This will trigger the collection of
    ///     coordinates and map them.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private async void lvw_FileList_MouseUp(object sender,
                                            MouseEventArgs e)
    {
        await lvw_HandleSelectionChange();
    }

    /// <summary>
    ///     Handles the tmi_Settings_Settings_Click event -> brings up the Settings Form
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_Settings_Settings_Click(object sender,
                                             EventArgs e)
    {
        FrmSettings = new FrmSettings
        {
            Text = HelperControlAndMessageBoxHandling.ReturnControlText(
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Form,
                controlName: "FrmSettings"
            )
        };
        string languageBefore = AppLanguage;
        _ = FrmSettings.ShowDialog();

        if (AppLanguage != languageBefore)
        {
            ReapplyLanguage();
        }

        // a settings import may have changed the view mode or thumbnail size
        SyncViewFromSettings();
    }

    /// <summary>
    ///     Re-translates the main form after the app language was changed in Settings, so no restart is needed.
    ///     Dialogs are created fresh each time and look the language up on demand, so only what this form (and the
    ///     file list) translated once at startup has to be redone.
    /// </summary>
    private void ReapplyLanguage()
    {
        SuspendLayout();
        AppStartupAssignLabelsToObjects(atStartup: false);
        lvw_FileList.RefreshColumnHeaderText();
        if (_folderTreePanel != null)
        {
            _folderTreePanel.Captions = BuildFolderTreeCaptions();
        }

        ResumeLayout();

        // the map page was built with the old language for its place search; update it in place.
        try
        {
            _ = wbv_MapArea.CoreWebView2?.ExecuteScriptAsync(
                javaScript:
                $"if (typeof setSearchTexts === 'function') {{ setSearchTexts({JsonSerializer.Serialize(value: AppLanguage ?? "")}, {MapSearchTextsJson()}); }}");
        }
        catch (Exception ex)
        {
            Log.Warn(message: $"Could not update the map search language: {ex.Message}");
        }
    }

    /// <summary>
    ///     Brings up the Manage Favourites Form
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_Settings_Favourites_Click(object sender,
                                               EventArgs e)
    {
        ShowManageFavourites();
    }

    /// <summary>
    ///     Opens the Manage Favourites dialog. It opens even with no favourites, since it is also where the first one is
    ///     made (from the photo selected here).
    /// </summary>
    private void ShowManageFavourites()
    {
        using FrmManageFavourites frmManageFavouritesInstance = new();
        _ = frmManageFavouritesInstance.ShowDialog(owner: this);
    }

    /// <summary>
    ///     Handles the tmi_Help_About_Click event -> brings up the About Form
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tmi_Help_About_Click(object sender,
                                      EventArgs e)
    {
        FrmAboutBox frmAboutBox = new();
        _ = frmAboutBox.ShowDialog();
    }

    private void tmi_Help_FeedbackFeatureRequest_Click(object sender,
                                                       EventArgs e)
    {
        _ = Process.Start(
            fileName:
            "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=feature_request.md");
    }

    private void tmi_Help_BugReport_Click(object sender,
                                          EventArgs e)
    {
        _ = Process.Start(
            fileName:
            "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=bug_report.md");
    }

    private void tsb_FeedbackFeatureRequest_Click(object sender,
                                                  EventArgs e)
    {
        _ = Process.Start(
            fileName:
            "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=feature_request.md");
    }

    private void tsb_BugReport_Click(object sender,
                                     EventArgs e)
    {
        _ = Process.Start(
            fileName:
            "https://github.com/nemethviktor/GeoTagNinja/issues/new?template=bug_report.md");
    }

    private void tsb_Donate_Click(object sender, EventArgs e)
    {
        _ = Process.Start(
           fileName:
           "https://buymeacoffee.com/nemethv");
    }

    private void tmi_Help_Donate_BuyMeCoffee_Click(object sender, EventArgs e)
    {
        _ = Process.Start(
           fileName:
           "https://buymeacoffee.com/nemethv");
    }

    private void tmi_Help_Donate_Revolut_Click(object sender, EventArgs e)
    {
        RevolutQRBox revolutQRBox = new();
        _ = revolutQRBox.ShowDialog();
    }

    private void tmi_Help_Donate_PayPal_Click(object sender, EventArgs e)
    {
        _ = Process.Start(
            fileName:
            "https://www.paypal.com/donate/?hosted_button_id=R5GSBXW8A5NNN");
    }

    /// <summary>
    ///     Updates the Text of any Label from outside the thread.
    /// </summary>
    /// <param name="label">The Label Control that needs updating</param>
    /// <param name="text">The Text that will be assigned</param>
    internal static void HandlerUpdateLabelText(Label label,
                                                string text)
    {
        // If the current thread is not the UI thread, InvokeRequired will be true
        if (label.InvokeRequired)
        {
            // If so, call Invoke, passing it a lambda expression which calls
            // UpdateText with the same label and text, but on the UI thread instead.
            _ = label.Invoke(method: (Action)(() =>
                HandlerUpdateLabelText(label: label, text: text)));
            return;
        }

        // If we're running on the UI thread, we'll get here, and can safely update 
        // the label's text.
        label.Text = text;
        label.Refresh();
    }

    /// <summary>
    ///     This is a dummy. It's here to help me find where things go wrong when clicked on the map. Doesn't do anything.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void wbv_MapArea_Click(object sender,
                                   EventArgs e)
    {
        // note to self: the one you're looking for is called wbv_MapArea_WebMessageReceived
    }

    private void FrmMainApp_ResizeBegin(object sender,
                                        EventArgs e)
    {
        wbv_MapArea.Hide();
    }

    private void FrmMainApp_ResizeEnd(object sender,
                                      EventArgs e)
    {
        wbv_MapArea.Show();
    }

    private void selectColumnsToolStripMenuItem_Click(object sender,
                                                      EventArgs e)
    {
        lvw_FileList.ShowColumnSelectionDialog();
    }

    /// <summary>
    ///     Save location to a new Favourite or update an existing one
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void btn_SaveFavourite_Click(object sender,
                                        EventArgs e)
    {
        if (cbx_Favourites.Text.Length > 0)
        {
            if (lvw_FileList.SelectedItems.Count > 0)
            {
                ListViewItem lvi = lvw_FileList.SelectedItems[index: 0];
                DirectoryElement directoryElement = lvi.Tag as DirectoryElement;

                string favouriteName = cbx_Favourites.Text;
                Favourite favourite = Helpers.Data.Favourites.FromDirectoryElement(
                    directoryElement: directoryElement, favouriteName: favouriteName);

                // a folder, or a photo without a position, cannot be a favourite
                if (favourite == null)
                {
                    Themer.ShowMessageBox(message:
                        HelperControlAndMessageBoxHandling.ReturnControlText(
                            controlName: "mbx_FrmManageFavourites_WarningNoCoordinates",
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                        icon: MessageBoxIcon.Warning,
                        buttons: MessageBoxButtons.OK);
                    return;
                }

                // saving over an existing favourite refreshes its position and location names but keeps what the
                // photo cannot tell us: radius, auto-assign, snap, time zone and keywords.
                Favourite existingFavourite = GetFavouriteByName(favouriteName: favouriteName);
                if (existingFavourite != null)
                {
                    favourite.Radius = existingFavourite.Radius;
                    favourite.AutoAssign = existingFavourite.AutoAssign;
                    favourite.Snap = existingFavourite.Snap;
                    favourite.TimeZoneId = existingFavourite.TimeZoneId;
                    favourite.Keywords = existingFavourite.Keywords;
                }

                // remove if exists, we'll add it back again
                RemoveFavouriteByName(favouriteName: favouriteName);

                _ = Favourites.Add(item: favourite);
                Helpers.Data.Favourites.DataWriteSQLiteClearAndUpdateFavourites();

                ClearReloadFavouritesDropDownValues();
                Themer.ShowMessageBox(message:
                    HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_FrmMainApp_InfoFavouriteSaved",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Information,
                    buttons: MessageBoxButtons.OK);
            }

            else
            {
                Themer.ShowMessageBox(message:
                    HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_FrmMainApp_WarningNoItemSelected",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Warning,
                    buttons: MessageBoxButtons.OK);
            }
        }
        else
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_InfoFavouriteNameCannotBeBlank",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
        }
    }

    private async void btn_LoadFavourite_Click(object sender,
                                               EventArgs e)
    {
        // pull favs (this needs doing each time as user may have changed it)
        ClearReloadFavouritesDropDownValues();
        Favourite favouriteToLoad = GetFavouriteByName(favouriteName: cbx_Favourites.Text);

        // exit if selected Fav is no longer a thing
        if (favouriteToLoad == null)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_InfoFavouriteNotValid",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Information,
                buttons: MessageBoxButtons.OK);
            return;
        }

        // check that the items selected in Main are indeed Files
        bool thereAreFilesSelectedInLvwMain = false;
        if (lvw_FileList.SelectedItems.Count > 0)
        {
            foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
            {
                DirectoryElement dirElemFileToModify = lvi.Tag as DirectoryElement;
                if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
                {
                    thereAreFilesSelectedInLvwMain = true;
                    break;
                }
            }
        }

        if (!thereAreFilesSelectedInLvwMain)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_WarningNoItemSelected",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);

            return;
        }

        // loop through each lvi/de and update from Favourite
        foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
        {
            DirectoryElement dirElemFileToModify = lvi.Tag as DirectoryElement;
            // don't remove this line
            if (dirElemFileToModify.Type == DirectoryElement.ElementType.File)
            {
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSAltitude,
                    settingValue: favouriteToLoad.GPSAltitude);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSAltitudeRef,
                    settingValue: favouriteToLoad.GPSAltitudeRef);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSLatitude,
                    settingValue: favouriteToLoad.GPSLatitude);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSLatitudeRef,
                    settingValue: favouriteToLoad.GPSLatitudeRef);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSLongitude,
                    settingValue: favouriteToLoad.GPSLongitude);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.GPSLongitudeRef,
                    settingValue: favouriteToLoad.GPSLongitudeRef);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.Coordinates,
                    settingValue: favouriteToLoad.Coordinates);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.City,
                    settingValue: favouriteToLoad.City);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.CountryCode,
                    settingValue: favouriteToLoad.CountryCode);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.Country,
                    settingValue: favouriteToLoad.Country);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.State,
                    settingValue: favouriteToLoad.State);
                UpdateDE(dirElemFileToModify: dirElemFileToModify, attribute: ElementAttribute.Sublocation,
                    settingValue: favouriteToLoad.Sublocation);

                await FileListViewReadWrite.ListViewUpdateRowFromDEStage3ReadyToWrite(dirElemFileToModify: dirElemFileToModify);
            }
        }

        static void UpdateDE(DirectoryElement dirElemFileToModify,
                      ElementAttribute attribute,
                      string settingValue)
        {
            dirElemFileToModify.SetAttributeValueAnyType(
                attribute: attribute,
                value: settingValue,
                version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite,
                isMarkedForDeletion: false);
        }
    }

    private void cbx_Favourites_SelectedValueChanged(object sender,
                                                     EventArgs e)
    {
        // pull favs (this needs doing each time as user may have changed it)
        ClearReloadFavouritesDropDownValues();
        Favourite favouriteToLoad = GetFavouriteByName(favouriteName: cbx_Favourites.Text);

        // exit if selected Fav is no longer a thing
        if (favouriteToLoad == null)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_InfoFavouriteNotValid",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Information,
                buttons: MessageBoxButtons.OK);
            return;
        }

        double favLat = double.Parse(s: favouriteToLoad.GPSLatitude, provider: CultureInfo.InvariantCulture);
        double favLng = double.Parse(s: favouriteToLoad.GPSLongitude, provider: CultureInfo.InvariantCulture);

        // this may be redundant but lazy to check
        char favLatRef = Convert.ToChar(value: favouriteToLoad.GPSLatitudeRef[index: 0]);
        char favLngRef = Convert.ToChar(value: favouriteToLoad.GPSLongitudeRef[index: 0]);

        if (favLatRef == 'S')
        {
            favLat = Math.Abs(value: favLat) * -1;
        }

        if (favLngRef == 'W')
        {
            favLng = Math.Abs(value: favLng) * -1;
        }

        nud_lat.Text = favLat.ToString(provider: CultureInfo.InvariantCulture);
        nud_lng.Text = favLng.ToString(provider: CultureInfo.InvariantCulture);

        nud_lat.Value = Convert.ToDecimal(value: favLat, provider: CultureInfo.InvariantCulture);
        nud_lng.Value = Convert.ToDecimal(value: favLng, provider: CultureInfo.InvariantCulture);

        btn_NavigateMapGo_Click(sender: null, e: null);
    }

    /// <summary>
    ///     Manages Favourites
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void btn_ManageFavourites_Click(object sender,
                                            EventArgs e)
    {
        ShowManageFavourites();
    }

    /// <summary>
    ///     Handles the cmi_CopyGeoData_Click event -> triggers ListViewCopyGeoData
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void cmi_CopyGeoData_Click(object sender, EventArgs e)
    {
        FileListViewCopyPaste.ListViewCopyGeoData();
    }

    /// <summary>
    ///     Handles the cmi_PasteGeoData_Click event -> triggers ListViewPasteGeoData
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void cmi_PasteGeoData_Click(object sender, EventArgs e)
    {
        FileListViewCopyPaste.ListViewPasteGeoData();
    }

    /// <summary>
    ///     Clears cached data for any selected items if there is any to clear
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void cmi_removeCachedData_Click(object sender,
                                            EventArgs e)
    {
        RemoveCachedData(displayMessage: true);
    }

    /// <summary>
    /// Handles the Select All menu item click event by selecting all items in the file list view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the Select All menu item.</param>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    private void cmi_SelectAll_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectAllItems();
    }

    /// <summary>
    /// Handles the Select None menu item click event by clearing any selection in the file list view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the Select None menu item.</param>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    private void cmi_SelectNone_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectNoItems();
    }

    /// <summary>
    /// Handles the Invert Selection menu item click event by inverting the selection of items in the file list view.
    /// </summary>
    /// <param name="sender">The source of the event, typically the menu item that was clicked.</param>
    /// <param name="e">An <see cref="EventArgs"/> that contains the event data.</param>
    private void cmi_InvertSelection_Click(object sender, EventArgs e)
    {
        lvw_FileList.SelectInverseItems();
    }

    /// <summary>
    ///     Removes any (session) cached data for the selected DE(s)
    /// </summary>
    /// <param name="displayMessage"></param>
    private void RemoveCachedData(bool displayMessage)
    {
        bool dataHasBeenRemoved = false;
        foreach (ListViewItem lvi in lvw_FileList.SelectedItems)
        {
            DirectoryElement directoryElement = lvi.Tag as DirectoryElement;
            if (directoryElement.Type == DirectoryElement.ElementType.File)
            {
                try
                {
                    string lat = directoryElement.GetAttributeValueAsString(ElementAttribute.GPSLatitude);
                    string lng = directoryElement.GetAttributeValueAsString(ElementAttribute.GPSLongitude);

                    for (int i = DTToponomySessionData.Rows.Count - 1; i >= 0; i--)
                    {
                        DataRow dr = DTToponomySessionData.Rows[index: i];
                        if (dr[columnName: "lat"].ToString() == lat &&
                            dr[columnName: "lng"].ToString() == lng)
                        {
                            dr.Delete();
                            dataHasBeenRemoved = true; // only a row that matched this file counts as removed data
                        }
                    }

                    DTToponomySessionData.AcceptChanges();

                    // also remove from hash dictionary

                    _ = HelperVariables.FileChecksumDictionary.TryRemove(key: directoryElement.FileNameWithPath, value: out _);
                }

                catch
                {
                    // nothing
                }
            }
        }

        if (displayMessage)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: dataHasBeenRemoved
                    ? "mbx_FrmMainApp_InfoCachedDataRemoved"
                    : "mbx_FrmMainApp_InfoCachedDataNotRemoved",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Information,
                buttons: MessageBoxButtons.OK);
        }
    }

    private void cmi_OpenCoordsInAPI_Click(object sender,
                                           EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserGeoNamesAPI);
    }

    private void cmi_OpenCoordsInBrowserBing_Click(object sender,
                                                   EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserBing);
    }

    private void cmi_OpenCoordsInBrowserGeoNamesMaps_Click(object sender,
                                                           EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserGeoNamesMaps);
    }

    private void cmi_OpenCoordsInBrowserGoogle_Click(object sender,
                                                     EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserGoogle);
    }

    private void cmi_OpenCoordsInBrowserWeGoHere_Click(object sender,
                                                       EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserWeGoHere);
    }

    private void cmi_OpenCoordsInBrowserOpenStreetMap_Click(object sender,
                                                            EventArgs e)
    {
        ListView.SelectedListViewItemCollection lvc = lvw_FileList.SelectedItems;
        OpenCoordinatesInBrowser(listViewItemCollection: lvc,
            openInBrowserOption: OpenInBrowserOptions.OpenCoordsInBrowserOpenStreetMap);
    }

    /// <summary>
    ///     Processes the selected ListViewItem and opens its coordinates (if any) in the API or browser (maps)
    /// </summary>
    /// <param name="listViewItemCollection"></param>
    /// <param name="openInBrowserOption"></param>
    private static void OpenCoordinatesInBrowser(ListView.SelectedListViewItemCollection listViewItemCollection,
                                                 OpenInBrowserOptions openInBrowserOption)
    {
        bool selectionIsValid = false;
        string GPSLatStr = NullStringEquivalentGeneric;
        string GPSLngStr = NullStringEquivalentGeneric;

        if (listViewItemCollection.Count == 1)
        {
            ListViewItem lvi = listViewItemCollection[index: 0];
            DirectoryElement dirElemFileToModify =
                lvi.Tag as DirectoryElement;
            if (dirElemFileToModify?.Type == DirectoryElement.ElementType.File)
            {
                try
                {
                    GPSLatStr = dirElemFileToModify.GetAttributeValueAsString(attribute: ElementAttribute.GPSLatitude);
                    GPSLngStr = dirElemFileToModify.GetAttributeValueAsString(attribute: ElementAttribute.GPSLongitude);
                    selectionIsValid = true;
                }
                catch
                {
                    // nothing
                }
            }
        }

        if (!selectionIsValid)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_WarningTooManyFilesSelected",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
            return;
        }

        // a photo with no position would open an address with empty coordinates
        if (string.IsNullOrWhiteSpace(value: GPSLatStr) || GPSLatStr == NullStringEquivalentGeneric ||
            string.IsNullOrWhiteSpace(value: GPSLngStr) || GPSLngStr == NullStringEquivalentGeneric)
        {
            Themer.ShowMessageBox(message:
                HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmManageFavourites_WarningNoCoordinates",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
            return;
        }

        _ = new CultureInfo(name: "en-US");
        string openAPILink;
        switch (openInBrowserOption)
        {
            case OpenInBrowserOptions.OpenCoordsInBrowserGeoNamesAPI:
                string SOnlyShowFCodePPL = HelperVariables.UserSettingOnlyShowFCodePPL
                    ? "&fcode=PPL"
                    : "";
                openAPILink =
                    $"http://api.geonames.org/findNearbyPlaceNameJSON?formatted=true&lat={GPSLatStr}&lng={GPSLngStr}&lang={HelperVariables.APILanguageToUse}{SOnlyShowFCodePPL}&style=FULL&radius={HelperVariables.ToponomyRadiusValue}&maxRows={HelperVariables.ToponyMaxRowsChoiceOfferCount}&username={HelperVariables.UserSettingGeoNamesUserName}&password=any";
                break;
            case OpenInBrowserOptions.OpenCoordsInBrowserBing:
                openAPILink =
                    $"https://www.bing.com/maps/default.aspx?cp={GPSLatStr}~{GPSLngStr}&lvl=16&style=r";
                break;
            case OpenInBrowserOptions.OpenCoordsInBrowserGeoNamesMaps:
                openAPILink = $"https://www.geonames.org/maps/google_{GPSLatStr}_{GPSLngStr}.html";
                break;
            case OpenInBrowserOptions.OpenCoordsInBrowserGoogle:
                openAPILink = $"https://www.google.com/maps/search/?api=1&query={GPSLatStr}%2C{GPSLngStr}";
                break;
            case OpenInBrowserOptions.OpenCoordsInBrowserWeGoHere:
                openAPILink = $"https://wego.here.com/location/?map={GPSLatStr},{GPSLngStr},16";
                break;
            case OpenInBrowserOptions.OpenCoordsInBrowserOpenStreetMap:
                openAPILink =
                    $"https://www.openstreetmap.org/?mlat={GPSLatStr}&mlon={GPSLngStr}#map=16/{GPSLatStr}/{GPSLngStr}";
                break;
            default:
                throw new ArgumentOutOfRangeException(paramName: nameof(openInBrowserOption),
                    actualValue: openInBrowserOption, message: null);
        }

        _ = Process.Start(fileName: openAPILink);
    }

    private void lvw_ExifData_KeyUp(object sender,
                                    KeyEventArgs e)
    {
        // unused
    }

    private void lvw_ExifData_KeyDown(object sender,
                                      KeyEventArgs e)
    {
        if (e.Control &&
            e.KeyCode == Keys.C)
        {
            CopySelectedValuesToClipboard();
        }

        return;

        void CopySelectedValuesToClipboard()
        {
            StringBuilder builder = new();
            foreach (ListViewItem lvi in lvw_ExifData.SelectedItems)
            {
                for (int i = 0; i < lvi.SubItems.Count; i++)
                {
                    _ = builder.AppendLine(value: lvi.SubItems[index: i].Text);
                }
            }

            Clipboard.SetText(text: builder.ToString());
        }
    }

    private void tmi_File_DropDownOpening(object sender,
                                          EventArgs e)
    {
        tmi_File_FlatMode.Checked = FlatMode;
    }

    private void tmi_File_ImportFavouritesFromGeoSetter_Click(object sender,
                                                              EventArgs e)
    {
        string? databaseFileToImport = GetDatabaseFileToImport();
        if (databaseFileToImport is not null)
        {
            FileInfo fi = new(fileName: databaseFileToImport);
            // whoever came up with the logic of having to put a fucking dot in front of Extension here can rot in hell!
            bool isZipFile = fi.Extension == ".zip";
            if (isZipFile)
            {
                _ = Directory.CreateDirectory(path: Path.Combine(path1: HelperVariables.UserDataFolderPath,
                    path2: "geosetter_export"));
                using ZipArchive archive = ZipFile.OpenRead(archiveFileName: databaseFileToImport);
                // only favorites.xml, by a fixed name: extracting every entry under its stored name would let a
                // crafted archive write outside this folder.
                ZipArchiveEntry entry = archive.Entries.FirstOrDefault(predicate: candidate =>
                    string.Equals(a: candidate.Name, b: "favorites.xml", comparisonType: StringComparison.OrdinalIgnoreCase));
                entry?.ExtractToFile(destinationFileName: Path.Combine(path1: HelperVariables.UserDataFolderPath,
                    path2: "geosetter_export", path3: "favorites.xml"), overwrite: true);
            }

            string fileNameToParse = File.Exists(path: Path.Combine(path1: HelperVariables.UserDataFolderPath,
                path2: "geosetter_export", path3: "favorites.xml"))
                ? Path.Combine(path1: HelperVariables.UserDataFolderPath,
                    path2: "geosetter_export", path3: "favorites.xml")
                : fi.FullName;

            Helpers.Data.Favourites.ParseGeoSetterFavouritesXmlToFavourite(fileNameToParse: fileNameToParse);

            string exifToolFilesDir =
                Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "geosetter_export");
            if (Directory.Exists(path: exifToolFilesDir))
            {
                Directory.Delete(path: exifToolFilesDir, recursive: true);
            }
        }

        static string GetDatabaseFileToImport()
        {
            OpenFileDialog openFileDialog = new()
            {
                Filter =
                    "GeoSetter Export files (geosetter_settings.zip)|geosetter_settings.zip|GeoSetter Export Favourites files (favorites.xml)|favorites.xml", // no need to translate.
                Title = HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "ofd_tmi_File_ImportFavouritesFromGeoSetter_SelectFile",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.OpenFileDialog)
            };
            return openFileDialog.ShowDialog() == DialogResult.OK ? openFileDialog.FileName : null;
        }
    }

    #endregion

    #region Methods

    internal Favourite GetFavouriteByName(string favouriteName)
    {
        return Helpers.Data.Favourites.GetFavouriteByName(favouriteName: favouriteName);
    }

    internal void RemoveFavouriteByName(string favouriteName)
    {
        Helpers.Data.Favourites.RemoveFavouriteByName(favouriteName: favouriteName);
    }

    /// <summary>
    ///     Reloads cbx_Favourites items and autocompletesource from FrmMainApp.Favourites
    /// </summary>
    internal void ClearReloadFavouritesDropDownValues()
    {
        AutoCompleteStringCollection autoCompleteCustomSource = [];
        cbx_Favourites.Items.Clear();
        foreach (Favourite favourite in Favourites)
        {
            _ = autoCompleteCustomSource.Add(value: favourite.FavouriteName);
            _ = cbx_Favourites.Items.Add(item: favourite.FavouriteName);
        }

        cbx_Favourites.AutoCompleteSource = AutoCompleteSource.CustomSource;
        cbx_Favourites.AutoCompleteCustomSource = autoCompleteCustomSource;
    }

}

#endregion

#region ControlExtensions

public static class ControlExtensions
{
    /// <summary>
    ///     Makes sure the Control in question gets doubleBufferPropertyInfo enabled/disabled.
    ///     ...Realistically we're using this to assign doubleBufferPropertyInfo = enabled to the main listView.
    ///     ...This helps stop the flickering on updating the various data points and/or rows (Items).
    ///     Also I can't seem to move this off to HelperControlAndMessageBoxHandling
    /// </summary>
    /// <param name="control">The Control that needs the value assigned</param>
    /// <param name="enable">Bool true or false (aka on or off)</param>
    public static void DoubleBuffered(this Control control,
                                      bool enable)
    {
        PropertyInfo doubleBufferPropertyInfo = control.GetType()
                                                       .GetProperty(
                                                            name: "DoubleBuffered",
                                                            bindingAttr: BindingFlags
                                                                            .Instance |
                                                                         BindingFlags.NonPublic);
        doubleBufferPropertyInfo.SetValue(obj: control, value: enable, index: null);
    }
}

#endregion
