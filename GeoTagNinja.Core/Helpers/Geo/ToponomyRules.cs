using System;
using System.Collections.Generic;
using System.Data;

namespace GeoTagNinja.Helpers.Geo;

/// <summary>
///     The five name fields GeoNames returns for a place, which city assignment and custom rules choose between.
/// </summary>
internal sealed record ToponomyFields(
    string AdminName1,
    string AdminName2,
    string AdminName3,
    string AdminName4,
    string ToponymName)
{
    /// <summary>The value of a field by the name used in the rules ("AdminName1" ... "ToponymName"); null if unknown.</summary>
    internal string ValueOf(string name)
    {
        return name switch
        {
            "AdminName1" => AdminName1,
            "AdminName2" => AdminName2,
            "AdminName3" => AdminName3,
            "AdminName4" => AdminName4,
            "ToponymName" => ToponymName,
            _ => null
        };
    }
}

/// <summary>One user-defined custom rule (a row of the customRules table).</summary>
internal sealed record ToponomyRule(
    string CountryCode,
    string DataPointName,
    string ConditionType,
    string ConditionValue,
    string TargetName,
    string Outcome,
    string OutcomeCustom);

/// <summary>The State, City and Sublocation chosen for a place.</summary>
internal readonly record struct ToponomyResult(string State, string City, string Sublocation);

/// <summary>
///     Chooses State, City and Sublocation for a GeoNames place: first the per-country city assignment (which admin
///     level the country's cities live at), then the user's custom rules. Pure, so it can be tested without a database,
///     and shared by the cached-data and the live-API paths of <c>ReadExifData</c> (which used to carry two copies).
/// </summary>
internal static class ToponomyRules
{
    /// <summary>
    ///     Applies city assignment and custom rules.
    /// </summary>
    /// <param name="fields">The place's name fields.</param>
    /// <param name="countryCode">ISO 3166-1 alpha-3 code the rules are keyed on.</param>
    /// <param name="cityAdminLevel">
    ///     1 to 4 if the country's cities are that admin level (a "predetermined" country), otherwise 0.
    /// </param>
    /// <param name="rules">All custom rules, in the order they are to be applied.</param>
    /// <param name="includePredeterminedCountries">Also apply custom rules to predetermined countries.</param>
    /// <param name="stopProcessingRules">Once a rule has set a target, later rules for that target are skipped.</param>
    internal static ToponomyResult Apply(
        ToponomyFields fields,
        string countryCode,
        int cityAdminLevel,
        IEnumerable<ToponomyRule> rules,
        bool includePredeterminedCountries,
        bool stopProcessingRules)
    {
        string state = "";
        string city = "";
        string sublocation = "";
        bool predetermined = cityAdminLevel is >= 1 and <= 4;

        // In a country where you know which admin level the cities belong to, use that admin name as the city and the
        // toponym as the sublocation (unless they are the same). Elsewhere the toponym is the city.
        if (predetermined)
        {
            sublocation = fields.ToponymName;
            city = fields.ValueOf(name: $"AdminName{cityAdminLevel}");
            state = cityAdminLevel == 1 ? "" : fields.AdminName1;
            if (city == sublocation)
            {
                sublocation = "";
            }
        }
        else
        {
            state = fields.AdminName1;
            city = fields.ToponymName;
            sublocation = "";
        }

        if (!predetermined || includePredeterminedCountries)
        {
            bool stateSet = false;
            bool citySet = false;
            bool sublocationSet = false;

            foreach (ToponomyRule rule in rules)
            {
                if (!string.Equals(a: rule.CountryCode, b: countryCode, comparisonType: StringComparison.Ordinal))
                {
                    continue;
                }

                string dataPoint = fields.ValueOf(name: rule.DataPointName ?? "");
                if (string.IsNullOrEmpty(value: dataPoint) || !ConditionHolds(rule: rule, dataPoint: dataPoint))
                {
                    continue;
                }

                bool alreadySet = rule.TargetName switch
                {
                    "State" => stateSet,
                    "City" => citySet,
                    "Sublocation" => sublocationSet,
                    _ => false
                };
                if (stopProcessingRules && alreadySet)
                {
                    continue;
                }

                string outcome = OutcomeOf(rule: rule, fields: fields);
                switch (rule.TargetName)
                {
                    case "State":
                        state = outcome ?? state;
                        stateSet = true;
                        break;
                    case "City":
                        city = outcome ?? city;
                        citySet = true;
                        break;
                    case "Sublocation":
                        sublocation = outcome ?? sublocation;
                        sublocationSet = true;
                        break;
                }
            }
        }

        return new ToponomyResult(State: state, City: city, Sublocation: sublocation);
    }

    /// <summary>Reads the rules of a customRules table, in row order.</summary>
    internal static List<ToponomyRule> FromTable(DataTable table)
    {
        List<ToponomyRule> result = [];
        foreach (DataRow row in table.Rows)
        {
            if (row.RowState == DataRowState.Deleted)
            {
                continue;
            }

            result.Add(item: new ToponomyRule(
                CountryCode: $"{row[columnName: "CountryCode"]}",
                DataPointName: $"{row[columnName: "DataPointName"]}",
                ConditionType: $"{row[columnName: "DataPointConditionType"]}",
                ConditionValue: $"{row[columnName: "DataPointConditionValue"]}",
                TargetName: $"{row[columnName: "TargetPointName"]}",
                Outcome: $"{row[columnName: "TargetPointOutcome"]}",
                OutcomeCustom: $"{row[columnName: "TargetPointOutcomeCustom"]}"));
        }

        return result;
    }

    /// <summary>The admin level (1 to 4) of the country's cities from the allocation lists, 0 if undefined.</summary>
    internal static int CityAdminLevelOf(string countryCode)
    {
        return HelperVariables.LstCityNameIsAdminName1.Contains(item: countryCode) ? 1
            : HelperVariables.LstCityNameIsAdminName2.Contains(item: countryCode) ? 2
            : HelperVariables.LstCityNameIsAdminName3.Contains(item: countryCode) ? 3
            : HelperVariables.LstCityNameIsAdminName4.Contains(item: countryCode) ? 4
            : 0;
    }

    // Comparisons ignore case invariantly (the old ToLower() followed the user's culture: "I" never matched "i" in Turkish).
    private static bool ConditionHolds(ToponomyRule rule, string dataPoint)
    {
        string wanted = rule.ConditionValue ?? "";
        return rule.ConditionType switch
        {
            "Is" => string.Equals(a: dataPoint, b: wanted, comparisonType: StringComparison.OrdinalIgnoreCase),
            "Contains" => dataPoint.Contains(value: wanted, comparisonType: StringComparison.OrdinalIgnoreCase),
            "StartsWith" => dataPoint.StartsWith(value: wanted, comparisonType: StringComparison.OrdinalIgnoreCase),
            "EndsWith" => dataPoint.EndsWith(value: wanted, comparisonType: StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    // null: the outcome is not one this code knows, so the target is left as it was (but counts as "set", as before).
    private static string OutcomeOf(ToponomyRule rule, ToponomyFields fields)
    {
        return rule.Outcome switch
        {
            "Null (empty)" => "",
            "Custom" => rule.OutcomeCustom ?? "",
            _ => fields.ValueOf(name: rule.Outcome ?? "")
        };
    }
}
