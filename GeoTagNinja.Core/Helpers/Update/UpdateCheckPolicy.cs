using System;

namespace GeoTagNinja.Helpers.Update;

/// <summary>
///     Decides whether this run may go online to look for a newer GeoTagNinja or ExifTool.
/// </summary>
/// <remarks>
///     Normally that is the user's "Check for updates" setting (<see cref="HelperVariables.UserSettingCheckForUpdates" />,
///     on by default; when on, the checks run at most once a week, see <c>APIVersionCheckers</c>).
///     <para>
///         Old Windows: the move to Avalonia (GeoTagNinja 2.0) needs .NET 10 and Windows 10 version 1809 (build
///         17763) or newer. Windows 7, 8, 8.1 and older Windows 10 builds can never use an update released after this
///         build, so there is no point offering one (see <c>LegacyWindowsNotice.CannotRunNextVersion</c>).
///         <see cref="ForceOffOnLegacyWindows" /> turns the checks off for good there (and greys the setting out, see
///         <see cref="IsLockedOff" />). It is <b>armed</b> in the last WinForms release (1.20). The app's manifest
///         declares Windows 10/11 support, so the version Windows reports is the real one.
///     </para>
/// </remarks>
internal static class UpdateCheckPolicy
{
    /// <summary>
    ///     Armed. When true, update checks are permanently off on Windows versions that cannot run 2.0, whatever the user's setting says.
    /// </summary>
    internal const bool ForceOffOnLegacyWindows = true;

    /// <summary>
    ///     True when the user's choice is overridden to "off" and cannot be changed (only ever true on Windows 7, 8, 8.1 and Windows 10 before 1809 once
    ///     <see cref="ForceOffOnLegacyWindows" /> is armed). The Settings checkbox shows it as unticked and disabled.
    /// </summary>
    internal static bool IsLockedOff => IsLockedOffFor(osVersion: Environment.OSVersion.Version,
        forceOffOnLegacyWindows: ForceOffOnLegacyWindows);

    /// <summary>
    ///     True when the app may check for updates now: the setting is on and it is not locked off.
    /// </summary>
    internal static bool IsEnabled => IsEnabledFor(userSetting: HelperVariables.UserSettingCheckForUpdates,
        osVersion: Environment.OSVersion.Version,
        forceOffOnLegacyWindows: ForceOffOnLegacyWindows);

    /// <summary>The pure form of <see cref="IsLockedOff" />, so it can be tested without an old Windows machine.</summary>
    internal static bool IsLockedOffFor(Version osVersion,
                                        bool forceOffOnLegacyWindows)
    {
        return forceOffOnLegacyWindows && Startup.LegacyWindowsNotice.CannotRunNextVersion(osVersion: osVersion);
    }

    /// <summary>The pure form of <see cref="IsEnabled" />.</summary>
    internal static bool IsEnabledFor(bool userSetting,
                                      Version osVersion,
                                      bool forceOffOnLegacyWindows)
    {
        return userSetting && !IsLockedOffFor(osVersion: osVersion, forceOffOnLegacyWindows: forceOffOnLegacyWindows);
    }
}
