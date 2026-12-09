using System;

namespace GeoTagNinja.Helpers.Data;

/// <summary>Where "Open coordinates in ..." (the file list's right-click menu) sends the browser.</summary>
internal enum CoordinateLink
{
    GeoNamesApi,
    Bing,
    GeoNamesMaps,
    Google,
    WeGoHere,
    OpenStreetMap
}

/// <summary>The web addresses behind "Open coordinates in ...", UI-free so they can be tested.</summary>
internal static class CoordinateLinks
{
    /// <summary>The address for a position. Latitude and longitude are the invariant (dot) texts the model gives.</summary>
    internal static string Build(CoordinateLink link,
                                 string latitude,
                                 string longitude)
    {
        switch (link)
        {
            case CoordinateLink.GeoNamesApi:
                string onlyPopulatedPlaces = HelperVariables.UserSettingOnlyShowFCodePPL ? "&fcode=PPL" : "";
                return $"http://api.geonames.org/findNearbyPlaceNameJSON?formatted=true&lat={latitude}&lng={longitude}&lang={HelperVariables.APILanguageToUse}{onlyPopulatedPlaces}&style=FULL&radius={HelperVariables.ToponomyRadiusValue}&maxRows={HelperVariables.ToponyMaxRowsChoiceOfferCount}&username={HelperVariables.UserSettingGeoNamesUserName}&password=any";
            case CoordinateLink.Bing:
                return $"https://www.bing.com/maps/default.aspx?cp={latitude}~{longitude}&lvl=16&style=r";
            case CoordinateLink.GeoNamesMaps:
                return $"https://www.geonames.org/maps/google_{latitude}_{longitude}.html";
            case CoordinateLink.Google:
                return $"https://www.google.com/maps/search/?api=1&query={latitude}%2C{longitude}";
            case CoordinateLink.WeGoHere:
                return $"https://wego.here.com/location/?map={latitude},{longitude},16";
            case CoordinateLink.OpenStreetMap:
                return $"https://www.openstreetmap.org/?mlat={latitude}&mlon={longitude}#map=16/{latitude}/{longitude}";
            default:
                throw new ArgumentOutOfRangeException(paramName: nameof(link), actualValue: link, message: null);
        }
    }
}
