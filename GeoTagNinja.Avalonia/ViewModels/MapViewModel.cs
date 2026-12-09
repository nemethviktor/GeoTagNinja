using CommunityToolkit.Mvvm.ComponentModel;
using GeoTagNinja.Helpers;
using GeoTagNinja.Helpers.Map;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using NLog;
using System;
using System.Collections.Generic;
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

    /// <summary>The position the user last clicked or dragged to on the map, as text, or a hint before there is one.</summary>
    [ObservableProperty]
    private string _pickedText = "Click the map to pick a position";

    /// <summary>False when the browser could not start; the pane then shows <see cref="UnavailableMessage" /> instead.</summary>
    [ObservableProperty]
    private bool _isAvailable = true;

    /// <summary>Why the map is not shown (for example a missing WebView2 runtime).</summary>
    [ObservableProperty]
    private string _unavailableMessage = string.Empty;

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

    /// <summary>Reads the hint under the map in the current app language (until a position has been picked).</summary>
    internal void LoadCaptions()
    {
        if (LastPicked == null)
        {
            PickedText = EditFieldViewModel.LocalisedOr(controlName: "lbl_ClickMapToPick", type: HelperControlAndMessageBoxHandling.FakeControlTypes.Label, fallback: "Click the map to pick a position");
        }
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
                PickedText = FormattableString.Invariant(formattable: $"{picked.Value.lat};{picked.Value.lng}");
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
        PickedText = FormattableString.Invariant(formattable: $"{latitude};{longitude}");
        Send(script: MapScripts.ShowMarkers(coordinates: coordinates, recenter: true,
            retainedZoom: HelperVariables.UserSettingRetainMapZoom ? _state.RetainedZoom : null));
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
