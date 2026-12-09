using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Data;
using TimeZoneConverter;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     Fills a file's place fields (country, state, city, sublocation, altitude, UTC offset) from its position, the way
///     the WinForms main window does after a position is applied: the names come from GeoNames (or the local cache) and
///     are staged for writing, nothing is written to the file here. UI-free: it works on the model's values, not on a
///     list's cells, so any front end can use it.
/// </summary>
internal static class ToponomyStaging
{
    /// <summary>
    ///     Looks up the place for a position and stages it on the file. Slow (a web request unless it is cached): call
    ///     from a worker thread.
    /// </summary>
    /// <param name="file">The file the position belongs to.</param>
    /// <param name="latitude">Latitude as invariant text (decimal point).</param>
    /// <param name="longitude">Longitude as invariant text (decimal point).</param>
    /// <param name="version">Where to stage: the write queue (default), or the edit dialog's pending stage.</param>
    /// <returns>False when no place was found for the position (nothing is staged then).</returns>
    internal static bool StageFromPosition(DirectoryElement file,
                                           string latitude,
                                           string longitude,
                                           DirectoryElement.AttributeVersion version = DirectoryElement.AttributeVersion.Stage3ReadyToWrite)
    {
        // The lookup reads the file's current altitude from here (to keep it when the web has none). Numbers are
        // invariant text in every format context, so the display text is safe to hand over.
        HelperVariables.CurrentAltitudeAsString = file.GetAttributeValueAsString(
            attribute: ElementAttribute.GPSAltitude,
            version: EditSession.ShownVersion(file: file, attribute: ElementAttribute.GPSAltitude),
            notFoundValue: null,
            context: ValueFormatContext.Display);

        DataTable place = ReadExifData.DTFromAPIExifGetToponomyFromWebOrSQL(
            lat: latitude,
            lng: longitude,
            fileNameWithoutPath: file.ItemNameWithoutPath);
        if (place.Rows.Count == 0)
        {
            return false;
        }

        DataRow row = place.Rows[index: 0];
        string ColumnText(DefaultColumnNamesFromElementAttributesForFileEditing item) =>
            row[columnName: ToponomyColumns.DefaultEnglishNamesToColumnHeaders[
                ReadExifData.GetToponomyDataColumnName(itemName: item, useDefaultHardcodedEnglishValues: true)]].ToString();

        List<(ElementAttribute attribute, string value)> staged =
        [
            (ElementAttribute.CountryCode, ColumnText(item: DefaultColumnNamesFromElementAttributesForFileEditing.CountryCode)),
            (ElementAttribute.Country, ColumnText(item: DefaultColumnNamesFromElementAttributesForFileEditing.Country))
        ];

        // City, state, sublocation and altitude: the user's "keep or overwrite blanks" rules decide each value.
        foreach (ElementAttribute attribute in CustomRulesMetadata.ToponomyReplaces())
        {
            string column = attribute switch
            {
                ElementAttribute.City => "clh_City",
                ElementAttribute.State => "clh_State",
                ElementAttribute.Sublocation => "clh_Sublocation",
                ElementAttribute.GPSAltitude => "clh_GPSAltitude",
                _ => throw new NotImplementedException()
            };
            staged.Add(item: (attribute, ReadExifData.ReplaceBlankToponomy(settingId: attribute, settingValue: row[columnName: column].ToString())));
        }

        // The UTC offset the place had on the day the photo was made (so daylight saving is right).
        string timeZoneId = ColumnText(item: DefaultColumnNamesFromElementAttributesForFileEditing.timezoneId);
        DateTime createDate = file.GetAttributeValue<DateTime>(
            attribute: ElementAttribute.CreateDate,
            version: EditSession.ShownVersion(file: file, attribute: ElementAttribute.CreateDate),
            notFoundValue: default) ?? default;
        string offset = UtcOffsetText(ianaTimeZone: timeZoneId, atTime: createDate);
        // No usable zone from the web: fall back to UTC, as the WinForms form did.
        staged.Add(item: (ElementAttribute.OffsetTime, offset ?? "+00:00"));

        foreach ((ElementAttribute attribute, string value) in staged)
        {
            file.SetAttributeValueAnyType(
                attribute: attribute,
                value: value,
                version: version,
                isMarkedForDeletion: false);
        }

        return true;
    }

    /// <summary>
    ///     Stages blank country, state, city and sublocation on the file (what the user chooses when no place was found
    ///     and they want the old place names gone).
    /// </summary>
    internal static void StageBlankPlace(DirectoryElement file,
                                         DirectoryElement.AttributeVersion version = DirectoryElement.AttributeVersion.Stage3ReadyToWrite)
    {
        List<ElementAttribute> attributes = [ElementAttribute.CountryCode, ElementAttribute.Country];
        attributes.AddRange(collection: CustomRulesMetadata.ToponomyReplaces());
        foreach (ElementAttribute attribute in attributes)
        {
            file.SetAttributeValueAnyType(
                attribute: attribute,
                value: null,
                version: version,
                isMarkedForDeletion: false);
        }
    }

    /// <summary>
    ///     The offset text ExifTool writes ("+02:00" or "-05:00", no seconds) of an IANA time zone at a given time.
    /// </summary>
    /// <returns>The offset, or null when the zone is unknown.</returns>
    internal static string UtcOffsetText(string ianaTimeZone,
                                         DateTime atTime)
    {
        try
        {
            TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(id: TZConvert.IanaToWindows(ianaTimeZoneName: ianaTimeZone));
            TimeSpan offset = zone.GetUtcOffset(dateTime: atTime);
            string sign = offset < TimeSpan.Zero ? "-" : "+";
            return $"{sign}{Math.Abs(value: offset.Hours):00}:{Math.Abs(value: offset.Minutes):00}";
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return null;
        }
    }
}
