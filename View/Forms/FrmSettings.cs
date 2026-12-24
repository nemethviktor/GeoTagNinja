using NLog;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Exif;
using GeoTagNinja.Helpers.FileSystem;
using GeoTagNinja.Helpers.Localisation;
using GeoTagNinja.Helpers.Startup;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Helpers.Update;
using GeoTagNinja.Model;
using GeoTagNinja.View.Dialogs;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using WinFormsDarkThemerNinja;
using static GeoTagNinja.Helpers.UI.HelperControlAndMessageBoxHandling;
using static GeoTagNinja.View.FileList.FileListView;
using static GeoTagNinja.Model.FileListColumns;
using static System.String;

namespace GeoTagNinja.View.Forms;

public partial class FrmSettings : Form
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private static List<Control> _lstTpgApplicationControls = []; // do not rename
    private static List<Control> _lstTpgGeoNamesControls = []; // do not rename
    private static bool _importHasBeenProcessed;
    private string _languageSavedInSQL;
    private bool _nowLoadingSettingsData;

    private readonly List<string> _rbtGeoNamesLanguage =
    [
        "rbt_UseGeoNamesLocalLanguage",
        "rbt_TryUseGeoNamesLanguage"
    ];

    private readonly List<string> _rbtMapColourOptions =
    [
        "rbt_MapColourModeNormal",
        "rbt_MapColourModeDarkInverse",
        "rbt_MapColourModeDarkPale"
    ];

    private readonly List<string> _rbtStartupFolderOptions =
    [
        "rbt_SetStartup_Folder",
        "rbt_UseLastUsedFolder"
    ];

    private readonly List<string> _checkBoxesWithTrueDefaultValue =
        ["ckb_AlwaysRecenterMap", "ckb_SyncGeoKeywords", "ckb_ShowChangelogAfterUpdate", "ckb_CheckForUpdates"];

    /// <summary>
    ///     This Form provides an interface for the user to edit various app and file-specific settings.
    /// </summary>
    public FrmSettings()
    {
        InitializeComponent();
        FrmHelp.Attach(form: this, topicId: "settings");
        AddCodeCreatedCheckBox(name: "ckb_SyncGeoKeywords");
        AddCodeCreatedCheckBox(name: "ckb_ShowChangelogAfterUpdate");
        AddCodeCreatedCheckBox(name: "ckb_CheckForUpdates");
        AddCodeCreatedCheckBox(name: "ckb_EnableVideoFiles");
        AddFfmpegPathControls();

        // this one is largely responsible for disabling the detection of "new" (changed) data. (ie when going from "noting" to "something")
        _nowLoadingSettingsData = true;
        AssignControlLabelsAndValues();
        // (see UpdateCheckPolicy.ForceOffOnLegacyWindows, armed): when update checks are locked off the box shows
        // as unticked and can't be changed, and neither can the pre-release one, which then has nothing to act on.
        // Done while loading, so neither is queued for saving.
        if (UpdateCheckPolicy.IsLockedOff)
        {
            if (Controls.Find(key: "ckb_CheckForUpdates", searchAllChildren: true).FirstOrDefault() is CheckBox updatesBox)
            {
                updatesBox.Checked = false;
                updatesBox.Enabled = false;
            }

            ckb_UpdateCheckPreRelease.Enabled = false;
        }
        _nowLoadingSettingsData = false;
    }

    /// <summary>
    /// Initializes and assigns labels and values to controls within the form, including populating language selection
    /// ComboBoxes and restoring saved user preferences.
    /// </summary>
    /// <remarks>This method retrieves all relevant controls from the various tab pages,
    /// populates language selection ComboBoxes with both native and English names, and selects the previously saved
    /// language if available. It also assigns text values to other controls as needed. This method should be called
    /// during form initialization to ensure controls are properly configured for user interaction.</remarks>
    /// <summary>
    ///     Adds a checkbox (the "keep keywords in step with the location" one, the "show what changed after an update"
    ///     one) under the others in the Application group. They are added in code (before the controls are read and
    ///     labelled, which finds them by name like any other; the caption is the Strings.resx entry of the same name)
    ///     rather than in the designer so the designer file stays untouched; the group grows if the new row does not
    ///     fit and the tab page scrolls.
    /// </summary>
    /// <param name="name">The control's name, which is also its setting id and its caption's resource name.</param>
    private void AddCodeCreatedCheckBox(string name)
    {
        int bottom = 0;
        foreach (Control child in gbx_AppSettings.Controls)
        {
            // only the left column, where the checkboxes are stacked
            if (child.Left < 100)
            {
                bottom = Math.Max(val1: bottom, val2: child.Bottom);
            }
        }

        CheckBox checkBox = new()
        {
            Name = name,
            AutoSize = true,
            UseVisualStyleBackColor = true,
            Location = new Point(x: 15, y: bottom + 6)
        };
        checkBox.CheckStateChanged += Any_ckb_CheckStateChanged;
        gbx_AppSettings.Controls.Add(value: checkBox);
        gbx_AppSettings.Height = Math.Max(val1: gbx_AppSettings.Height, val2: checkBox.Bottom + 12);
    }

    /// <summary>
    ///     Adds the row for the optional ffmpeg path (a label, a text box and a Browse button) under everything else in
    ///     the Application group, in code like the code-created checkboxes. The names are the setting id and the captions'
    ///     resource names. A path that does not point at a file or a folder holding ffmpeg is shown in red; whether it
    ///     really is ffmpeg is checked when a video needs a picture (see <c>VideoFrameProvider</c>).
    /// </summary>
    private void AddFfmpegPathControls()
    {
        int bottom = 0;
        foreach (Control child in gbx_AppSettings.Controls)
        {
            bottom = Math.Max(val1: bottom, val2: child.Bottom);
        }

        Label label = new()
        {
            Name = "lbl_FfmpegPath",
            AutoSize = true,
            Location = new Point(x: 15, y: bottom + 12)
        };
        TextBox textBox = new()
        {
            Name = "tbx_FfmpegPath",
            Width = 320,
            Location = new Point(x: 15, y: label.Bottom + 20)
        };
        Button browse = new()
        {
            Name = "btn_FfmpegBrowse",
            AutoSize = true,
            UseVisualStyleBackColor = true,
            Location = new Point(x: textBox.Right + 6, y: textBox.Top - 1)
        };

        textBox.TextChanged += Any_tbx_TextChanged;
        textBox.TextChanged += (sender,
                                args) =>
        {
            TextBox box = (TextBox)sender;
            box.ForeColor = string.IsNullOrWhiteSpace(value: box.Text) ||
                            VideoFrameProvider.ResolveFfmpegPath(configured: box.Text) != null
                ? SystemColors.WindowText
                : Color.Firebrick;
        };
        browse.Click += (sender,
                         args) =>
        {
            using OpenFileDialog dialog = new()
            {
                Filter = "ffmpeg|ffmpeg.exe|*.exe|*.exe", // a program name: nothing to translate
                CheckFileExists = true
            };
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                textBox.Text = dialog.FileName;
            }
        };

        gbx_AppSettings.Controls.Add(value: label);
        gbx_AppSettings.Controls.Add(value: textBox);
        gbx_AppSettings.Controls.Add(value: browse);
        gbx_AppSettings.Height = Math.Max(val1: gbx_AppSettings.Height, val2: textBox.Bottom + 12);
    }

    private void AssignControlLabelsAndValues()
    {
        ControlTextApplier.ReturnControlText(
            control: this, senderForm: this);

        // Gets the various controls' labels and values (eg "latitude" and "51.002")
        _lstTpgApplicationControls = ControlTraversal
                                    .GetAllControls(control: tpg_Application)
                                    .ToList();
        _lstTpgGeoNamesControls = ControlTraversal.GetAllControls(control: tpg_GeoNames)
                                                 .ToList();

        IEnumerable<Control> controls = ControlTraversal.GetAllControls(control: this);
        if (controls != null)
        {
            foreach (Control control in controls)
            {
                // Note to self: do not remove this block. 
                // The two comboboxes work differently than other items.
                string parentNameToUse = GetParentNameToUse(control: control);

                // Part 1: Fill the comboboxes
                // We want to have something like "Français [French]"
                if (control == cbx_Language ||
                    control == cbx_TryUseGeoNamesLanguage)
                {
                    ComboBox cbx = (ComboBox)control;
                    List<string> languageList = control == cbx_Language
                        ? LanguageManager.GetTranslatedLanguages()
                        : FrmMainApp.DTLanguageMapping.AsEnumerable()
                                                 .Select(selector: r => r.Field<string>(columnName: "languageCode"))
                                                 .ToList();
                    DataTable dt = new();
                    string native;
                    string english;
                    _ = dt.Columns.Add(columnName: "id");
                    _ = dt.Columns.Add(columnName: "displayValue");
                    foreach (string alreadyTranslatedLanguage in languageList)
                    {
                        DataRow dr = dt.NewRow();
                        dr[columnName: "id"] = alreadyTranslatedLanguage; // "en"

                        native =
                            SessionDataTables.DataGetFirstOrDefaultFromDataTable(
                                dataTableIn: FrmMainApp.DTLanguageMapping,
                                dataColumnFilter: "languageCode", dataColumnReturn: "languageNative",
                                keyEqualsWhat: alreadyTranslatedLanguage);
                        english = SessionDataTables.DataGetFirstOrDefaultFromDataTable(
                            dataTableIn: FrmMainApp.DTLanguageMapping,
                            dataColumnFilter: "languageCode", dataColumnReturn: "languageEnglish",
                            keyEqualsWhat: alreadyTranslatedLanguage);
                        dr[columnName: "displayValue"] = $"{native} [{english}]";

                        dt.Rows.Add(row: dr);
                    }

                    cbx.ValueMember = "id";
                    cbx.DisplayMember = "displayValue";
                    cbx.DataSource = dt;

                    // Part 2: select the saved value if there is one.
                    // legacy code was that this would be something like "English" or "French" but i want it to be the character mapping

                    _languageSavedInSQL =
                        (ApplicationSettings.DataReadSQLiteSettings(
                            dataTable: HelperVariables.DtHelperDataApplicationSettings,
                            settingTabPage: parentNameToUse,
                            settingId: cbx.Name
                        ) ?? HelperVariables.AppLanguage ?? HelperVariables.DefaultEnglishString).ToLower().Substring(startIndex: 0, length: 2);

                    native =
                        SessionDataTables.DataGetFirstOrDefaultFromDataTable(
                            dataTableIn: FrmMainApp.DTLanguageMapping,
                            dataColumnFilter: "languageCode", dataColumnReturn: "languageNative",
                            keyEqualsWhat: _languageSavedInSQL);
                    english = SessionDataTables.DataGetFirstOrDefaultFromDataTable(
                        dataTableIn: FrmMainApp.DTLanguageMapping,
                        dataColumnFilter: "languageCode", dataColumnReturn: "languageEnglish",
                        keyEqualsWhat: _languageSavedInSQL);
                    string longLanguageVal = $"{native} [{english}]";

                    for (int i = 0; i < cbx.Items.Count; i++)
                    {
                        string value = cbx.GetItemText(item: cbx.Items[index: i]);
                        if (value == longLanguageVal)
                        {
                            cbx.SelectedIndex = i;
                            break;
                        }
                    }
                }

                else
                {
                    ControlTextApplier.ReturnControlText(control: control,
                        senderForm: this,
                        parentNameToUse: parentNameToUse);
                }
            }
        }
    }

    /// <summary>
    ///     The groupboxes on tpg_Application interfere with the Parent Name logic so this corrects/fakes that.
    /// </summary>
    /// <param name="control">The Control to check if it sits in tpg_Application</param>
    /// <returns>The actual Parent Name if tpg_Application isn't a parent or string literal "tpg_Application" if it is.</returns>
    private static string GetParentNameToUse(Control control)
    {
        string parentNameToUse = null;
        try
        {
            parentNameToUse = control.Parent.Name;
        }
        catch
        {
            // nothing
        }

        if (_lstTpgApplicationControls.Contains(item: control) ||
            _lstTpgGeoNamesControls.Contains(item: control))
        {
            // yeah this is parentNameToUse = "tpg_Application" on purpose.
            // Bad planning to be fair but i split the tpg_Application into two tpgs at some point by which time users'
            // SQLite databases would have tpg_Application as a value for these keys
            parentNameToUse = "tpg_Application";
        }

        return parentNameToUse;
    }

    /// <summary>
    /// Handles the Load event of the settings form, initializing controls and loading user preferences from application
    /// settings.
    /// </summary>
    /// <remarks>This method populates form controls with values from persisted settings, sets up file
    /// extension lists, and configures UI elements based on user preferences. It is called automatically when the form
    /// is loaded. Changes made during this event ensure that the form reflects the current application state and user
    /// configuration.</remarks>
    /// <param name="sender">The source of the event, typically the settings form instance.</param>
    /// <param name="e">An EventArgs object containing event data.</param>
    private void FrmSettings_Load(object sender,
                                  EventArgs e)
    {
        // set basics
        CancelButton = btn_Generic_Cancel;
        AcceptButton = btn_Generic_OK;

        // this one is largely responsible for disabling the detection of "new" (changed) data. (ie when going from "noting" to "something
        _nowLoadingSettingsData = true;

        // load file extensions
        lbx_fileExtensions.Items.Clear();
        foreach (string ext in
                 SupportedFileExtensions.AllCompatibleExtensions())
        {
            if (!HelperVariables.UserSettingEnableVideoFiles &&
                SupportedFileExtensions.IsVideoFile(fileNameOrExtension: ext.Split('\t')[0]))
            {
                continue;
            }

            _ = lbx_fileExtensions.Items.Add(item: ext);
        }

        // get values by name
        IEnumerable<Control> controls = ControlTraversal.GetAllControls(control: this);
        if (controls != null)
        {
            foreach (Control control in controls)
            {
                string parentNameToUse = GetParentNameToUse(control: control);

                {
                    if (control is TextBox tbx)
                    {
                        try
                        {
                            tbx.Text = ApplicationSettings
                               .DataReadSQLiteSettings(
                                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                                    settingTabPage: parentNameToUse,
                                    settingId: control.Name
                                );
                        }
                        catch (InvalidOperationException) // nonesuch
                        {
                            tbx.Text = "";
                        }
                    }
                    else if (control is CheckBox ckb)
                    {
                        try
                        {
                            ckb.CheckState = ApplicationSettings
                               .DataReadCheckBoxSettingTrueOrFalse(
                                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                                    settingTabPage: parentNameToUse,
                                    settingId: ckb.Name,
                                    defaultValue: _checkBoxesWithTrueDefaultValue.Contains(ckb.Name))
                                ? CheckState.Checked
                                : CheckState.Unchecked;
                        }
                        catch (InvalidOperationException) // nonesuch
                        {
                            ckb.CheckState = CheckState.Unchecked;
                        }
                    }
                    else if (control is NumericUpDown nud)
                    {
                        string nudTempValue =
                            ApplicationSettings.DataReadSQLiteSettings(
                                dataTable: HelperVariables.DtHelperDataApplicationSettings,
                                settingTabPage: parentNameToUse,
                                settingId: control.Name
                            );

                        if (nudTempValue != null)
                        {
                            nud.Value = Convert.ToInt32(value: nudTempValue);
                            nud.Text = nudTempValue;
                        }
                        else
                        {
                            switch (nud.Name)
                            {
                                case "nud_ChoiceOfferCount":
                                    nud.Value = 1;
                                    nud.Text = "1";
                                    break;
                                case "nud_ChoiceRadius":
                                    nud.Value = 10;
                                    nud.Text = "10";
                                    break;
                                default:
                                    nud.Value = 1;
                                    break;
                            }
                        }
                    }
                    else if (control is RadioButton rbt)
                    {
                        try
                        {
                            rbt.Checked = ApplicationSettings
                               .DataReadCheckBoxSettingTrueOrFalse(
                                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                                    settingTabPage: parentNameToUse,
                                    settingId: rbt.Name,
                                    defaultValue: false);
                        }
                        catch (InvalidOperationException) // nonesuch
                        {
                            rbt.Checked = false;
                        }
                    }
                }
            }
        }

        // (re)set cbx_TryUseGeoNamesLanguage 
        if (rbt_UseGeoNamesLocalLanguage.Checked)
        {
            HelperVariables.APILanguageToUse = "local";
            cbx_TryUseGeoNamesLanguage.Enabled = false;
        }
        else
        {
            cbx_TryUseGeoNamesLanguage.Enabled = true;
        }

        // (re)set the map colour mode
        if (rbt_MapColourModeDarkPale.Checked)
        {
            HelperVariables.UserSettingMapColourMode = "DarkPale";
        }
        else if (rbt_MapColourModeDarkInverse.Checked)
        {
            HelperVariables.UserSettingMapColourMode = "DarkInverse";
        }
        else
        {
            HelperVariables.UserSettingMapColourMode =
                "Normal"; // technically we could just ignore this
        }

        // ensure that there _is_ a setting for UserSettingUseLastUsedFolderAsStartup
        // this could be a situation when the user updates to the app version newly containing this feature
        if (!rbt_SetStartup_Folder.Checked && !rbt_UseLastUsedFolder.Checked)
        {
            rbt_SetStartup_Folder.Checked = true;
        }

        _nowLoadingSettingsData = false;

        LoadCustomRulesDGV();
        LoadCustomCityLogicDGV();

        tbx_ARCGIS_APIKey.UseSystemPasswordChar = !ckb_ShowPassword_ARCGIS_APIKey.Checked;
        tbx_GeoNames_Pwd.UseSystemPasswordChar = !ckb_ShowPassword_GeoNames.Checked;
        tbx_GeoNames_UserName.UseSystemPasswordChar = !ckb_ShowUserName_GeoNames.Checked;

        ThemeHelper.ApplyTo(control: this);
    }

    /// <summary>
    ///     Loads up the datagridview from SQLite.
    ///     Some of the columns are dropdowns (technically DataGridViewComboBoxColumn) so they need to have a few extra
    ///     settings loaded.
    /// </summary>
    private void LoadCustomRulesDGV()
    {
        // Read the SQL
        HelperVariables.DtCustomRules = CustomRules.DataReadSQLiteCustomRules();
        dgv_CustomRules.AutoGenerateColumns = false;

        // Bind data
        BindingSource source = [];
        source.DataSource = HelperVariables.DtCustomRules;
        dgv_CustomRules.DataSource = source;

        // 01a get list of country codes
        Dictionary<string, string> clh_CountryCodeOptions = refreshClh_CountryCodeOptions(
            ckb_IncludePredeterminedCountries: ApplicationSettings
               .DataReadCheckBoxSettingTrueOrFalse(
                    dataTable: HelperVariables.DtHelperDataApplicationSettings,
                    settingTabPage: "tpg_CustomRules",
                    settingId: "ckb_IncludePredeterminedCountries",
                    defaultValue: false));

        // 01b transfer to screen 
        // Country (e.g. United Kingdom)
        DataGridViewComboBoxColumn clh_CountryCode = new()
        {
            DataPropertyName = "CountryCode",
            Name = HelperVariables.COL_NAME_PREFIX + FileListColumns.COUNTRY_CODE,
            HeaderText = ReturnControlText(
                controlName: HelperVariables.COL_NAME_PREFIX + FileListColumns.COUNTRY,
                fakeControlType: FakeControlTypes.ColumnHeader),
            DataSource = clh_CountryCodeOptions.ToList(), // needs to be a list
            ValueMember = "Key",
            DisplayMember = "Value"
        };

        // 02a fill dropdown 
        // 02b transfer to screen 
        // What (e.g.: "AdminName1", "AdminName2")
        DataGridViewComboBoxColumn clh_DataPointName = new()
        {
            DataPropertyName = "DataPointName",
            Name = "clh_DataPointName",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_DataPointName")
        };

        foreach (string itemName in CustomRulesMetadata.CustomRulesDataSources())
        {
            _ = clh_DataPointName.Items.Add(item: itemName);
        }

        // 03a get values
        DataGridViewComboBoxColumn clh_DataPointConditionType = new()
        {
            DataPropertyName = "DataPointConditionType",
            Name = "clh_DataPointConditionType",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_DataPointConditionType")
        };

        // 03b fill dropdown
        // If (e.g.: "Is", "Contains")
        foreach (string itemName in CustomRulesMetadata.CustomRulesDataConditions())
        {
            _ = clh_DataPointConditionType.Items.Add(item: itemName);
        }

        // 04
        // Value (e.g.: "Greater London")
        DataGridViewTextBoxColumn clh_DataPointConditionValue = new()
        {
            DataPropertyName = "DataPointConditionValue",
            Name = "clh_DataPointConditionValue",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_DataPointConditionValue")
        };

        // 05 
        // Then (e.g. "City", "State")
        DataGridViewComboBoxColumn clh_TargetPointName = new()
        {
            DataPropertyName = "TargetPointName",
            Name = "clh_TargetPointName",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_TargetPointName")
        };

        foreach (SourcesAndAttributes.ElementAttribute itemName in
                 CustomRulesMetadata.CustomRulesDataTargets())
        {
            _ = clh_TargetPointName.Items.Add(item: itemName.ToString());
        }

        // 06
        // Becomes (e.g.: "AdminName1","AdminName2"... + Null (empty)" + Custom)
        DataGridViewComboBoxColumn clh_TargetPointOutcome = new()
        {
            DataPropertyName = "TargetPointOutcome",
            Name = "clh_TargetPointOutcome",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_TargetPointOutcome")
        };

        foreach (string itemName in CustomRulesMetadata.CustomRulesDataSources(isOutcome: true))
        {
            _ = clh_TargetPointOutcome.Items.Add(item: itemName);
        }

        // 07 Becomes (custom value)
        DataGridViewTextBoxColumn clh_TargetPointOutcomeCustom = new()
        {
            DataPropertyName = "TargetPointOutcomeCustom",
            Name = "clh_TargetPointOutcomeCustom",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_TargetPointOutcomeCustom")
        };

        // Add cols to DGV
        dgv_CustomRules.Columns.AddRange(
            clh_CountryCode,
            clh_DataPointName,
            clh_DataPointConditionType,
            clh_DataPointConditionValue,
            clh_TargetPointName,
            clh_TargetPointOutcome,
            clh_TargetPointOutcomeCustom
        );
    }

    /// <summary>
    ///     Loads the custom city logic data into the DataGridView (dgv_CustomCityLogic) from the SQLite database.
    ///     The method first reads the data from the SQLite database into a DataTable (DtCustomCityLogic).
    ///     It then sets up the DataGridView with two columns: 'CountryCode' and 'TargetPointNameCustomCityLogic'.
    ///     The 'CountryCode' column is populated with a list of country codes and countries, and is read-only.
    ///     The 'TargetPointNameCustomCityLogic' column is populated with a list of items from the CustomCityLogicDataSources.
    /// </summary>
    private void LoadCustomCityLogicDGV()
    {
        HelperVariables.DtCustomCityLogic = CustomCityAllocationRules
           .DataReadSQLiteCustomCityAllocationLogic();
        dgv_CustomCityLogic.AutoGenerateColumns = false;

        BindingSource source = [];
        source.DataSource = HelperVariables.DtCustomCityLogic;
        dgv_CustomCityLogic.DataSource = source;

        Dictionary<string, string> clh_CountryCodeOptions =
            refreshClh_CountryCodeOptions(ckb_IncludePredeterminedCountries: true);
        DataGridViewComboBoxColumn clh_CountryCode = new()
        {
            DataPropertyName = "CountryCode",
            Name = HelperVariables.COL_NAME_PREFIX + FileListColumns.COUNTRY_CODE,
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: HelperVariables.COL_NAME_PREFIX + FileListColumns.COUNTRY),
            DataSource = clh_CountryCodeOptions.ToList(), // needs to be a list
            ValueMember = "Key",
            DisplayMember = "Value",
            ReadOnly = true
        };

        DataGridViewComboBoxColumn clh_TargetPointNameCustomCityLogic = new()
        {
            DataPropertyName = "TargetPointNameCustomCityLogic",
            Name = "clh_TargetPointNameCustomCityLogic",
            HeaderText = ReturnControlText(
                fakeControlType: FakeControlTypes.ColumnHeader,
                controlName: "clh_TargetPointNameCustomCityLogic")
        };

        // e.g.: "AdminName1","AdminName2"... 
        foreach (string itemName in CustomRulesMetadata.CustomCityLogicDataSources())
        {
            _ = clh_TargetPointNameCustomCityLogic.Items.Add(item: itemName);
        }

        dgv_CustomCityLogic.Columns.AddRange(
            clh_CountryCode,
            clh_TargetPointNameCustomCityLogic
        );
    }

    /// <summary>
    ///     Refreshes the list that feeds the country-codes column. Separated because it would also be called when the relevant
    ///     checkbox changes.
    /// </summary>
    /// <returns>KVP list of country codes and countries</returns>
    private static Dictionary<string, string> refreshClh_CountryCodeOptions(bool ckb_IncludePredeterminedCountries)
    {
        Dictionary<string, string> clh_CountryCodeOptions = [];
        // e.g. "GBR//United Kingdom of...."
        foreach (DataRow dataRow in HelperVariables.DtIsoCountryCodeMapping.Rows)
        {
            clh_CountryCodeOptions.Add(key: dataRow[columnName: "ISO_3166_1A3"]
                   .ToString()
              , value: dataRow[columnName: "Country"]
                   .ToString());
        }

        // if _do not_ IncludeNonPredeterminedCountries then remove those
        if (!ckb_IncludePredeterminedCountries)
        {
            foreach (DataRow dataRow in HelperVariables.DtIsoCountryCodeMapping.Rows)
            {
                string countryCode = dataRow[columnName: "ISO_3166_1A3"]
                   .ToString();
                if (!HelperVariables.LstCityNameIsUndefined.Contains(item: countryCode))
                {
                    _ = clh_CountryCodeOptions.Remove(key: dataRow[columnName: "ISO_3166_1A3"]
                       .ToString()
                    );
                }
            }
        }

        return clh_CountryCodeOptions;
    }

    #region DGVs

    /// <summary>
    ///     Handles the RowValidating event of the dgv_CustomRules DataGridView.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The DataGridViewCellCancelEventArgs instance containing the event data.</param>
    /// <remarks>
    ///     This method validates the data in the "clh_TargetPointOutcome" column of the DataGridView.
    ///     If the value of the "clh_TargetPointOutcome" cell is "Custom" and the corresponding "clh_TargetPointOutcomeCustom"
    ///     cell is empty,
    ///     it cancels the event, preventing the user from leaving the cell until a valid value is entered, and displays a
    ///     warning message.
    /// </remarks>
    private void dgv_CustomRules_RowValidating(object sender,
                                               DataGridViewCellCancelEventArgs e)
    {
        if (e.ColumnIndex ==
            // ReSharper disable once PossibleNullReferenceException
            dgv_CustomRules.Columns[columnName: "clh_TargetPointOutcome"]
                           .Index)
        {
            string clh_TargetPointOutcomeValue = Convert.ToString(
                value: (dgv_CustomRules.Rows[index: e.RowIndex]
                                       .Cells[columnName: "clh_TargetPointOutcome"] as
                    DataGridViewComboBoxCell)?.EditedFormattedValue);

            string clh_TargetPointOutcomeCustomValue = Convert.ToString(
                value: (dgv_CustomRules.Rows[index: e.RowIndex]
                                       .Cells[columnName: "clh_TargetPointOutcomeCustom"]
                    as DataGridViewTextBoxCell)?.EditedFormattedValue);
            if (clh_TargetPointOutcomeValue == "Custom" &&
                IsNullOrEmpty(value: clh_TargetPointOutcomeCustomValue))
            {
                e.Cancel = true;
                Themer.ShowMessageBox(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_FrmSettings_dgv_CustomRules_CustomOutcomeCannotBeEmpty",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Warning,
                    buttons: MessageBoxButtons.OK);
            }
        }
    }

    /// <summary>
    ///     Displays an error msg if DGV failed validation
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void dgv_CustomRules_DataError(object sender,
                                           DataGridViewDataErrorEventArgs e)
    {
        if (e.Exception != null &&
            e.Context == DataGridViewDataErrorContexts.Commit)
        {
            Themer.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmSettings_dgv_CustomRules_ColumnCannotBeEmpty",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                icon: MessageBoxIcon.Warning,
                buttons: MessageBoxButtons.OK);
        }
    }

    #endregion

    #region Events

    /// <summary>
    ///     Handles the event where user clicks Cancel. Clears pre-Q and hides form.
    ///     ...Should be updated to use DTs rather than actual tables but it's low-pri.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void btn_Generic_Cancel_Click(object sender,
                                          EventArgs e)
    {
        HelperVariables.DtHelperDataApplicationSettingsPreQueue.Clear();
        Hide();
    }

    /// <summary>
    ///     Handles the event where user clicks OK. Writes settings to SQLite and refreshes data where necessary.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    /// <remarks>
    ///     The main body of this only fires if _importHasBeenProcessed = false; the reason for this is that OK writes to the
    ///     SQLite file based on what's _in_ the Form whereas the Import logic doesn't change the Form per se.
    ///     While I could probably import into the settings' write-queue rather than the database file itself, at the moment
    ///     it's too much hassle to code and would need a pretty major rewrite.
    /// </remarks>
    private void btn_Generic_OK_Click(object sender,
                                      EventArgs e)
    {
        bool languageChanged = false;
        if (!_importHasBeenProcessed)
        {
            IEnumerable<Control> controls = ControlTraversal.GetAllControls(control: this);
            if (controls != null)
            {
                foreach (Control control in controls)
                {
                    if (control is CheckBox ckb)
                    {
                        if ((ckb.Font.Style & FontStyle.Bold) != 0)
                        {
                            // strictly speaking for ckb_UseDarkMode we don't need to restart the app and the checker could be called here but it'd need another loop.
                            if (ckb == ckb_UseImperialNotMetric ||
                                ckb == ckb_UseDarkMode
                               )
                            {
                                WarnUserToRestartApp();
                            }
                        }
                    }

                    if (control is ComboBox cbx)
                    {
                        // if modified
                        if ((cbx.Font.Style & FontStyle.Bold) != 0)
                        {
                            if (cbx == cbx_Language)
                            {
                                // no restart needed: the new language is applied below, once saved, and the main
                                // form re-translates itself when this dialog closes (FrmMainApp.ReapplyLanguage).
                                languageChanged = true;
                            }
                            else if (cbx == cbx_TryUseGeoNamesLanguage)
                            {
                                IEnumerable<KeyValuePair<string, string>> result =
                                    LanguageLists.GetISO_639_1_Languages()
                                       .Where(predicate: kvp =>
                                            kvp.Value ==
                                            cbx.Text);

                                HelperVariables.APILanguageToUse = result.FirstOrDefault()
                                                                         .Key;
                            }
                        }
                    }

                    if (control is RadioButton rbt)
                    {
                        // this needs to be an IF rather than an ELSE IF
                        if (_rbtGeoNamesLanguage.Contains(item: rbt.Name))
                        {
                            // (rbt.Font.Style & FontStyle.Bold) here means that there has been a change of state and it needs saving
                            if ((rbt.Font.Style & FontStyle.Bold) != 0 &&
                                rbt.Checked)
                            {
                                ComboBox cbxLng = cbx_TryUseGeoNamesLanguage;
                                if (rbt == rbt_UseGeoNamesLocalLanguage)
                                {
                                    HelperVariables.APILanguageToUse = "local";
                                    cbxLng.Enabled = false;
                                }
                                else if (rbt == rbt_TryUseGeoNamesLanguage)
                                {
                                    cbxLng.Enabled = true;
                                    IEnumerable<KeyValuePair<string, string>> result =
                                        LanguageLists.GetISO_639_1_Languages()
                                           .Where(
                                                predicate: kvp =>
                                                    kvp.Value ==
                                                    cbxLng.SelectedItem
                                                          .ToString());

                                    HelperVariables.APILanguageToUse = result
                                                                      .FirstOrDefault()
                                                                      .Key;
                                }
                            }
                        }
                        else if (_rbtMapColourOptions.Contains(item: rbt.Name))
                        {
                            if ((rbt.Font.Style & FontStyle.Bold) != 0 &&
                                rbt.Checked)
                            {
                                HelperVariables.UserSettingMapColourMode =
                                    rbt.Name.Replace(oldValue: "rbt_MapColourMode",
                                        newValue: "");
                            }
                        }

                        else if (_rbtStartupFolderOptions.Contains(item: rbt.Name))
                        {
                            HelperVariables.UserSettingUseLastUsedFolderAsStartup = rbt_UseLastUsedFolder.Checked;
                        }
                    }
                }
            }

            ApplicationSettings.DataTransferSQLiteSettingsFromPreQueue();

            if (languageChanged)
            {
                // re-reads cbx_Language from the settings just saved; sets AppLanguage and the UI culture.
                _ = AppStartup.AppStartupReadAppLanguage();
            }
        }

        HelperVariables.DtHelperDataApplicationSettingsPreQueue.Clear();

        // refresh user data
        _ = AppStartup.AppStartupApplyDefaults(settingTabPage: "tpg_Application",
            actuallyRunningAtStartup: false);

        AppStartup.AppStartupGetOverwriteBlankToponomy();
        AppStartup.AppStartupGetToponomyRadiusAndMaxRows();
        CustomRules.DataWriteSQLiteCustomRules();
        CustomCityAllocationRules.DataWriteSQLiteCustomCityAllocationLogic();
        // read back/refresh lists.
        _ = AppStartup.AppStartupReadCustomCityLogic();

        // in case it changed or something.
        HelperVariables.DtCustomRules = CustomRules.DataReadSQLiteCustomRules();
        Hide();
    }

    /// <summary>
    ///     Handles the event when user clicks to browse for a default startup folder.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void Pbx_Browse_Startup_Folder_Click(object sender,
                                                 EventArgs e)
    {
        fbd_StartupFolder.Description = ReturnControlText(
                fakeControlType: FakeControlTypes.RadioButton,
                controlName: "rbt_SetStartup_Folder"
            );

        if (fbd_StartupFolder.ShowDialog() == DialogResult.OK)
        {
            tbx_Startup_Folder.Text = fbd_StartupFolder.SelectedPath;
        }
    }

    /// <summary>
    ///     This handles the listbox in the file-specific tab. Basically for each file type we have different settings
    ///     ...such as for JPGs (probably) don't create a sidecar XMP but for RAW files (probably) do.
    ///     ...This pairs up the file extensions with their setting values.
    /// </summary>
    /// <param name="sender">SettingTabPage name</param>
    /// <param name="e">Unused</param>
    private void Lbx_fileExtensions_SelectedIndexChanged(object sender,
                                                         EventArgs e)
    {
        _nowLoadingSettingsData = true;
        // try to load subcontrol values here
        foreach (Control subctrl in tpg_FileOptions.Controls)
        {
            if (subctrl is CheckBox box)
            {
                object lbi = lbx_fileExtensions.SelectedItem;
                string tmpCtrlName = $"{lbi.ToString()
                                           .Split('\t')
                                           .FirstOrDefault()}_{subctrl.Name}";

                string settingTabPage = ((Control)sender).Parent.Name;

                // a value waiting in the pre-queue is a genuine unsaved change -> bold.
                string pendingVal = ApplicationSettings.DataReadSQLiteSettings(
                    dataTable: HelperVariables.DtHelperDataApplicationSettingsPreQueue,
                    settingTabPage: settingTabPage,
                    settingId: tmpCtrlName
                );

                if (pendingVal != null)
                {
                    box.Checked = bool.Parse(value: pendingVal);
                    box.Font = new Font(prototype: box.Font, newStyle: FontStyle.Bold);
                }
                else
                {
                    // otherwise show the saved value (or the extension's default) as unchanged.
                    string savedVal = ApplicationSettings.DataReadSQLiteSettings(
                        dataTable: HelperVariables.DtHelperDataApplicationSettings,
                        settingTabPage: settingTabPage,
                        settingId: tmpCtrlName
                    );

                    if (savedVal != null)
                    {
                        box.Checked = bool.Parse(value: savedVal);
                    }
                    else if (box == ckb_OverwriteOriginal)
                    {
                        box.Checked = true;
                    }
                    else if (box == ckb_AddXMPSideCar)
                    {
                        string tmpCtrlGroup = lbi.ToString()
                                                 .Split('\t')
                                                 .Last()
                                                 .ToLower();

                        box.Checked = tmpCtrlGroup.Contains(value: "raw") ||
                            tmpCtrlGroup.Contains(value: "tiff") ||
                            tmpCtrlGroup.Contains(value: "dng");
                    }
                    else // shouldn't be any at this point
                    {
                        box.Checked = false;
                    }

                    box.Font = new Font(prototype: box.Font, newStyle: FontStyle.Regular);
                }

                if (tmpCtrlName.Contains(value: "ckb_ProcessOriginalFile"))
                {
                    ckb_ResetFileDateToCreated.Enabled = box.Checked;
                }
            }
        }

        _nowLoadingSettingsData = false;
    }

    /// <summary>
    ///     Sets the default selection to the first item in fileOptions
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void tpg_FileOptions_Enter(object sender,
                                       EventArgs e)
    {
        // at this point lbx_fileExtensions.SelectedIndex == 0;
        if (lbx_fileExtensions.SelectedItems.Count == 0)
        {
            lbx_fileExtensions.SelectedIndex = 0;
        }
    }

    /// <summary>
    ///     Handles the event where any rbt's checkstate changed.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void Any_rbt_CheckedChanged(object sender,
                                        EventArgs e)
    {
        if (!_nowLoadingSettingsData)
        {
            RadioButton rbt = (RadioButton)sender;
            GroupBox gbx = (GroupBox)rbt.Parent;
            gbx.Font = new Font(prototype: gbx.Font, newStyle: FontStyle.Bold);

            string actualParentName = rbt.Parent.Name;
            switch (actualParentName)
            {
                case "gbx_GeoNamesLanguageSettings":
                    if (rbt == rbt_UseGeoNamesLocalLanguage)
                    {
                        cbx_TryUseGeoNamesLanguage.Enabled = !rbt.Checked;
                    }

                    break;
                case "gbx_Startup_Folder":
                    pbx_Browse_Startup_Folder.Enabled = rbt_SetStartup_Folder.Checked;
                    break;
                case "gbx_MapColourMode":
                    // also set the other values to False
                    IEnumerable<Control> controls = ControlTraversal.GetAllControls(control: gbx_MapColourMode);
                    foreach (Control control in controls)
                    {
                        RadioButton rbtTest = (RadioButton)control;
                        if (!rbtTest.Checked)
                        {
                            DeleteAndWriteToDtPreQueue(settingTabPage: "tpg_Application",
                                settingId: rbtTest.Name,
                                settingValue: "false");
                        }
                    }

                    break;
            }

            // stick it into settings-Q

            string parentNameToUse = GetParentNameToUse(control: (Control)sender);
            DeleteAndWriteToDtPreQueue(settingTabPage: parentNameToUse, settingId: rbt.Name,
                settingValue: rbt.Checked.ToString().ToLower());
        }
    }

    /// <summary>
    ///     Deletes rows from <see cref="HelperVariables.DtHelperDataApplicationSettingsPreQueue" /> and adds new data.
    /// </summary>
    /// <param name="settingTabPage"></param>
    /// <param name="settingId"></param>
    /// <param name="settingValue"></param>
    private static void DeleteAndWriteToDtPreQueue(string settingTabPage,
                                                   string settingId,
                                                   string settingValue)
    {
        HelperVariables.DtHelperDataApplicationSettingsPreQueue.AcceptChanges();
        foreach (DataRow row in HelperVariables.DtHelperDataApplicationSettingsPreQueue.Rows)
        {
            if (row[columnName: "settingTabPage"].ToString() == settingTabPage &&
                row[columnName: "settingId"].ToString() == settingId)
            {
                row.Delete();
            }
        }

        HelperVariables.DtHelperDataApplicationSettingsPreQueue.AcceptChanges();
        DataRow drPreQueue = HelperVariables.DtHelperDataApplicationSettingsPreQueue.NewRow();
        drPreQueue[columnName: "settingTabPage"] = settingTabPage;
        drPreQueue[columnName: "settingId"] = settingId;
        drPreQueue[columnName: "settingValue"] = settingValue;

        HelperVariables.DtHelperDataApplicationSettingsPreQueue.Rows.Add(row: drPreQueue);
    }

    /// <summary>
    ///     Handles the event where any checkbox's true/false value changes. If changed makes them bold and queues up for
    ///     saving.
    /// </summary>
    /// <param name="sender">The Control in question</param>
    /// <param name="e">Unused</param>
    private void Any_ckb_CheckStateChanged(object sender,
                                           EventArgs e)
    {
        if (!_nowLoadingSettingsData)
        {
            CheckBox ckb = (CheckBox)sender;
            ckb.Font = new Font(prototype: ckb.Font, newStyle: FontStyle.Bold);
            object lbi = null;
            if (ckb.Parent == tpg_FileOptions)
            {
                lbi = lbx_fileExtensions.SelectedItem;
            }

            string controlName = lbi != null
    ? $"{lbi.ToString()
                      .Split('\t')
                      .FirstOrDefault()}_{ckb.Name}"
    : ckb.Name;
            if (controlName == "ckb_EnableVideoFiles" &&
                ckb.Checked)
            {
                // video is experimental and read-only for now: say so before it is relied on
                Themer.ShowMessageBox(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_Helper_WarningVideoExperimental",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: MessageBoxIcon.Warning,
                    buttons: MessageBoxButtons.OK);
            }

            if (controlName == "ckb_ReplaceBlankToponyms")
            {
                tbx_ReplaceBlankToponyms.Enabled = ckb.Checked;
            }

            if (controlName == "ckb_IncludePredeterminedCountries")
            {
                Dictionary<string, string> clh_CountryCodeOptions =
                    refreshClh_CountryCodeOptions(
                        ckb_IncludePredeterminedCountries:
                        ckb_IncludePredeterminedCountries.Checked);
                DataGridViewComboBoxColumn clh_CountryCode =
                    (DataGridViewComboBoxColumn)dgv_CustomRules.Columns[
                        columnName: "clh_CountryCode"];
                if (clh_CountryCode != null) // shouldn't really be null but just in case.
                {
                    BindingList<KeyValuePair<string, string>> bindingList =
                        [with(
                            list: clh_CountryCodeOptions.ToList())];
                    clh_CountryCode.DataSource = bindingList;
                    clh_CountryCode.DisplayMember = "Value";
                    clh_CountryCode.ValueMember = "Key";
                }
            }

            // stick it into settings-Q 
            string parentNameToUse = GetParentNameToUse(control: (Control)sender);
            DeleteAndWriteToDtPreQueue(settingTabPage: parentNameToUse, settingId: controlName,
                settingValue: ckb.Checked.ToString().ToLower());
        }
    }

    /// <summary>
    ///     Handles the event where any textbox's value changes. If changed makes them bold and queues up for saving.
    /// </summary>
    /// <param name="sender">The Control in question</param>
    /// <param name="e">Unused</param>
    private void Any_tbx_TextChanged(object sender,
                                     EventArgs e)
    {
        if (!_nowLoadingSettingsData)
        {
            TextBox tbx = (TextBox)sender;
            tbx.Font = new Font(prototype: tbx.Font, newStyle: FontStyle.Bold);

            // stick it into settings-Q 
            string parentNameToUse = GetParentNameToUse(control: (Control)sender);
            DeleteAndWriteToDtPreQueue(settingTabPage: parentNameToUse, settingId: tbx.Name,
                settingValue: tbx.Text);
        }
    }

    /// <summary>
    ///     Handles the event where any combobox's dropdown/text has changed.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void Any_cbx_TextChanged(object sender,
                                     EventArgs e)
    {
        if (!_nowLoadingSettingsData)
        {
            ComboBox cbx = (ComboBox)sender;
            cbx.Font = new Font(prototype: cbx.Font, newStyle: FontStyle.Bold);
            string settingValue = cbx.Text;

            if (cbx == cbx_Language ||
                cbx == cbx_TryUseGeoNamesLanguage)
            {
                // convert e.g. "Français [French]" to "fr"
                // we can't just take the first two characters because for example 
                // { "an", "aragonés [Aragonese]" },
                // { "ar", "اللغة العربية [Arabic]" },
                // ... start with "ar" but they aren't the same.

                string language = cbx.Text.Split('[')
                                     .First().Trim();

                string iso2char =
                    SessionDataTables.DataGetFirstOrDefaultFromDataTable(
                        dataTableIn: FrmMainApp.DTLanguageMapping,
                        dataColumnFilter: "languageNative", dataColumnReturn: "languageCode", keyEqualsWhat: language);

                settingValue = iso2char;
            }

            // stick it into settings-Q
            string parentNameToUse = GetParentNameToUse(control: (Control)sender);
            DeleteAndWriteToDtPreQueue(settingTabPage: parentNameToUse, settingId: cbx.Name,
                settingValue: settingValue);
        }
    }

    /// <summary>
    ///     Handles the event where any nud's value changed.
    /// </summary>
    /// <param name="sender">Unused</param>
    /// <param name="e">Unused</param>
    private void Any_nud_ValueChanged(object sender,
                                      EventArgs e)
    {
        NumericUpDown nud = (NumericUpDown)sender;
        if (!_nowLoadingSettingsData)
        {
            nud.Font = new Font(prototype: nud.Font, newStyle: FontStyle.Bold);

            // stick it into settings-Q 
            string parentNameToUse = GetParentNameToUse(control: (Control)sender);
            DeleteAndWriteToDtPreQueue(settingTabPage: parentNameToUse, settingId: nud.Name,
                settingValue: nud.Value.ToString(provider: CultureInfo.InvariantCulture));
        }

        if (nud == nud_ChoiceRadius)
        {
            string tmpLabelText =
                ControlResourceManager.GetResourceValue(control: lbl_Generic_Miles,
                    location: "Strings");

            lbl_Generic_Miles.Text =
                $"({Math.Round(d: nud.Value / (decimal)1.60934, decimals: 2)
                        .ToString(provider: CultureInfo.CurrentCulture)} {tmpLabelText})"
                ;
        }
    }

    /// <summary>
    ///     Disables AcceptButton -> so that user can't hit "Enter" because it wouldn't be saved. VS is a bit silly.
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void Any_nud_Enter(object sender,
                               EventArgs e)
    {
        AcceptButton = null;
    }

    /// <summary>
    ///     Reinstates AcceptButton
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void Any_nud_Leave(object sender,
                               EventArgs e)
    {
        AcceptButton = btn_Generic_OK;
    }

    /// <summary>
    ///     Launches the browser to open the link in the richtextbox
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void rbx_CustomRulesExplanation_LinkClicked(object sender,
                                                        LinkClickedEventArgs e)
    {
        _ = Process.Start(fileName: e.LinkText);
    }

    /// <summary>
    ///     Handles the Click event of the btn_ResetToDefaults control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs" /> instance containing the event data.</param>
    /// <remarks>
    ///     This method resets the custom city allocation rules to their default values, clears the data grid view columns,
    ///     reloads the custom city logic data grid view, and displays a message box with information about the operation.
    /// </remarks>
    private void btn_ResetToDefaults_Click(object sender,
                                           EventArgs e)
    {
        CustomCityAllocationRules
           .DataWriteSQLiteCustomCityAllocationLogicDefaults(resetToDefaults: true);
        // reload
        dgv_CustomCityLogic.Columns.Clear();
        LoadCustomCityLogicDGV();
        Themer.ShowMessageBox(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_GenericDone",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: MessageBoxIcon.Information,
            buttons: MessageBoxButtons.OK);
    }

    /// <summary>
    ///     Shows or hides the ArcGIS Key value
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void ckb_ShowPassword_ARCGIS_APIKey_CheckedChanged(object sender,
                                                               EventArgs e)
    {
        tbx_ARCGIS_APIKey.UseSystemPasswordChar = !ckb_ShowPassword_ARCGIS_APIKey.Checked;
    }

    private void ckb_ShowPassword_GeoNames_CheckedChanged(object sender,
                                                          EventArgs e)
    {
        tbx_GeoNames_Pwd.UseSystemPasswordChar = !ckb_ShowPassword_GeoNames.Checked;
    }

    /// <summary>
    ///     Shows or hides the GeoNames username. GeoNames only looks at the username, so it is masked like a secret.
    /// </summary>
    private void ckb_ShowUserName_GeoNames_CheckedChanged(object sender,
                                                          EventArgs e)
    {
        tbx_GeoNames_UserName.UseSystemPasswordChar = !ckb_ShowUserName_GeoNames.Checked;
    }

    #endregion

    #region Import-export

    /// <summary>
    ///     Handles the Click event of the ExportSettings button.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs" /> instance containing the event data.</param>
    /// <remarks>
    ///     This method initiates the process of exporting the settings. It first gathers the settings to be exported by
    ///     showing a dialog with checkboxes.
    ///     If the user chooses to proceed with the export (by not selecting "no"), a SaveFileDialog is shown where the user
    ///     can choose the location and name of the exported SQLite database file.
    ///     The settings are then exported to the chosen file. If an error occurs during the export, a MessageBox is shown with
    ///     the error message.
    /// </remarks>
    private void btn_ExportSettings_Click(object sender,
                                          EventArgs e)
    {
        Dictionary<string, string> checkboxDictionary = GetCheckboxDictionary();

        Dictionary<string, string> buttonsDictionary = GetButtonsDictionary();

        List<string> ItemsToExport = DialogWithOrWithoutCheckBox.DisplayAndReturnList(
            labelText: ReturnControlText(
                controlName: "mbx_FrmSettings_QuestionWhatToExport",
                fakeControlType: FakeControlTypes.MessageBox),
            caption: ReturnControlText(
                controlName: MessageBoxCaption.Question
                                              .ToString(),
                fakeControlType: FakeControlTypes.MessageBoxCaption),
            buttonsDictionary: buttonsDictionary,
            orientation: "Vertical",
            checkboxesDictionary: checkboxDictionary);

        // ignore the whole thing if "no" is part of the output
        // probably impossible that _neither_ of them are in the list but in case i missed something...
        if (!ItemsToExport.Contains(item: "no") &&
            ItemsToExport.Contains(item: "yes"))
        {
            using SaveFileDialog exportFileDialog = new();
            exportFileDialog.Filter = "SQLite Databasee|*.db";
            exportFileDialog.Title = "Save a SQLite File";
            exportFileDialog.FileName = $"GeoTagNinja_Settings_Export_{DateTime.Now:yyyyMMdd_HHmm}";
            _ = exportFileDialog.ShowDialog();

            // If the file name is not an empty string open it for saving.
            if (exportFileDialog.FileName != "")
            {
                try
                {
                    File.Copy(
                        sourceFileName: HelperVariables.SettingsDatabaseFilePath,
                        destFileName: Path.Combine(exportFileDialog.FileName),
                        overwrite: true);
                    SettingsExport.DataExportSettings(
                        settingsToExportList: ItemsToExport,
                        exportFilePath: Path.Combine(exportFileDialog.FileName));
                }
                catch (Exception)
                {
                    Themer.ShowMessageBox(
                        message: HelperControlAndMessageBoxHandling.ReturnControlText(
                            controlName: "mbx_FrmSettings_ErrorExportFailed",
                            fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                        icon: MessageBoxIcon.Error,
                        buttons: MessageBoxButtons.OK);
                }
            }
        }
    }

    /// <summary>
    ///     Handles the Click event of the Import Settings button.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">An EventArgs that contains the event data.</param>
    /// <remarks>
    ///     This method opens a dialog for the user to select a database file to import.
    ///     If a file is selected, it displays another dialog with checkboxes for the user to select specific items to import.
    ///     If the user confirms the selection, the method calls the DataImportSettings method to import the selected items
    ///     from the chosen database file.
    /// </remarks>
    private void btn_ImportSettings_Click(object sender,
                                          EventArgs e)
    {
        string? databaseFileToImport = GetDatabaseFileToImport();
        if (databaseFileToImport is not null)
        {
            Dictionary<string, string> checkboxDictionary = GetCheckboxDictionary();

            Dictionary<string, string> buttonsDictionary = GetButtonsDictionary();

            List<string> ItemsToImport = DialogWithOrWithoutCheckBox.DisplayAndReturnList(
                labelText: ReturnControlText(
                    controlName: "mbx_FrmSettings_QuestionWhatToImport",
                    fakeControlType: FakeControlTypes.MessageBox),
                caption: ReturnControlText(
                    controlName: MessageBoxCaption
                                .Question.ToString(),
                    fakeControlType: FakeControlTypes.MessageBoxCaption),
                buttonsDictionary: buttonsDictionary,
                orientation: "Vertical",
                checkboxesDictionary: checkboxDictionary);

            // ignore the whole thing if "no" is part of the output
            // probably impossible that _neither_ of them are in the list but in case i missed something...
            if (!ItemsToImport.Contains(item: "no") &&
                ItemsToImport.Contains(item: "yes"))
            {
                try
                {
                    _importHasBeenProcessed = SettingsImport.DataImportSettings(
                        settingsToImportList: ItemsToImport,
                        importFilePath: databaseFileToImport);
                }
                catch (Exception ex)
                {
                    // the import rolls itself back, so the settings database is whatever it was beforehand. There
                    // is no global exception handler, so without this a bad file takes the whole app down.
                    Log.Error(message: $"Error: {ex.Message}");
                    Themer.ShowMessageBox(
                        message: HelperControlAndMessageBoxHandling.ReturnControlText(
                                     controlName: "mbx_FrmSettings_ErrorImportFailed",
                                     fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox) +
                                 ex.Message,
                        icon: MessageBoxIcon.Error,
                        buttons: MessageBoxButtons.OK);
                }

                // this is done so that the user doesn't end up clicking OK and then triggering a re-save of what they may have queued up against warnings.
                // Cancel clears the write queue but since the database would have been overwritten that's a reasonable logical path to take.
                if (_importHasBeenProcessed)
                {
                    WarnUserToRestartApp();
                    btn_Generic_Cancel.PerformClick();
                }
            }
        }

        return;

        static string GetDatabaseFileToImport()
        {
            OpenFileDialog openFileDialog = new()
            {
                Filter = "SQLite Database files (*.db)|*.db", // no need to translate.
                Title = ReturnControlText(
                    controlName: "ofd_Settings_GetDatabaseFileToImport_SelectDatabaseFile",
                    fakeControlType: FakeControlTypes.OpenFileDialog)
            };
            return openFileDialog.ShowDialog() == DialogResult.OK ? openFileDialog.FileName : null;
        }
    }

    /// <summary>
    ///     Prompts the user to restart the application.
    /// </summary>
    private void WarnUserToRestartApp()
    {
#if !DEBUG
        Themer.ShowMessageBox(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmSettings_PleaseRestartApp",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
            icon: MessageBoxIcon.Warning,
            buttons: MessageBoxButtons.OK);

#endif
    }

    /// <summary>
    ///     Creates and returns a dictionary representing buttons in the diaLog.
    ///     Each key-value pair in the dictionary represents a button, where the key is the text displayed on the button,
    ///     and the value is the return value when the button is clicked.
    /// </summary>
    /// <returns>A dictionary of string pairs representing the buttons in the diaLog.</returns>
    private static Dictionary<string, string> GetButtonsDictionary()
    {
        Dictionary<string, string> buttonsDictionary = new()
        {
            {
                ReturnControlText(
                    fakeControlType: FakeControlTypes.Button,
                    controlName: "Generic_OK"
                ),
                "yes" // that's ok
            },
            {
                ReturnControlText(
                    fakeControlType: FakeControlTypes.Button,
                    controlName: "Generic_Cancel"
                ),
                "no" // that's ok
            }
        };
        return buttonsDictionary;
    }

    /// <summary>
    ///     Creates and returns a dictionary representing checkboxes for the settings import/export dialog.
    ///     Each key-value pair in the dictionary represents a checkbox, where the key is the text displayed next to the
    ///     checkbox,
    ///     and the value is the name of the corresponding `SettingsImportExportOptions` enum value.
    /// </summary>
    /// <returns>A dictionary of string pairs representing the checkboxes in the settings import/export diaLog.</returns>
    private static Dictionary<string, string> GetCheckboxDictionary()
    {
        Dictionary<string, string> checkboxDictionary = [];
        foreach (string name in Enum.GetNames(
                     enumType: typeof(SettingsImportExportOptions)))
        {
            checkboxDictionary.Add(key:
                ReturnControlText(
                    fakeControlType: FakeControlTypes.CheckBox,
                    controlName: $"ckb_ImportExport_{name}"), value: name);
        }

        return checkboxDictionary;
    }

    #endregion

}