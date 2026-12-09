using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Geo;
using NUnit.Framework;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace GeoTagNinja.Tests;

/// <summary>
///     City assignment and custom rules (<see cref="ToponomyRules" />), the Settings dialog's working copies of them
///     and its settings snapshot, under every culture (rule matching ignores case, which is where culture bites).
/// </summary>
[TestFixtureSource(typeof(Cultures), nameof(Cultures.All))]
public class ToponomyRulesTests
{
    private readonly CultureInfo _culture;
    private CultureInfo _originalCulture;

    public ToponomyRulesTests(string cultureName)
    {
        _culture = new CultureInfo(name: cultureName);
    }

    [SetUp]
    public void SetUp()
    {
        _originalCulture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = _culture;
    }

    [TearDown]
    public void TearDown()
    {
        Thread.CurrentThread.CurrentCulture = _originalCulture;
    }

    private static readonly ToponomyFields Place = new(AdminName1: "Bayern",
                                                       AdminName2: "Oberbayern",
                                                       AdminName3: "Landkreis München",
                                                       AdminName4: "Gemeinde Ismaning",
                                                       ToponymName: "Ismaning");

    private static ToponomyRule Rule(string dataPoint = "AdminName1",
                                     string condition = "Is",
                                     string value = "bayern",
                                     string target = "City",
                                     string outcome = "Custom",
                                     string custom = "X",
                                     string country = "DEU")
    {
        return new ToponomyRule(CountryCode: country, DataPointName: dataPoint, ConditionType: condition,
                                ConditionValue: value, TargetName: target, Outcome: outcome, OutcomeCustom: custom);
    }

    private static ToponomyResult Run(int level = 0,
                                      bool include = false,
                                      bool stop = false,
                                      params ToponomyRule[] rules)
    {
        return ToponomyRules.Apply(fields: Place, countryCode: "DEU", cityAdminLevel: level, rules: rules,
                                   includePredeterminedCountries: include, stopProcessingRules: stop);
    }

    [Test]
    public void Undefined_country_uses_state_adminname1_and_city_toponym()
    {
        ToponomyResult r = Run();
        Assert.That(actual: (r.State, r.City, r.Sublocation), expression: Is.EqualTo(expected: ("Bayern", "Ismaning", "")));
    }

    [TestCase(1, "", "Bayern", "Ismaning")]
    [TestCase(2, "Bayern", "Oberbayern", "Ismaning")]
    [TestCase(3, "Bayern", "Landkreis München", "Ismaning")]
    [TestCase(4, "Bayern", "Gemeinde Ismaning", "Ismaning")]
    public void Predetermined_country_takes_the_city_from_its_admin_level(int level,
                                                                          string state,
                                                                          string city,
                                                                          string sublocation)
    {
        ToponomyResult r = Run(level: level);
        Assert.That(actual: (r.State, r.City, r.Sublocation), expression: Is.EqualTo(expected: (state, city, sublocation)));
    }

    [Test]
    public void Sublocation_is_cleared_when_it_equals_the_city()
    {
        ToponomyFields same = Place with { AdminName2 = "Ismaning" };
        ToponomyResult r = ToponomyRules.Apply(fields: same, countryCode: "DEU", cityAdminLevel: 2, rules: [],
                                               includePredeterminedCountries: false, stopProcessingRules: false);
        Assert.That(actual: r.Sublocation, expression: Is.EqualTo(expected: ""));
    }

    [TestCase("Is", "BAYERN", true)]
    [TestCase("Is", "Bay", false)]
    [TestCase("Contains", "AYER", true)]
    [TestCase("Contains", "xyz", false)]
    [TestCase("StartsWith", "BAY", true)]
    [TestCase("StartsWith", "ern", false)]
    [TestCase("EndsWith", "ERN", true)]
    [TestCase("EndsWith", "bay", false)]
    [TestCase("Unknown", "bayern", false)]
    public void Conditions_ignore_case(string condition,
                                       string value,
                                       bool matches)
    {
        ToponomyResult r = Run(rules: Rule(condition: condition, value: value, target: "City", outcome: "Custom", custom: "Hit"));
        Assert.That(actual: r.City == "Hit", expression: Is.EqualTo(expected: matches));
    }

    [Test]
    public void Turkish_dotless_i_matches_regardless_of_the_current_culture()
    {
        ToponomyFields turkish = new(AdminName1: "ISPARTA", AdminName2: "", AdminName3: "", AdminName4: "", ToponymName: "x");
        ToponomyResult r = ToponomyRules.Apply(fields: turkish, countryCode: "DEU", cityAdminLevel: 0,
                                               rules: [Rule(value: "isparta", target: "State", custom: "Hit")],
                                               includePredeterminedCountries: false, stopProcessingRules: false);
        Assert.That(actual: r.State, expression: Is.EqualTo(expected: "Hit"));
    }

    [Test]
    public void Empty_data_point_skips_the_rule()
    {
        ToponomyFields noAdmin4 = Place with { AdminName4 = "" };
        ToponomyResult r = ToponomyRules.Apply(fields: noAdmin4, countryCode: "DEU", cityAdminLevel: 0,
                                               rules: [Rule(dataPoint: "AdminName4", condition: "Contains", value: "", custom: "Hit")],
                                               includePredeterminedCountries: false, stopProcessingRules: false);
        Assert.That(actual: r.City, expression: Is.EqualTo(expected: "Ismaning"));
    }

    [TestCase("AdminName1", "Bayern")]
    [TestCase("AdminName2", "Oberbayern")]
    [TestCase("AdminName3", "Landkreis München")]
    [TestCase("AdminName4", "Gemeinde Ismaning")]
    [TestCase("ToponymName", "Ismaning")]
    [TestCase("Null (empty)", "")]
    [TestCase("Custom", "Custom text")]
    public void Outcomes(string outcome,
                         string expected)
    {
        ToponomyResult r = Run(rules: Rule(target: "Sublocation", outcome: outcome, custom: "Custom text"));
        Assert.That(actual: r.Sublocation, expression: Is.EqualTo(expected: expected));
    }

    [Test]
    public void Without_stop_processing_the_last_matching_rule_wins()
    {
        ToponomyResult r = Run(rules: [Rule(custom: "First"), Rule(custom: "Second")]);
        Assert.That(actual: r.City, expression: Is.EqualTo(expected: "Second"));
    }

    [Test]
    public void With_stop_processing_the_first_matching_rule_wins_per_target()
    {
        ToponomyResult r = Run(stop: true,
                               rules: [Rule(custom: "First"), Rule(custom: "Second"), Rule(target: "State", custom: "S")]);
        Assert.That(actual: (r.City, r.State), expression: Is.EqualTo(expected: ("First", "S")));
    }

    [Test]
    public void Rules_of_other_countries_do_not_apply()
    {
        ToponomyResult r = Run(rules: Rule(country: "FRA"));
        Assert.That(actual: r.City, expression: Is.EqualTo(expected: "Ismaning"));
    }

    [Test]
    public void Predetermined_country_ignores_rules_unless_included()
    {
        Assert.That(actual: Run(level: 2, rules: Rule()).City, expression: Is.EqualTo(expected: "Oberbayern"));
        Assert.That(actual: Run(level: 2, include: true, rules: Rule()).City, expression: Is.EqualTo(expected: "X"));
    }

    [Test]
    public void Included_predetermined_country_keeps_its_city_logic_where_no_rule_matches()
    {
        // The old code reset City/State/Sublocation to the undefined-country defaults after the rules ran, throwing the
        // city allocation away for any target no rule touched.
        ToponomyResult r = Run(level: 2, include: true, rules: Rule(value: "nomatch"));
        Assert.That(actual: (r.State, r.City, r.Sublocation), expression: Is.EqualTo(expected: ("Bayern", "Oberbayern", "Ismaning")));
    }

    [Test]
    public void FromTable_reads_rows_in_order_and_skips_deleted()
    {
        DataTable table = new();
        foreach (string c in new[] { "CountryCode", "DataPointName", "DataPointConditionType", "DataPointConditionValue", "TargetPointName", "TargetPointOutcome", "TargetPointOutcomeCustom" })
        {
            _ = table.Columns.Add(columnName: c);
        }

        _ = table.Rows.Add("DEU", "AdminName1", "Is", "a", "City", "Custom", "1");
        _ = table.Rows.Add("DEU", "AdminName1", "Is", "b", "City", "Custom", "2");
        table.AcceptChanges();
        table.Rows[index: 0].Delete();
        List<ToponomyRule> rules = ToponomyRules.FromTable(table: table);
        Assert.That(actual: rules.Select(selector: r => r.ConditionValue), expression: Is.EqualTo(expected: new[] { "b" }));
    }

    #region Working copies

    private static CustomRuleRow Row(string outcome = "Custom", string custom = "X", string value = "bayern")
    {
        return new CustomRuleRow
        {
            CountryCode = "DEU", DataPointName = "AdminName1", ConditionType = "Is", ConditionValue = value,
            TargetName = "City", Outcome = outcome, OutcomeCustom = custom
        };
    }

    [Test]
    public void Check_flags_empty_custom_outcome_and_empty_columns_and_unknown_values()
    {
        Assert.That(actual: CustomRulesWorkingCopy.Check(row: Row()), expression: Is.EqualTo(expected: RuleProblem.None));
        Assert.That(actual: CustomRulesWorkingCopy.Check(row: Row(custom: "  ")), expression: Is.EqualTo(expected: RuleProblem.CustomOutcomeEmpty));
        Assert.That(actual: CustomRulesWorkingCopy.Check(row: Row(outcome: "AdminName2", custom: "")), expression: Is.EqualTo(expected: RuleProblem.None));
        Assert.That(actual: CustomRulesWorkingCopy.Check(row: Row(value: "")), expression: Is.EqualTo(expected: RuleProblem.ColumnEmpty));
        CustomRuleRow unknown = Row();
        unknown.ConditionType = "Matches";
        Assert.That(actual: CustomRulesWorkingCopy.Check(row: unknown), expression: Is.EqualTo(expected: RuleProblem.UnknownValue));
    }

    [Test]
    public void Move_reorders_and_refuses_the_ends()
    {
        CustomRulesWorkingCopy copy = new(rows: [Row(custom: "a"), Row(custom: "b"), Row(custom: "c")]);
        Assert.That(actual: copy.Move(index: 0, delta: -1), expression: Is.False);
        Assert.That(actual: copy.Move(index: 2, delta: 1), expression: Is.False);
        Assert.That(actual: copy.Move(index: 0, delta: 1), expression: Is.True);
        Assert.That(actual: copy.Rows.Select(selector: r => r.OutcomeCustom), expression: Is.EqualTo(expected: new[] { "b", "a", "c" }));
    }

    [Test]
    public void FirstDuplicate_finds_a_repeated_rule_ignoring_case_of_the_value()
    {
        CustomRulesWorkingCopy copy = new(rows: [Row(value: "Bayern"), Row(custom: "other"), Row(value: "BAYERN")]);
        Assert.That(actual: copy.FirstDuplicate(), expression: Is.EqualTo(expected: 2));
    }

    [Test]
    public void Editing_the_working_copy_leaves_the_source_table_untouched()
    {
        DataTable table = new();
        foreach (string c in new[] { "CountryCode", "DataPointName", "DataPointConditionType", "DataPointConditionValue", "TargetPointName", "TargetPointOutcome", "TargetPointOutcomeCustom" })
        {
            _ = table.Columns.Add(columnName: c);
        }

        _ = table.Rows.Add("DEU", "AdminName1", "Is", "a", "City", "Custom", "1");
        CustomRulesWorkingCopy copy = new(table: table);
        copy.Rows[index: 0].OutcomeCustom = "changed";
        copy.Rows.Add(item: Row());
        Assert.That(actual: table.Rows.Count, expression: Is.EqualTo(expected: 1));
        Assert.That(actual: $"{table.Rows[index: 0][columnName: "TargetPointOutcomeCustom"]}", expression: Is.EqualTo(expected: "1"));
    }

    [Test]
    public void City_logic_reset_changes_only_the_copy()
    {
        CityLogicWorkingCopy copy = new(rows: [("DEU", "Undefined"), ("USA", "Undefined")]);
        copy.ResetToDefaults(allCountryCodes: ["DEU", "USA", "ATA", ""]);
        Assert.That(actual: copy.Rows, expression: Is.EqualTo(expected: new[] { ("DEU", "AdminName4"), ("USA", "AdminName3"), ("ATA", "Undefined") }));
    }

    [Test]
    public void City_logic_refuses_unknown_allocations_and_repeated_countries()
    {
        Assert.That(actual: new CityLogicWorkingCopy(rows: [("DEU", "AdminName9")]).FirstProblem(), expression: Is.Not.Null);
        Assert.That(actual: new CityLogicWorkingCopy(rows: [("DEU", "AdminName1"), ("DEU", "AdminName2")]).FirstProblem(), expression: Is.Not.Null);
        Assert.That(actual: new CityLogicWorkingCopy(rows: [("DEU", "AdminName1")]).FirstProblem(), expression: Is.Null);
    }

    [Test]
    public void Country_choices_hide_predetermined_countries_unless_included()
    {
        string[] all = ["DEU", "ATA", "FRA"];
        string[] undefined = ["ATA"];
        Assert.That(actual: CustomRulesWorkingCopy.CountryChoices(allCountryCodes: all, undefinedCityLogic: undefined, includePredetermined: false), expression: Is.EqualTo(expected: new[] { "ATA" }));
        Assert.That(actual: CustomRulesWorkingCopy.CountryChoices(allCountryCodes: all, undefinedCityLogic: undefined, includePredetermined: true).Count, expression: Is.EqualTo(expected: 3));
    }

    #endregion

    #region Settings snapshot

    private static DataTable SettingsTable(params (string Tab, string Id, string Value)[] rows)
    {
        DataTable table = new();
        _ = table.Columns.Add(columnName: "settingTabPage");
        _ = table.Columns.Add(columnName: "settingId");
        _ = table.Columns.Add(columnName: "settingValue");
        foreach ((string tab, string id, string value) in rows)
        {
            _ = table.Rows.Add(tab, id, value);
        }

        return table;
    }

    [Test]
    public void Snapshot_reports_only_changed_or_new_settings()
    {
        SettingsSnapshot snapshot = new(settings: SettingsTable(("tpg_Application", "ckb_A", "true"), ("tpg_Application", "ckb_B", "false")));
        Assert.That(actual: snapshot.IsChanged, expression: Is.False);
        snapshot.SetBool(tab: "tpg_Application", id: "ckb_A", value: true);   // same value
        snapshot.SetBool(tab: "tpg_Application", id: "ckb_B", value: true);   // changed
        snapshot.SetInt(tab: "tpg_Application", id: "nud_ChoiceRadius", value: 12);   // new
        List<string> changed = snapshot.ChangedRows().Select(selector: r => $"{r.SettingId}={r.SettingValue}").OrderBy(keySelector: s => s).ToList();
        Assert.That(actual: changed, expression: Is.EqualTo(expected: new[] { "ckb_B=true", "nud_ChoiceRadius=12" }));
        Assert.That(actual: snapshot.IsChangedValue(tab: "tpg_Application", id: "ckb_A"), expression: Is.False);
    }

    [Test]
    public void Snapshot_returns_to_unchanged_when_a_value_is_set_back()
    {
        SettingsSnapshot snapshot = new(settings: SettingsTable(("t", "i", "x")));
        snapshot.Set(tab: "t", id: "i", value: "y");
        Assert.That(actual: snapshot.IsChanged, expression: Is.True);
        snapshot.Set(tab: "t", id: "i", value: "x");
        Assert.That(actual: snapshot.IsChanged, expression: Is.False);
    }

    [Test]
    public void Snapshot_numbers_are_invariant_whatever_the_culture()
    {
        SettingsSnapshot snapshot = new(settings: SettingsTable());
        snapshot.SetInt(tab: "t", id: "n", value: 1234567);
        Assert.That(actual: snapshot.Get(tab: "t", id: "n"), expression: Is.EqualTo(expected: "1234567"));
        Assert.That(actual: snapshot.GetInt(tab: "t", id: "n"), expression: Is.EqualTo(expected: 1234567));
        Assert.That(actual: snapshot.GetInt(tab: "t", id: "missing", fallback: 7), expression: Is.EqualTo(expected: 7));
    }

    [Test]
    public void Geonames_tab_stores_under_the_application_tab()
    {
        Assert.That(actual: SettingsSnapshot.TabForControl(tabControlName: "tpg_GeoNames"), expression: Is.EqualTo(expected: "tpg_Application"));
        Assert.That(actual: SettingsSnapshot.TabForControl(tabControlName: "tpg_FileOptions"), expression: Is.EqualTo(expected: "tpg_FileOptions"));
    }

    [Test]
    public void File_option_defaults_follow_the_extension_group()
    {
        Assert.That(actual: SettingsSnapshot.FileOptionDefault(controlName: "ckb_ProcessOriginalFile", extension: "jpg", group: "JPEG"), expression: Is.True);
        Assert.That(actual: SettingsSnapshot.FileOptionDefault(controlName: "ckb_ProcessOriginalFile", extension: "cr2", group: "Raw"), expression: Is.False);
        Assert.That(actual: SettingsSnapshot.FileOptionDefault(controlName: "ckb_ResetFileDateToCreated", extension: "tif", group: "TIFF"), expression: Is.True);
        Assert.That(actual: SettingsSnapshot.FileOptionDefault(controlName: "ckb_OverwriteOriginal", extension: "jpg", group: ""), expression: Is.True);
        Assert.That(actual: SettingsSnapshot.FileOptionDefault(controlName: "ckb_AddXMPSideCar", extension: "jpg", group: "JPEG"), expression: Is.False);
    }

    #endregion
}
