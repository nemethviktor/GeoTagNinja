using NLog;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using GeoTagNinja.Resources.Languages;
using System;
using System.Globalization;

namespace GeoTagNinja.Helpers.Startup;

/// <summary>
///     One-off warning for users of a Windows that GeoTagNinja 2.0 cannot run on (Windows 7, 8, 8.1 and Windows 10
///     before version 1809): this is the last version for them. The move to Avalonia needs .NET 10, which does not
///     run there. Shown once per settings database, whatever the build, so it
///     is independent of <see cref="UpgradeNotices" /> (which is keyed on the build and would also show it to new
///     users of an old Windows only if they happened to be upgrading).
/// </summary>
internal static class LegacyWindowsNotice
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private const string SettingTabPage = "generic";
    private const string SettingId = "legacyWindowsLastVersionNoticeShown";

    // The text lives in Strings.resx (mbx_LegacyWindowsLastVersionNotice) and is translated like everything else; this
    // English copy is only the fallback.
    internal const string Message =
        "This is the last version of GeoTagNinja that runs on your version of Windows." +
        "\r\n\r\n" +
        "GeoTagNinja 2.0 is built on Avalonia and .NET 10, which need Windows 10 version 1809 or newer. " +
        "Windows 7, 8, 8.1 and older builds of Windows 10 cannot run it, so automatic update checks are now switched off here (this also stops the automatic ExifTool updates; the ExifTool that comes with the app keeps working). This version stays available on GitHub." +
        "\r\n\r\n" +
        "This message is shown only once.";

    /// <summary>The oldest Windows that can run GeoTagNinja 2.0: Windows 10 version 1809 (build 17763).</summary>
    internal static readonly Version MinimumForNextVersion = new(major: 10, minor: 0, build: 17763);

    /// <summary>True for a Windows that cannot run the next major version (anything before Windows 10 1809).</summary>
    internal static bool CannotRunNextVersion(Version osVersion)
    {
        return osVersion < MinimumForNextVersion;
    }

    /// <summary>Shows the notice if this Windows cannot run 2.0 and it has not been shown before. Never throws.</summary>
    internal static void ShowIfNeeded()
    {
        try
        {
            if (!CannotRunNextVersion(osVersion: Environment.OSVersion.Version))
            {
                return;
            }

            string shown = ApplicationSettings.DataReadSQLiteSettings(
                dataTable: HelperVariables.DtHelperDataApplicationSettings,
                settingTabPage: SettingTabPage,
                settingId: SettingId);
            if (shown == "1")
            {
                return;
            }

            // in the app's language (Strings.resx); the English constant is the fallback if the key is somehow missing
            string text = Strings.ResourceManager.GetString(name: "mbx_LegacyWindowsLastVersionNotice");
            UiServices.ShowMessageBox(message: string.IsNullOrWhiteSpace(value: text) ? Message : text, caption: "GeoTagNinja", icon: UiMessageIcon.Warning);

            ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite:
            [
                new AppSettingContainer
                {
                    TableName = "settings",
                    SettingTabPage = SettingTabPage,
                    SettingId = SettingId,
                    SettingValue = "1"
                }
            ]);
        }
        catch (Exception ex)
        {
            Log.Error(message: $"Legacy Windows notice - could not show: {ex.Message}");
        }
    }
}
