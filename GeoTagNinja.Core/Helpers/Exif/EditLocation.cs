using GeoTagNinja.Helpers.API;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     The rules behind the extras of the edit dialog's Location tab, UI-free: the compass that goes with the image
///     direction, pasting a latitude/longitude pair from the clipboard, removing a file's geo data, and the altitude from
///     the web.
/// </summary>
internal static class EditLocation
{
    private const DirectoryElement.AttributeVersion Pending = DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue;

    /// <summary>The sixteen points of the compass, 22.5 degrees apart, starting at north.</summary>
    internal static readonly IReadOnlyList<string> CompassPoints =
        ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];

    /// <summary>The compass point nearest to a direction in degrees (360 wraps to north).</summary>
    internal static int CompassIndexFor(double degrees)
    {
        return (int)Math.Round(a: degrees / 22.5) % CompassPoints.Count;
    }

    /// <summary>The direction in degrees of a compass point.</summary>
    internal static double DegreesFor(int compassIndex)
    {
        return compassIndex * 22.5;
    }

    /// <summary>
    ///     Reads a latitude and a longitude from text such as <c>51.5, -0.12</c> (the clipboard, after copying coordinates
    ///     from a map or web page). The pair may be separated by the list separator of the user's culture or the
    ///     invariant one, and each half written in either culture's number format. Latitude must be within 90 and
    ///     longitude within 180 degrees.
    /// </summary>
    /// <returns>True when both halves are numbers in range.</returns>
    internal static bool TryParseCoordinatePair(string text,
                                                out decimal latitude,
                                                out decimal longitude)
    {
        latitude = 0;
        longitude = 0;
        if (string.IsNullOrWhiteSpace(value: text))
        {
            return false;
        }

        string[] separators =
        [
            CultureInfo.CurrentCulture.TextInfo.ListSeparator,
            CultureInfo.InvariantCulture.TextInfo.ListSeparator
        ];
        CultureInfo[] cultures = [CultureInfo.CurrentCulture, CultureInfo.InvariantCulture];

        foreach (string separator in separators)
        {
            if (separator.Length == 0 || !text.Contains(value: separator))
            {
                continue;
            }

            string[] halves = text.Split(separator: separator[index: 0]);
            if (halves.Length != 2)
            {
                continue;
            }

            foreach (CultureInfo culture in cultures)
            {
                if (decimal.TryParse(s: halves[0], style: NumberStyles.Number, provider: culture, result: out decimal lat) &&
                    decimal.TryParse(s: halves[1], style: NumberStyles.Number, provider: culture, result: out decimal lng) &&
                    lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180)
                {
                    latitude = lat;
                    longitude = lng;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     "Remove GPS and Location data": stages the removal of every geo attribute of a file (and, if the user's setting
    ///     says so, its time offset) as pending edits.
    /// </summary>
    internal static async Task RemoveGeoData(DirectoryElement file)
    {
        await DataPointInteractions.ExifRemoveLocationData(dirElemFileToModify: file, attributeVersion: Pending);
    }

    /// <summary>Tells the user (once) if removing geo data leaves keywords that name the place behind.</summary>
    internal static void WarnIfKeywordsRemain(IEnumerable<DirectoryElement> files)
    {
        DataPointInteractions.NotifyIfKeywordsWillRemain(directoryElements: files);
    }

    /// <summary>
    ///     The elevation GeoNames has for a position, in the unit the user works in (the altitude boxes are held in the
    ///     user's unit, never converted behind their back).
    /// </summary>
    /// <returns>The height, or null when GeoNames has none (open sea) or could not be reached.</returns>
    internal static double? AltitudeFromWeb(string latitude,
                                            string longitude)
    {
        double? metres = GeoNamesToponomyExtractor.API_GetAltitudeFromWeb(latitude: latitude, longitude: longitude);
        if (metres == null)
        {
            return null;
        }

        double shown = HelperVariables.UserSettingUseImperial ? metres.Value * HelperVariables.MetreToFeet : metres.Value;
        return Math.Round(value: shown, digits: 2);
    }
}
