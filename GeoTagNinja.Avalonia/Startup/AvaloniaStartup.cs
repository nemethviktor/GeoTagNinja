using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Model;
using NLog;
using NLog.Config;
using NLog.Targets;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GeoTagNinja.Avalonia.Startup;

/// <summary>
///     The Avalonia app's start-up: sets up logging, then runs the same shared Core steps as the WinForms
///     <c>FrmMainApp</c> (settings database, defaults, language, favourites, rules) and starts ExifTool.
/// </summary>
internal static class AvaloniaStartup
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>
    ///     Sends the log to <c>logfile-avalonia.txt</c> in the user data folder (a separate file, so it can't clash with a
    ///     WinForms GeoTagNinja running at the same time). Call before anything else logs.
    /// </summary>
    internal static void ConfigureLogging()
    {
        string logFileLocation = Path.Combine(path1: HelperVariables.UserDataFolderPath, path2: "logfile-avalonia.txt");
        try
        {
            if (File.Exists(path: logFileLocation))
            {
                File.Delete(path: logFileLocation);
            }
        }
        catch (IOException)
        {
            // Locked by another instance: append to it rather than fail to start.
        }

        LoggingConfiguration config = new();
        FileTarget logfile = new(name: "logfile")
        {
            FileName = logFileLocation,
            Layout = "${longdate}|${level:uppercase=true}|${callsite:includeNamespace=false:includeSourcePath=false:methodName=true}|${message:withexception=true}"
        };
#if DEBUG
        config.AddRule(minLevel: LogLevel.Trace, maxLevel: LogLevel.Fatal, target: logfile);
#else
        config.AddRule(minLevel: LogLevel.Info, maxLevel: LogLevel.Fatal, target: logfile);
#endif
        config.AddRule(minLevel: LogLevel.Info, maxLevel: LogLevel.Fatal, target: new ConsoleTarget(name: "logconsole"));
        LogManager.Configuration = config;
    }

    /// <summary>
    ///     Runs the shared start-up steps in dependency order (the WinForms app runs some in parallel behind its splash
    ///     screen; here they are quick enough to run one after the other) and then starts the ExifTool process that
    ///     every read and write goes through.
    /// </summary>
    internal static async Task RunAsync(Action<int> progress = null)
    {
        Log.Info(message: "Avalonia start-up: begin");

        // Settings written from here on (menus, the Settings dialog) must refresh the in-memory settings tables, as in
        // the WinForms app's Program.Main; without this hook only a restart would show them to the code that reads them.
        ApplicationSettings.ReloadSettingTables = () => _ = AppStartup.AppStartupReadSQLiteTables();
        void Step(int percent) => progress?.Invoke(obj: percent);
        Step(percent: 5);
        await SessionDataTables.GenericCreateDataTables();
        await AppStartup.AppStartupCreateDatabaseFile();
        await AppStartup.AppStartupWriteDefaultSettings();
        Step(percent: 25);
        await AppStartup.AppStartupReadSQLiteTables();
        Step(percent: 40);
        await AppStartup.AppStartupReadAppLanguage();
        await AppStartup.AppStartupReadCustomCityLogic();
        await AppStartup.AppStartupReadAPILanguage();
        await AppStartup.AppStartupApplyDefaults(settingTabPage: "tpg_Application", actuallyRunningAtStartup: true);
        Step(percent: 55);
        await LanguageTZ.DataReadCountryCodeDataFromWikipediaData();
        Step(percent: 75);

        AppStartup.AppStartupLoadFavourites();
        AppStartup.AppStartupLoadCustomRules();
        AppStartup.AppStartupGetOverwriteBlankToponomy();
        AppStartup.AppStartupGetToponomyRadiusAndMaxRows();

        // Core's folder reader and the later write code both reach ExifTool through this shared collection.
        HelperVariables.DirectoryElements.ExifTool = new ExifTool();
        Step(percent: 90);
        Log.Info(message: "Avalonia start-up: done");
    }

    /// <summary>
    ///     The folder to open first: the one given on the command line if it exists, else the remembered or default one
    ///     (the same rule as WinForms).
    /// </summary>
    /// <param name="folderToLaunchIn">The first command-line argument, or null.</param>
    internal static string GetStartFolder(string folderToLaunchIn)
    {
        return AppStartup.AppSetupInitialiseStartupFolder(folderToLaunchIn: folderToLaunchIn);
    }
}
