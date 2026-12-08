using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Model;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GeoTagNinja.Helpers.Map;

/// <summary>
///     What the front end knows about the map page, kept up to date from the messages the page posts (clicks, drags,
///     zoom, layer, visible area). UI-free, so it can be tested and shared.
/// </summary>
internal sealed class MapState
{
    /// <summary>The visible area last reported by the page, or null before the first report.</summary>
    internal (double minLat, double minLng, double maxLat, double maxLng)? Bounds { get; private set; }

    /// <summary>The map centre last reported by the page, or null before the first report.</summary>
    internal (double lat, double lng)? Center { get; private set; }

    /// <summary>The zoom level to keep when the "retain zoom" setting is on, or null while none has been captured.</summary>
    internal int? RetainedZoom { get; private set; }

    /// <summary>
    ///     Reads one message from the page, updates the state, and says where the user clicked or dragged the marker.
    /// </summary>
    /// <param name="json">The message as the page posted it (see <see cref="MapWebMessage" />).</param>
    /// <returns>
    ///     The picked position (corrected into the valid range, since zooming far out lets the user click "off the
    ///     world"), or null when the message only carried zoom, layer or viewport information.
    /// </returns>
    internal (double lat, double lng, bool isDragged)? Apply(string json)
    {
        MapWebMessage message = JsonSerializer.Deserialize<MapWebMessage>(json: json);
        if (message == null)
        {
            return null;
        }

        // Zoom is only non-null when the user has zoomed (or a viewport report came in), and only kept on request.
        if (message.zoomLevel > 0 && HelperVariables.UserSettingRetainMapZoom)
        {
            RetainedZoom = message.zoomLevel;
        }

        if (message is { minLat: not null, minLng: not null, maxLat: not null, maxLng: not null })
        {
            Bounds = (message.minLat.Value, message.minLng.Value, message.maxLat.Value, message.maxLng.Value);
        }

        if (message is { centerLat: not null, centerLng: not null })
        {
            Center = (message.centerLat.Value, message.centerLng.Value);
        }

        // Remember which layer the user chose for the rest of the session.
        string layerName = message.layer;
        HelperVariables.HTMLDefaultLayer =
            MapLayers.GetMapLayers().FirstOrDefault(predicate: layer => layer.Value == layerName).Key ??
            HelperVariables.HTMLDefaultLayer;

        // Zoom, layer and viewport events carry no position: they must not count as a click at 0,0.
        if (message.lat == null || message.lng == null)
        {
            return null;
        }

        return (CoordinateParsing.GenericCorrectInvalidCoordinate(coordHalfPair: message.lat.Value),
                CoordinateParsing.GenericCorrectInvalidCoordinate(coordHalfPair: message.lng.Value),
                message.isDragged == true);
    }

    /// <summary>Whether a position is inside the area the map currently shows (false until an area is known).</summary>
    internal bool IsInsideViewport((double lat, double lng) coordinate)
    {
        if (Bounds == null)
        {
            return false;
        }

        const double Epsilon = 0.0000001;
        (double minLat, double minLng, double maxLat, double maxLng) = Bounds.Value;
        return coordinate.lat >= minLat - Epsilon && coordinate.lat <= maxLat + Epsilon &&
               coordinate.lng >= minLng - Epsilon && coordinate.lng <= maxLng + Epsilon;
    }

    /// <summary>
    ///     Decides whether showing these positions needs the map to move: always when the "always recentre" setting is
    ///     on, otherwise only when one of them is outside the visible area.
    /// </summary>
    internal bool ShouldRecenter(IReadOnlyList<(double lat, double lng)> coordinates)
    {
        return HelperVariables.UserSettingAlwaysRecenterMap || coordinates.Any(predicate: c => !IsInsideViewport(coordinate: c));
    }
}
