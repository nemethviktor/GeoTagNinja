using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using System;
using System.IO;

namespace GeoTagNinja.Avalonia.Themes;

/// <summary>
///     Keeps one appearance preference (the theme id, the text size id) as a row of the shared SQLite settings table,
///     tab page <c>generic</c> (where the Windows 7 notice flag lives too). Settings are looked up by key, so the
///     WinForms app and older builds simply never ask for these rows and ignore them.
///     <para>
///         Only usable once the database has been opened by <c>AvaloniaStartup</c>, so the stored value is applied after
///         start-up, not before. The first time, a value left in the old text file (<c>%APPDATA%\GeoTagNinja\avalonia-*.txt</c>,
///         used before the settings database was available) is moved into the database and the file is deleted.
///     </para>
/// </summary>
internal sealed class SqlitePreferenceStore(string settingId,
                                            string legacyFileName) : IThemePreferenceStore, ITextSizePreferenceStore
{
    private const string TabPage = "generic";

    private string LegacyPath => Path.Combine(
        path1: Environment.GetFolderPath(folder: Environment.SpecialFolder.ApplicationData),
        path2: "GeoTagNinja",
        path3: legacyFileName);

    public string Load()
    {
        string stored = ApplicationSettings.DataReadSQLiteSettings(
            dataTable: HelperVariables.DtHelperDataApplicationSettings,
            settingTabPage: TabPage,
            settingId: settingId);
        if (stored != null)
        {
            return stored;
        }

        // One-time move from the old text file.
        try
        {
            if (File.Exists(path: LegacyPath))
            {
                string legacy = File.ReadAllText(path: LegacyPath).Trim();
                if (legacy.Length > 0)
                {
                    Write(value: legacy);
                    File.Delete(path: LegacyPath);
                    return legacy;
                }
            }
        }
        catch (IOException)
        {
            // Not worth an error box; the default applies.
        }

        return null;
    }

    public void Save(string themeId)
    {
        Write(value: themeId);
    }

    void ITextSizePreferenceStore.Save(string id)
    {
        Write(value: id);
    }

    private void Write(string value)
    {
        ApplicationSettings.DataWriteSQLiteSettings(settingsToWrite:
        [
            new AppSettingContainer { TableName = "settings", SettingTabPage = TabPage, SettingId = settingId, SettingValue = value }
        ]);
    }
}
