using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace GeoTagNinja.Helpers.Map;

/// <summary>
///     JavaScript snippets a front end runs inside the already loaded map page (see <see cref="MapPage" />), so the
///     markers can change without reloading the page (which would flicker). They rely on what the page declares:
///     <c>map</c>, <c>selectionMarkerLayer</c> and <c>addSelectionMarker</c>.
/// </summary>
internal static class MapScripts
{
    /// <summary>
    ///     Replaces the markers by one per coordinate (the first is the draggable "primary" one) and optionally moves
    ///     the map to them.
    /// </summary>
    /// <param name="coordinates">The positions to mark; empty clears the markers.</param>
    /// <param name="recenter">Whether to move the map so the markers are in view.</param>
    /// <param name="retainedZoom">
    ///     When set, recentring keeps this zoom level (the user's "retain zoom" choice) and only pans; when null the map
    ///     zooms to fit the markers.
    /// </param>
    internal static string ShowMarkers(IReadOnlyList<(double lat, double lng)> coordinates,
                                       bool recenter,
                                       int? retainedZoom)
    {
        string coordinateArray = string.Join(separator: ", ",
            values: coordinates.Select(selector: c => $"[{Number(value: c.lat)}, {Number(value: c.lng)}]"));
        string move = recenter && coordinates.Count > 0
            ? Recenter(coordinates: coordinates, retainedZoom: retainedZoom)
            : "";

        return $$"""
                 (() => {
                     if (typeof map === 'undefined' || !map) { return false; }
                     {{move}}
                     selectionMarkerLayer.clearLayers();
                     marker = null;
                     var coordinates = [{{coordinateArray}}];
                     for (var i = 0; i < coordinates.length; i++) { addSelectionMarker(coordinates[i], i === 0); }
                     return true;
                 })();
                 """;
    }

    /// <summary>
    ///     The statement that brings the coordinates into view: fits them (capped at zoom 18, or a single photo would
    ///     open at street-corner level), or - when a zoom level is to be retained - pans to their centre at that zoom.
    /// </summary>
    internal static string Recenter(IReadOnlyList<(double lat, double lng)> coordinates,
                                    int? retainedZoom)
    {
        double minLat = coordinates.Min(selector: c => c.lat);
        double maxLat = coordinates.Max(selector: c => c.lat);
        double minLng = coordinates.Min(selector: c => c.lng);
        double maxLng = coordinates.Max(selector: c => c.lng);

        return retainedZoom != null
            ? $"map.setView([{Number(value: (minLat + maxLat) / 2)}, {Number(value: (minLng + maxLng) / 2)}], {retainedZoom.Value.ToString(provider: CultureInfo.InvariantCulture)});"
            : $"map.fitBounds([[{Number(value: minLat)}, {Number(value: minLng)}], [{Number(value: maxLat)}, {Number(value: maxLng)}]], {{padding: [50, 50], maxZoom: 18}});";
    }

    /// <summary>
    ///     Hands the place-search box the current GeoNames username, search language and captions, so a change made in
    ///     Settings applies to the open page without a reload. Values go in as JSON string literals, so a stray quote
    ///     can't break out of the script.
    /// </summary>
    internal static string UpdateSearchSettings()
    {
        string userName = JsonSerializer.Serialize(value: HelperVariables.UserSettingGeoNamesUserName ?? "");
        string language = JsonSerializer.Serialize(value: HelperVariables.AppLanguage ?? "");
        return $"if (typeof setSearchSettings === 'function') {{ setSearchSettings({userName}, {language}, {MapPage.SearchTextsJson()}); }}";
    }

    /// <summary>A number the way JavaScript reads it, whatever the culture.</summary>
    private static string Number(double value)
    {
        return value.ToString(provider: CultureInfo.InvariantCulture);
    }
}
