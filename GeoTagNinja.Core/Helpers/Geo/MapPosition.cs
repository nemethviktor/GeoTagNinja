using System;
using System.Globalization;

namespace GeoTagNinja.Helpers.Geo;

/// <summary>
///     Latitude and longitude as the map and the position boxes use them: range rules and invariant text. Pure, so the
///     rules are tested without a window.
/// </summary>
/// <remarks>
///     The WinForms app allowed a latitude of +-180 and wrapped any out-of-range number with a single rule that turned
///     190 into 10 instead of -170 and left +-180 itself alone. A latitude is a hard limit (a map click can land beyond
///     it when the map is panned past a pole); a longitude wraps round the world.
/// </remarks>
internal static class MapPosition
{
    /// <summary>The marker shown before the app has seen any position (NASA headquarters, as WinForms).</summary>
    internal const double DefaultLatitude = 38.883056;

    /// <summary>The longitude that goes with <see cref="DefaultLatitude" />.</summary>
    internal const double DefaultLongitude = -77.016389;

    /// <summary>Whether a latitude is a real one: a number from -90 to 90.</summary>
    internal static bool IsValidLatitude(double latitude)
    {
        return !double.IsNaN(d: latitude) && !double.IsInfinity(d: latitude) && latitude is >= -90 and <= 90;
    }

    /// <summary>
    ///     A latitude the map reported, held to -90..90 and rounded to the six decimals the boxes show (about 0.1 m).
    ///     Beyond a pole it is pinned there rather than wrapped, because the next latitude "round the back" is a
    ///     different place the user never clicked.
    /// </summary>
    internal static double ClampLatitude(double latitude)
    {
        return double.IsNaN(d: latitude) ? 0 : Math.Round(value: Math.Max(val1: -90, val2: Math.Min(val1: 90, val2: latitude)), digits: 6);
    }

    /// <summary>
    ///     A longitude wrapped into -180..180 (190 is -170, -190 is 170, 540 is 180) and rounded to six decimals. Leaflet
    ///     reports longitudes past the date line when the world is panned sideways.
    /// </summary>
    internal static double WrapLongitude(double longitude)
    {
        if (double.IsNaN(d: longitude) || double.IsInfinity(d: longitude))
        {
            return 0;
        }

        if (longitude is >= -180 and <= 180)
        {
            return Math.Round(value: longitude, digits: 6);
        }

        double wrapped = ((longitude + 180) % 360 + 360) % 360 - 180;
        // -180 and 180 are the same meridian; keep 180 for a positive overshoot so 540 does not become -180.
        if (wrapped == -180 && longitude > 0)
        {
            wrapped = 180;
        }

        return Math.Round(value: wrapped, digits: 6);
    }

    /// <summary>
    ///     Reads a pair of numbers typed or stored as text (invariant, "." decimal; a "," is accepted as the decimal
    ///     mark when there is no ".").
    /// </summary>
    /// <returns>False when either is missing, not a number, or outside the world (latitude beyond +-90).</returns>
    internal static bool TryParse(string latitudeText,
                                  string longitudeText,
                                  out double latitude,
                                  out double longitude)
    {
        longitude = 0;
        if (!TryNumber(text: latitudeText, value: out latitude) || !TryNumber(text: longitudeText, value: out double lng) ||
            !IsValidLatitude(latitude: latitude))
        {
            return false;
        }

        longitude = WrapLongitude(longitude: lng);
        return true;

        static bool TryNumber(string text,
                              out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(value: text))
            {
                return false;
            }

            string trimmed = text.Trim();
            if (!trimmed.Contains(value: '.'))
            {
                trimmed = trimmed.Replace(oldChar: ',', newChar: '.');
            }

            return double.TryParse(s: trimmed, style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out value) &&
                   !double.IsNaN(d: value) && !double.IsInfinity(d: value);
        }
    }

    /// <summary>A number as invariant text, the way positions are stored and staged.</summary>
    internal static string Format(double value)
    {
        return value.ToString(format: "R", provider: CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Whether a remembered position is worth restoring: present and not the 0,0 an empty setting leaves behind (the
    ///     WinForms check compared the box text with "0", which a six-decimal box never shows).
    /// </summary>
    internal static bool IsUsable(double? latitude,
                                  double? longitude)
    {
        return latitude != null && longitude != null && IsValidLatitude(latitude: latitude.Value) &&
               !(latitude.Value == 0 && longitude.Value == 0);
    }
}
