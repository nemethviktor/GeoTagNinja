using GeoTagNinja.Helpers.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GeoTagNinja.Helpers.Map;

/// <summary>
///     Builds the HTML of the Leaflet map from <c>Resources/map.html</c> (a template with <c>{ HTMLxxx }</c> and
///     <c>replaceXxx</c> placeholders) for any front end that hosts it in a WebView2. UI-free: it only produces text.
/// </summary>
/// <remarks>
///     This is the lean version used by the Avalonia app: tile layers, colour mode, search box, initial view and the
///     selected photos' markers. The WinForms form builds the same template itself and additionally fills the
///     overlay placeholders (track paths, field-of-view cones, destination lines), which are left empty here until the
///     Avalonia app gets those features.
/// </remarks>
internal static class MapPage
{
    private static string _template;
    private static string _polylineDecoratorScript;

    /// <summary>
    ///     Builds the page.
    /// </summary>
    /// <param name="initialView">
    ///     Where to start: a centre and zoom, or null for a whole-world view. (Selected photos are shown afterwards with
    ///     <see cref="MapScripts.ShowMarkers" />, so the page itself starts without markers.)
    /// </param>
    /// <returns>The complete HTML document.</returns>
    internal static string Build((double lat, double lng, int zoom)? initialView)
    {
        string html = Template;

        // Credentials and texts reach the page as JSON string literals, so a stray quote in a username or key can't
        // break out of the script.
        html = html.Replace(oldValue: "replaceGeoNamesUserName",
            newValue: JsonSerializer.Serialize(value: HelperVariables.UserSettingGeoNamesUserName ?? ""));
        html = html.Replace(oldValue: "replaceSearchLanguage",
            newValue: JsonSerializer.Serialize(value: HelperVariables.AppLanguage ?? ""));
        html = html.Replace(oldValue: "replaceSearchTexts", newValue: SearchTextsJson());
        html = html.Replace(oldValue: "replaceArcGisApiKey",
            newValue: JsonSerializer.Serialize(value: HelperVariables.UserSettingArcGisApiKey ?? ""));

        // The layer declarations: which layer shows first, and the name-to-layer list for the layer menu.
        string layerList = string.Concat(values: MapLayers.GetMapLayers()
                                                          .Select(selector: layer => $"\"{layer.Value}\": {layer.Key},{Environment.NewLine}"));

        string view = initialView == null
            ? "map.setView([20, 0], 2);"
            : FormattableString.Invariant(formattable: $"map.setView([{initialView.Value.lat}, {initialView.Value.lng}], {initialView.Value.zoom});");

        Dictionary<string, string> replacements = new()
        {
            ["{ HTMLMapStyleCSS }"] = StyleCss(colourMode: HelperVariables.UserSettingMapColourMode),
            ["{ HTMLSelectDefaultLayer }"] = $"var map = L.map('map', {{ layers: [{HelperVariables.HTMLDefaultLayer}]}});",
            ["{ HTMLSelectFirstLayer }"] = $"var baseMaps = {{{Environment.NewLine}{layerList} }};",
            ["{ HTMLMapInitialView }"] = view,
            ["{ HTMLPolylineDecoratorScript }"] = PolylineDecoratorScript,
            ["{ HTMLAddMarker }"] = "",
            ["{ HTMLCreatePoints }"] = "",
            ["{ HTMLShowLines }"] = "",
            ["{ HTMLShowPoints }"] = "",
            ["{ HTMLShowFOVPolygon }"] = "",
            ["{ HTMLShowPolyLine }"] = ""
        };
        foreach (KeyValuePair<string, string> replacement in replacements)
        {
            html = html.Replace(oldValue: replacement.Key, newValue: replacement.Value);
        }

        return html;
    }

    /// <summary>
    ///     The CSS that makes the map fill the whole view, plus the dark filter of the chosen colour mode.
    /// </summary>
    /// <param name="colourMode">"DarkInverse", "DarkPale", or anything else for the normal colours.</param>
    internal static string StyleCss(string colourMode)
    {
        string filter = colourMode switch
        {
            "DarkInverse" => "filter: invert(100%) hue-rotate(180deg) brightness(95%) contrast(90%);",
            "DarkPale" => "filter: brightness(55%) contrast(90%);",
            _ => ""
        };

        return "#map { border: 3px !important; border-color: black; bottom: 0; height: 100% !important; left: 0; " +
               "position: fixed; right: 0; top: 0; width: 100% !important; " + filter + " }";
    }

    /// <summary>The page template, read once.</summary>
    private static string Template =>
        _template ??= File.ReadAllText(path: Path.Combine(path1: HelperVariables.ResourcesFolderPath, path2: "map.html"));

    /// <summary>
    ///     The arrow-head plug-in. It is inlined into the page because a page loaded from a string has no origin, so a
    ///     relative script path would never resolve.
    /// </summary>
    private static string PolylineDecoratorScript =>
        _polylineDecoratorScript ??= File.ReadAllText(path: Path.Combine(path1: HelperVariables.ResourcesFolderPath,
            path2: "leaflet.polylineDecorator.js"));

    /// <summary>The place-search box's own captions in the app language, as a JSON object for the page.</summary>
    private static string SearchTextsJson()
    {
        string Text(string controlName) =>
            HelperControlAndMessageBoxHandling.ReturnControlText(controlName: controlName,
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.Label);

        return JsonSerializer.Serialize(value: new Dictionary<string, string>
        {
            ["placeholder"] = Text(controlName: "lbl_MapSearch_Placeholder"),
            ["searching"] = Text(controlName: "lbl_MapSearch_Searching"),
            ["noResults"] = Text(controlName: "lbl_MapSearch_NoResults"),
            ["noSuggestions"] = Text(controlName: "lbl_MapSearch_NoSuggestions")
        });
    }
}
