using Microsoft.Web.WebView2.Core;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     The WebView2 settings only the map needs, carried over from the WinForms app: the OpenStreetMap tile server and
///     the OSM-run search services ask for an identifying Referer, and a page loaded from a string has none.
/// </summary>
internal static class MapWebViewSetup
{
    /// <summary>The Referer the OpenStreetMap services are told we come from.</summary>
    private const string Referer = "https://www.geotagninja.com/";

    /// <summary>Makes requests to the OSM tile and search services carry the Referer. Call once the browser is ready.</summary>
    internal static void Configure(CoreWebView2 core)
    {
        core.AddWebResourceRequestedFilter(uri: "https://*.tile.openstreetmap.org/*", ResourceContext: CoreWebView2WebResourceContext.Image);
        foreach (string searchUri in new[] { "https://nominatim.openstreetmap.org/*", "https://photon.komoot.io/*" })
        {
            core.AddWebResourceRequestedFilter(uri: searchUri, ResourceContext: CoreWebView2WebResourceContext.All);
        }

        core.WebResourceRequested += (_,
                                      args) => args.Request.Headers.SetHeader(name: "Referer", value: Referer);
    }
}
