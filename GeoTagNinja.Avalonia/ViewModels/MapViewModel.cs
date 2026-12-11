using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Helpers.Map;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>
///     The map pane's logic: shows the positions of the selected files as markers, and turns what the user does on the
///     map (click, drag the marker, zoom) into state. It never touches the browser itself: it hands JavaScript to the
///     view through <see cref="ScriptRequested" /> and receives the page's messages through <see cref="OnWebMessage" />,
///     so it can be tested without a window.
/// </summary>
public sealed partial class MapViewModel : ObservableObject
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly MapState _state = new();

    /// <summary>True once the map page has loaded and can take scripts.</summary>
    private bool _pageReady;

    /// <summary>The newest "show these markers" script that arrived before the page was ready; sent when it is.</summary>
    private string _pendingScript;

    /// <summary>The positions last sent to the map, so selecting the same files again does nothing.</summary>
    private List<(double lat, double lng)> _lastShown = [];

    /// <summary>
    ///     The position shown in the boxes under the map. It follows a click or drag on the map, the selected file, a
    ///     chosen favourite and "Show on Map"; what is typed here is what "Save to File(s)" stages. Held as numbers, never
    ///     as text, so no culture can misread them.
    /// </summary>
    [ObservableProperty]
    private decimal? _latitude;

    /// <summary>The longitude that goes with <see cref="Latitude" />.</summary>
    [ObservableProperty]
    private decimal? _longitude;

    /// <summary>False when the browser could not start; the pane then shows <see cref="UnavailableMessage" /> instead.</summary>
    [ObservableProperty]
    private bool _isAvailable = true;

    /// <summary>Why the map is not shown (for example a missing WebView2 runtime).</summary>
    [ObservableProperty]
    private string _unavailableMessage = string.Empty;

    /// <summary>
    ///     Raised (latitude, longitude, finished drag) when the user clicks the map or drops the marker. The view decides
    ///     what to do; a dropped marker asks whether to put the position on the selected files.
    /// </summary>
    public event Action<double, double, bool> PositionPicked;

    /// <summary>Raised when the view should run this JavaScript in the map page.</summary>
    public event Action<string> ScriptRequested;

    /// <summary>The position picked on the map (click or marker drag) and whether it was a finished drag; null before any.</summary>
    public (double lat, double lng, bool isDragged)? LastPicked { get; private set; }

    /// <summary>
    ///     The HTML for the map page. Starts where the app last showed something, if it knows, else on the whole world.
    /// </summary>
    internal string BuildPage()
    {
        (double lat, double lng, int zoom)? start = HelperVariables.LastLat != null && HelperVariables.LastLng != null
            ? (HelperVariables.LastLat.Value, HelperVariables.LastLng.Value, 10)
            : null;
        return MapPage.Build(initialView: start);
    }

    /// <summary>The page has loaded: sends the markers that were waiting for it.</summary>
    internal void OnPageLoaded()
    {
        _pageReady = true;
        if (_pendingScript != null)
        {
            ScriptRequested?.Invoke(obj: _pendingScript);
            _pendingScript = null;
        }
    }

    private const string SettingsTab = "generic";

    /// <summary>
    ///     Puts the position the app last showed into the boxes (and so the map's starting view): the saved one, or
    ///     NASA's headquarters on a first run, as WinForms did. The stored text is invariant; WinForms read it with the
    ///     PC's culture and, on a comma-decimal PC, silently fell back to the default.
    /// </summary>
    internal void RestoreLastPosition()
    {
        double? lat = ReadSetting(settingId: "lastLat");
        double? lng = ReadSetting(settingId: "lastLng");
        if (!MapPosition.IsUsable(latitude: lat, longitude: lng))
        {
            lat = MapPosition.DefaultLatitude;
            lng = MapPosition.DefaultLongitude;
        }

        HelperVariables.LastLat = lat;
        HelperVariables.LastLng = lng;
        Latitude = (decimal)lat.Value;
        Longitude = (decimal)lng.Value;

        static double? ReadSetting(string settingId)
        {
            string text = ApplicationSettings.DataReadSQLiteSettings(dataTable: HelperVariables.DtHelperDataApplicationSettings,
                settingTabPage: SettingsTab, settingId: settingId);
            return double.TryParse(s: text, style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out double value) ? value : null;
        }
    }

    /// <summary>Remembers the position in the boxes for the next start (called as the window closes).</summary>
    internal void SaveLastPosition()
    {
        if (TryGetPosition(latitude: out double lat, longitude: out double lng))
        {
            MenuSettings.Write(settingId: "lastLat", value: MapPosition.Format(value: lat), settingTabPage: SettingsTab);
            MenuSettings.Write(settingId: "lastLng", value: MapPosition.Format(value: lng), settingTabPage: SettingsTab);
        }
    }

    /// <summary>The position in the boxes, if both are filled in and the latitude is a real one.</summary>
    internal bool TryGetPosition(out double latitude,
                                 out double longitude)
    {
        latitude = 0;
        longitude = 0;
        if (Latitude == null || Longitude == null || !MapPosition.IsValidLatitude(latitude: (double)Latitude.Value))
        {
            return false;
        }

        latitude = (double)Latitude.Value;
        longitude = MapPosition.WrapLongitude(longitude: (double)Longitude.Value);
        return true;
    }

    /// <summary>
    ///     "Show on Map": moves the map to the position in the boxes. Returns false (and does nothing) when they hold no
    ///     usable position, so the caller can say so instead of jumping to 0,0 as WinForms did.
    /// </summary>
    internal bool ShowTyped()
    {
        if (!TryGetPosition(latitude: out double lat, longitude: out double lng))
        {
            return false;
        }

        ShowPosition(latitude: lat, longitude: lng);
        return true;
    }

    private void SetBoxes(double latitude,
                          double longitude)
    {
        Latitude = (decimal)latitude;
        Longitude = (decimal)longitude;
    }

    /// <summary>The browser could not start: the map pane is replaced by a message.</summary>
    internal void OnUnavailable(Exception exception)
    {
        IsAvailable = false;
        UnavailableMessage = string.Format(format: EditFieldViewModel.LocalisedOr(controlName: "mbx_MapUnavailable", type: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox, fallback: "The map could not be started ({0}). It needs the Microsoft Edge WebView2 runtime."), arg0: exception.Message);
    }

    /// <summary>One message from the map page (a click, a marker drag, zoom, layer or viewport change).</summary>
    internal void OnWebMessage(string json)
    {
        try
        {
            (double lat, double lng, bool isDragged)? picked = _state.Apply(json: json);
            if (picked != null)
            {
                LastPicked = picked;
                SetBoxes(latitude: picked.Value.lat, longitude: picked.Value.lng);
                PositionPicked?.Invoke(arg1: picked.Value.lat, arg2: picked.Value.lng, arg3: picked.Value.isDragged);
            }
        }
        catch (Exception ex)
        {
            Log.Warn(exception: ex, message: $"Could not read a map message: {json}");
        }
    }

    /// <summary>
    ///     Shows the selected files on the map: one marker per distinct position (files without a position add none),
    ///     moving the map only when they are out of view or the settings say to always recentre. Selecting nothing, or
    ///     only files without a position, clears the markers and leaves the map where it is.
    /// </summary>
    internal void ShowSelection(IReadOnlyList<DirectoryElement> files)
    {
        List<(double lat, double lng)> coordinates = files.Select(selector: CoordinateOf)
                                                          .Where(predicate: c => c != null)
                                                          .Select(selector: c => c.Value)
                                                          .Distinct()
                                                          .ToList();
        if (coordinates.SequenceEqual(second: _lastShown))
        {
            return;
        }

        _lastShown = coordinates;
        if (coordinates.Count > 0)
        {
            SetBoxes(latitude: coordinates[index: 0].lat, longitude: coordinates[index: 0].lng);
        }

        bool recenter = coordinates.Count > 0 && _state.ShouldRecenter(coordinates: coordinates);
        string script = MapScripts.ShowMarkers(
            coordinates: coordinates,
            recenter: recenter,
            retainedZoom: HelperVariables.UserSettingRetainMapZoom ? _state.RetainedZoom : null);

        Send(script: script);
    }

    /// <summary>
    ///     Moves the map to a position (a favourite chosen in the drop-down), puts the marker there and makes it the
    ///     picked position, so "Apply position to selected" can use it.
    /// </summary>
    internal void ShowPosition(double latitude,
                               double longitude)
    {
        List<(double lat, double lng)> coordinates = [(latitude, longitude)];
        _lastShown = coordinates;
        LastPicked = (latitude, longitude, false);
        SetBoxes(latitude: latitude, longitude: longitude);
        Send(script: MapScripts.ShowMarkers(coordinates: coordinates, recenter: true,
            retainedZoom: HelperVariables.UserSettingRetainMapZoom ? _state.RetainedZoom : null));
    }

    /// <summary>
    ///     Settings were saved: gives the open page's search box the new GeoNames username, language and captions. Does
    ///     nothing before the page has loaded, as the page is then built from the saved settings anyway.
    /// </summary>
    internal void ApplySearchSettings()
    {
        if (_pageReady)
        {
            ScriptRequested?.Invoke(obj: MapScripts.UpdateSearchSettings());
        }
    }

    /// <summary>
    ///     Draws the imported track (<see cref="HelperVariables.LstTrackPath" />, kept as invariant text) as a line, or
    ///     removes the line when the list is empty.
    /// </summary>
    internal void ShowTrack()
    {
        List<(double lat, double lng)> points = [];
        foreach ((string strLat, string strLng) in HelperVariables.LstTrackPath)
        {
            if (double.TryParse(s: strLat, style: System.Globalization.NumberStyles.Float, provider: System.Globalization.CultureInfo.InvariantCulture, result: out double lat) &&
                double.TryParse(s: strLng, style: System.Globalization.NumberStyles.Float, provider: System.Globalization.CultureInfo.InvariantCulture, result: out double lng))
            {
                points.Add(item: (lat, lng));
            }
        }

        Send(script: MapScripts.ShowTrack(points: points));
    }

    private void Send(string script)
    {
        if (_pageReady)
        {
            ScriptRequested?.Invoke(obj: script);
        }
        else
        {
            _pendingScript = script;
        }
    }

    /// <summary>
    ///     The newest latitude and longitude of a file (a staged edit counts), or null when it has none. A position of
    ///     exactly 0,0 counts as none, as in the WinForms app, where it is almost always an unset GPS fix.
    /// </summary>
    private static (double lat, double lng)? CoordinateOf(DirectoryElement file)
    {
        DirectoryElement.AttributeVersion? latVersion = file.GetMaxAttributeVersion(attribute: ElementAttribute.GPSLatitude);
        DirectoryElement.AttributeVersion? lngVersion = file.GetMaxAttributeVersion(attribute: ElementAttribute.GPSLongitude);
        if (latVersion == null || lngVersion == null)
        {
            return null;
        }

        double lat = (double)file.GetAttributeValue<double>(attribute: ElementAttribute.GPSLatitude, version: latVersion, notFoundValue: 0.0);
        double lng = (double)file.GetAttributeValue<double>(attribute: ElementAttribute.GPSLongitude, version: lngVersion, notFoundValue: 0.0);
        return lat == 0.0 && lng == 0.0 ? null : (lat, lng);
    }
}
