using GeoTagNinja.Helpers.Geo;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Linq;

namespace GeoTagNinja.Helpers.Data;

/// <summary>One custom rule as edited in the Settings dialog.</summary>
internal sealed class CustomRuleRow
{
    internal string CountryCode { get; set; } = "";
    internal string DataPointName { get; set; } = "";
    internal string ConditionType { get; set; } = "Is";
    internal string ConditionValue { get; set; } = "";
    internal string TargetName { get; set; } = "City";
    internal string Outcome { get; set; } = "ToponymName";
    internal string OutcomeCustom { get; set; } = "";

    internal CustomRuleRow Clone() => (CustomRuleRow)MemberwiseClone();

    internal ToponomyRule ToRule() => new(CountryCode: CountryCode,
                                          DataPointName: DataPointName,
                                          ConditionType: ConditionType,
                                          ConditionValue: ConditionValue,
                                          TargetName: TargetName,
                                          Outcome: Outcome,
                                          OutcomeCustom: OutcomeCustom);
}

/// <summary>What is wrong with a rule, for the dialog to explain.</summary>
internal enum RuleProblem
{
    None,
    /// <summary>A required column is blank (country, data point, condition value or target).</summary>
    ColumnEmpty,
    /// <summary>The outcome is "Custom" but the custom text is blank.</summary>
    CustomOutcomeEmpty,
    /// <summary>A value is not one the rules understand (e.g. an unknown condition).</summary>
    UnknownValue,
    /// <summary>The same rule appears twice (a warning: harmless but pointless).</summary>
    Duplicate
}

/// <summary>
///     The custom rules (customRules table) as an in-memory copy the Settings dialog edits. Nothing touches the live
///     <see cref="HelperVariables.DtCustomRules" /> or the database until <see cref="Commit" />, so Cancel needs no undo
///     (the old dialog bound its grid straight to the live table, so edits took effect even after Cancel).
/// </summary>
internal sealed class CustomRulesWorkingCopy
{
    internal List<CustomRuleRow> Rows { get; } = [];

    internal CustomRulesWorkingCopy(DataTable table)
    {
        foreach (DataRow row in table.Rows)
        {
            if (row.RowState == DataRowState.Deleted)
            {
                continue;
            }

            Rows.Add(item: new CustomRuleRow
            {
                CountryCode = $"{row[columnName: "CountryCode"]}",
                DataPointName = $"{row[columnName: "DataPointName"]}",
                ConditionType = $"{row[columnName: "DataPointConditionType"]}",
                ConditionValue = $"{row[columnName: "DataPointConditionValue"]}",
                TargetName = $"{row[columnName: "TargetPointName"]}",
                Outcome = $"{row[columnName: "TargetPointOutcome"]}",
                OutcomeCustom = $"{row[columnName: "TargetPointOutcomeCustom"]}"
            });
        }
    }

    internal CustomRulesWorkingCopy(IEnumerable<CustomRuleRow> rows)
    {
        Rows.AddRange(collection: rows.Select(selector: r => r.Clone()));
    }

    /// <summary>Moves a rule up (negative) or down (positive); order matters with "stop processing rules".</summary>
    internal bool Move(int index, int delta)
    {
        int target = index + delta;
        if (index < 0 || index >= Rows.Count || target < 0 || target >= Rows.Count)
        {
            return false;
        }

        (Rows[index: index], Rows[index: target]) = (Rows[index: target], Rows[index: index]);
        return true;
    }

    /// <summary>
    ///     Checks one rule. The outcome text only matters for "Custom": a blank (or whitespace) custom text is refused,
    ///     where the old dialog accepted an empty string and the rule then silently never produced anything.
    /// </summary>
    internal static RuleProblem Check(CustomRuleRow row)
    {
        if (string.IsNullOrWhiteSpace(value: row.CountryCode) ||
            string.IsNullOrWhiteSpace(value: row.DataPointName) ||
            string.IsNullOrEmpty(value: row.ConditionValue) ||
            string.IsNullOrWhiteSpace(value: row.TargetName) ||
            string.IsNullOrWhiteSpace(value: row.Outcome))
        {
            return RuleProblem.ColumnEmpty;
        }

        if (!CustomRulesMetadata.CustomRulesDataSources(isOutcome: false).Contains(value: row.DataPointName) ||
            !CustomRulesMetadata.CustomRulesDataConditions().Contains(value: row.ConditionType) ||
            !CustomRulesMetadata.CustomRulesDataTargets().Any(predicate: t => t.ToString() == row.TargetName) ||
            !CustomRulesMetadata.CustomRulesDataSources(isOutcome: true).Contains(value: row.Outcome))
        {
            return RuleProblem.UnknownValue;
        }

        return row.Outcome == "Custom" && string.IsNullOrWhiteSpace(value: row.OutcomeCustom)
            ? RuleProblem.CustomOutcomeEmpty
            : RuleProblem.None;
    }

    /// <summary>The first problem found, as (row index, problem), or null if the rules are fine.</summary>
    internal (int Index, RuleProblem Problem)? FirstProblem()
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            RuleProblem problem = Check(row: Rows[index: i]);
            if (problem != RuleProblem.None)
            {
                return (i, problem);
            }
        }

        return null;
    }

    /// <summary>Index of the first rule that repeats an earlier one exactly, or -1 (a warning, not an error).</summary>
    internal int FirstDuplicate()
    {
        HashSet<string> seen = [];
        for (int i = 0; i < Rows.Count; i++)
        {
            CustomRuleRow r = Rows[index: i];
            string key = string.Join(separator: "\u001f",
                                     values: new[]
                                     {
                                         r.CountryCode, r.DataPointName, r.ConditionType, r.ConditionValue.ToLowerInvariant(),
                                         r.TargetName, r.Outcome, r.Outcome == "Custom" ? r.OutcomeCustom : ""
                                     });
            if (!seen.Add(item: key))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The countries the rule list may use: those without a fixed city level, plus all if asked.</summary>
    internal static List<string> CountryChoices(IEnumerable<string> allCountryCodes,
                                                IEnumerable<string> undefinedCityLogic,
                                                bool includePredetermined)
    {
        HashSet<string> undefined = [.. undefinedCityLogic];
        return allCountryCodes.Where(predicate: c => !string.IsNullOrEmpty(value: c) &&
                                                     (includePredetermined || undefined.Contains(item: c)))
                              .ToList();
    }

    /// <summary>
    ///     Replaces the stored rules with this list, in order (so the new ids keep the order), in one transaction.
    ///     Nothing is written if any rule is invalid.
    /// </summary>
    internal void Commit(SQLiteConnection connection)
    {
        (int Index, RuleProblem Problem)? problem = FirstProblem();
        if (problem != null)
        {
            throw new InvalidOperationException(message: $"Rule {problem.Value.Index + 1}: {problem.Value.Problem}");
        }

        using SQLiteTransaction transaction = connection.BeginTransaction();
        using (SQLiteCommand delete = new(commandText: "DELETE FROM customRules;", connection: connection, transaction: transaction))
        {
            _ = delete.ExecuteNonQuery();
        }

        foreach (CustomRuleRow r in Rows)
        {
            using SQLiteCommand insert = new(
                commandText: @"INSERT INTO customRules
                               (CountryCode, DataPointName, DataPointConditionType, DataPointConditionValue,
                                TargetPointName, TargetPointOutcome, TargetPointOutcomeCustom)
                               VALUES (@c, @d, @t, @v, @tn, @o, @oc);",
                connection: connection,
                transaction: transaction);
            _ = insert.Parameters.AddWithValue(parameterName: "@c", value: r.CountryCode);
            _ = insert.Parameters.AddWithValue(parameterName: "@d", value: r.DataPointName);
            _ = insert.Parameters.AddWithValue(parameterName: "@t", value: r.ConditionType);
            _ = insert.Parameters.AddWithValue(parameterName: "@v", value: r.ConditionValue);
            _ = insert.Parameters.AddWithValue(parameterName: "@tn", value: r.TargetName);
            _ = insert.Parameters.AddWithValue(parameterName: "@o", value: r.Outcome);
            _ = insert.Parameters.AddWithValue(parameterName: "@oc",
                                               value: r.Outcome == "Custom" ? r.OutcomeCustom : DBNull.Value);
            _ = insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>Writes to the real settings database and refreshes <see cref="HelperVariables.DtCustomRules" />.</summary>
    internal void Commit()
    {
        using SQLiteConnection connection = new(connectionString: $"Data Source={HelperVariables.SettingsDatabaseFilePath}");
        connection.Open();
        Commit(connection: connection);
        HelperVariables.DtCustomRules = CustomRules.DataReadSQLiteCustomRules();
    }
}

/// <summary>
///     The per-country city allocation (customCityAllocationLogic table) as an editable copy: for each country, which
///     GeoNames admin level its cities belong to. Same commit-on-OK model as <see cref="CustomRulesWorkingCopy" />;
///     "reset to defaults" now changes only this copy (the old button wrote to the database at once, surviving Cancel).
/// </summary>
internal sealed class CityLogicWorkingCopy
{
    /// <summary>Country code (alpha-3) to allocation ("AdminName1".."AdminName4", "ToponymName" or "Undefined").</summary>
    internal List<(string CountryCode, string Allocation)> Rows { get; } = [];

    internal CityLogicWorkingCopy(DataTable table)
    {
        foreach (DataRow row in table.Rows)
        {
            if (row.RowState != DataRowState.Deleted)
            {
                Rows.Add(item: ($"{row[columnName: "CountryCode"]}", $"{row[columnName: "TargetPointNameCustomCityLogic"]}"));
            }
        }
    }

    internal CityLogicWorkingCopy(IEnumerable<(string CountryCode, string Allocation)> rows)
    {
        Rows.AddRange(collection: rows);
    }

    internal void Set(int index, string allocation)
    {
        Rows[index: index] = (Rows[index: index].CountryCode, allocation);
    }

    /// <summary>Back to the factory allocation for every country in the list.</summary>
    internal void ResetToDefaults(IEnumerable<string> allCountryCodes)
    {
        Rows.Clear();
        foreach (string code in allCountryCodes.Where(predicate: c => !string.IsNullOrEmpty(value: c)))
        {
            Rows.Add(item: (code, CustomCityAllocationRules.DefaultAllocation(countryCode: code)));
        }
    }

    /// <summary>Null if fine, otherwise a description of the first problem (unknown allocation or repeated country).</summary>
    internal string FirstProblem()
    {
        string[] allowed = CustomRulesMetadata.CustomCityLogicDataSources();
        HashSet<string> seen = [];
        foreach ((string code, string allocation) in Rows)
        {
            if (string.IsNullOrWhiteSpace(value: code) || !allowed.Contains(value: allocation))
            {
                return $"{code}: {allocation}";
            }

            if (!seen.Add(item: code))
            {
                return $"{code}: repeated";
            }
        }

        return null;
    }

    internal void Commit(SQLiteConnection connection)
    {
        string problem = FirstProblem();
        if (problem != null)
        {
            throw new InvalidOperationException(message: problem);
        }

        using SQLiteTransaction transaction = connection.BeginTransaction();
        using (SQLiteCommand delete = new(commandText: "DELETE FROM customCityAllocationLogic;",
                                          connection: connection,
                                          transaction: transaction))
        {
            _ = delete.ExecuteNonQuery();
        }

        foreach ((string code, string allocation) in Rows)
        {
            using SQLiteCommand insert = new(
                commandText: "INSERT INTO customCityAllocationLogic (CountryCode, TargetPointNameCustomCityLogic) VALUES (@c, @a);",
                connection: connection,
                transaction: transaction);
            _ = insert.Parameters.AddWithValue(parameterName: "@c", value: code);
            _ = insert.Parameters.AddWithValue(parameterName: "@a", value: allocation);
            _ = insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>Writes to the real settings database, then rebuilds the in-memory allocation lists.</summary>
    internal void Commit()
    {
        using SQLiteConnection connection = new(connectionString: $"Data Source={HelperVariables.SettingsDatabaseFilePath}");
        connection.Open();
        Commit(connection: connection);
        _ = Startup.AppStartup.AppStartupReadCustomCityLogic();
    }
}
