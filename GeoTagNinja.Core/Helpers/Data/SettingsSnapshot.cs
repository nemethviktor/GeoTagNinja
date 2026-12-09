using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace GeoTagNinja.Helpers.Data;

/// <summary>
///     An editable copy of the <c>settings</c> table for the Settings dialog: the dialog edits this, and only OK
///     writes the difference (<see cref="ChangedRows" />). Cancel simply drops it, so nothing has to be undone.
///     (The WinForms dialog tracked changes by making the control's font bold and queued them in a pre-queue table.)
/// </summary>
internal sealed class SettingsSnapshot
{
    internal const string FileOptionsTab = "tpg_FileOptions";

    private readonly Dictionary<(string Tab, string Id), string> _original = [];
    private readonly Dictionary<(string Tab, string Id), string> _current = [];

    /// <summary>Copies the rows of a settings table (columns settingTabPage, settingId, settingValue).</summary>
    internal SettingsSnapshot(DataTable settings)
    {
        foreach (DataRow row in settings.Rows)
        {
            (string, string) key = ($"{row[columnName: "settingTabPage"]}", $"{row[columnName: "settingId"]}");
            string value = $"{row[columnName: "settingValue"]}";
            _original[key: key] = value;
            _current[key: key] = value;
        }
    }

    /// <summary>The value, or <paramref name="fallback" /> if no row exists (a blank value counts as present).</summary>
    internal string Get(string tab, string id, string fallback = "")
    {
        return _current.TryGetValue(key: (tab, id), value: out string value) ? value : fallback;
    }

    internal bool GetBool(string tab, string id, bool fallback = false)
    {
        return _current.TryGetValue(key: (tab, id), value: out string value) ? value == "true" : fallback;
    }

    internal int GetInt(string tab, string id, int fallback = 0)
    {
        return _current.TryGetValue(key: (tab, id), value: out string value) &&
               int.TryParse(s: value, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int number)
            ? number
            : fallback;
    }

    internal void Set(string tab, string id, string value)
    {
        _current[key: (tab, id)] = value ?? "";
    }

    internal void SetBool(string tab, string id, bool value) => Set(tab: tab, id: id, value: value ? "true" : "false");

    /// <summary>Numbers are stored invariantly, whatever the user's culture.</summary>
    internal void SetInt(string tab, string id, int value) =>
        Set(tab: tab, id: id, value: value.ToString(provider: CultureInfo.InvariantCulture));

    /// <summary>True if anything differs from what was loaded.</summary>
    internal bool IsChanged => ChangedRows().Count > 0;

    /// <summary>True if this one setting differs from what was loaded.</summary>
    internal bool IsChangedValue(string tab, string id)
    {
        bool hadOriginal = _original.TryGetValue(key: (tab, id), value: out string before);
        bool hasCurrent = _current.TryGetValue(key: (tab, id), value: out string after);
        return hadOriginal != hasCurrent || before != after;
    }

    /// <summary>The rows to write on OK: only settings whose value changed (or that did not exist before).</summary>
    internal List<AppSettingContainer> ChangedRows()
    {
        List<AppSettingContainer> result = [];
        foreach (KeyValuePair<(string Tab, string Id), string> pair in _current)
        {
            if (!_original.TryGetValue(key: pair.Key, value: out string before) || before != pair.Value)
            {
                result.Add(item: new AppSettingContainer
                {
                    TableName = "settings",
                    SettingTabPage = pair.Key.Tab,
                    SettingId = pair.Key.Id,
                    SettingValue = pair.Value
                });
            }
        }

        return result;
    }

    /// <summary>
    ///     The tab page a control's setting is stored under. The Application and GeoNames tabs both store under
    ///     <c>tpg_Application</c> (the old dialog's behaviour, which existing databases and the importer rely on).
    /// </summary>
    internal static string TabForControl(string tabControlName)
    {
        return tabControlName == "tpg_GeoNames" ? "tpg_Application" : tabControlName;
    }

    /// <summary>
    ///     The default of one of the four per-file-type options (<c>ckb_AddXMPSideCar</c>, <c>ckb_OverwriteOriginal</c>,
    ///     <c>ckb_ProcessOriginalFile</c>, <c>ckb_ResetFileDateToCreated</c>). One definition, used both to seed the
    ///     database and by the dialog when a row is missing (the dialog's own fallback used to differ from the seed).
    /// </summary>
    /// <param name="controlName">The option's setting id without the extension prefix.</param>
    /// <param name="extension">The extension without a dot, e.g. "cr2".</param>
    /// <param name="group">The extension's group text from the supported list, e.g. "Raw" (case-insensitive).</param>
    internal static bool FileOptionDefault(string controlName, string extension, string group)
    {
        string lowerGroup = (group ?? "").ToLowerInvariant();
        bool rawOrTiff = lowerGroup.Contains(value: "raw") || lowerGroup.Contains(value: "tiff");
        return controlName switch
        {
            "ckb_AddXMPSideCar" => SupportedFileExtensions.FileExtensionsThatUseXMP().Contains(value: extension),
            "ckb_ProcessOriginalFile" => !rawOrTiff,
            "ckb_ResetFileDateToCreated" => rawOrTiff,
            "ckb_OverwriteOriginal" => true,
            _ => false
        };
    }
}
