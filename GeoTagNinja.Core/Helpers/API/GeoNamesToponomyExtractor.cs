using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Helpers.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RestSharp;
using RestSharp.Authenticators;
using System;
using System.Diagnostics;

namespace GeoTagNinja.Helpers.API;

internal static class GeoNamesToponomyExtractor
{
    /// <summary>
    ///     Responsible for pulling the toponomy response for the API
    /// </summary>
    /// <param name="latitude">As on the tin.</param>
    /// <param name="longitude">As on the tin.</param>
    /// <returns>Structured toponomy response</returns>
    internal static GeoResponseToponomy API_ExifGetGeoDataFromWebToponomy(string latitude,
                                                                          string longitude,
                                                                          string radius)
    {
        EnsureCredentialsLoaded();

        GeoResponseToponomy returnVal = new();
        RestClientOptions options = new(baseUrl: "http://api.geonames.org")
        {
            Authenticator = new HttpBasicAuthenticator(username: HelperVariables.UserSettingGeoNamesUserName, password: HelperVariables.UserSettingGeoNamesPwd)
        };
        RestClient client = new(options: options);

        string SOnlyShowFCodePPL = HelperVariables.UserSettingOnlyShowFCodePPL
            ? "&fcode=PPL"
            : "";

        RestRequest requestToponomy = new(resource:
            $"findNearbyPlaceNameJSON?lat={latitude}&lng={longitude}&lang={HelperVariables.APILanguageToUse}{SOnlyShowFCodePPL}&style=FULL&radius={radius}&maxRows={HelperVariables.ToponyMaxRowsChoiceOfferCount}");
        RestResponse responseToponomy = client.ExecuteGet(request: requestToponomy);
        // check API reponse is OK and isn't telling us that we're out of our allocated limit
        // GeoNames answers a bad or missing user name ("user does not exist") with a "status" object and no places.
        // That is not "offline", so it is reported with GeoNames' own message rather than falling through as an empty result.
        string statusMessage = StatusMessageOf(content: responseToponomy.Content);
        if (responseToponomy.Content != null && !
            responseToponomy.Content.Contains(value: "the hourly limit of ") && statusMessage == null)
        {
            HelperVariables.OperationAPIReturnedOKResponse = true;
            JObject data = (JObject)JsonConvert.DeserializeObject(value: responseToponomy.Content);
            GeoResponseToponomy geoResponseToponomy = GeoResponseToponomy.FromJson(Json: data.ToString());
            returnVal = geoResponseToponomy;
        }
        else if (responseToponomy.Content != null)
        {
            string apiMessage = statusMessage ?? string.Empty;
            if (statusMessage == null)
            {
                try
                {
                    // Parse the string into a JObject
                    JObject apiContentDetails = JObject.Parse(responseToponomy.Content);

                    // Access the nested "message" field
                    apiMessage = apiContentDetails["status"]["message"].ToString();
                }
                catch (Exception ex)
                {
                    Debug.Print(ex.Message);
                }
            }
            HelperVariables.OperationAPIReturnedOKResponse = false;
            UiServices.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_Helper_WarningGeoNamesAPIResponse",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox)
                    + Environment.NewLine
                    + apiMessage,
                icon: UiMessageIcon.Warning,
                buttons: UiMessageButtons.OK);
        }

        // If we have any data we make some changes (to altitude).
        if (returnVal.Geonames != null && HelperVariables.UserSettingDoNotDownloadAltitude)
        {
            foreach (Geoname geoname in returnVal.Geonames)
            {
                // If the user has chosen to not download altitude, set it to a value that's out of bounds and is thus ignored later.
                geoname.Srtm3 = -99999;
            }
        }

        return returnVal;
    }

    /// <summary>The "status.message" of a GeoNames error reply, or null when the content is not an error reply.</summary>
    internal static string StatusMessageOf(string content)
    {
        if (string.IsNullOrWhiteSpace(value: content))
        {
            return null;
        }

        try
        {
            return JObject.Parse(json: content)["status"]?["message"]?.ToString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the GeoNames user name and password from the settings the first time they are needed.</summary>
    private static void EnsureCredentialsLoaded()
    {
        if (HelperVariables.UserSettingGeoNamesUserName == null)
        {
            try
            {
                HelperVariables.UserSettingGeoNamesUserName = ApplicationSettings.DataReadSQLiteSettings(dataTable: HelperVariables.DtHelperDataApplicationSettings, settingTabPage: "tpg_Application", settingId: "tbx_GeoNames_UserName");
                HelperVariables.UserSettingGeoNamesPwd = ApplicationSettings.DataReadSQLiteSettings(dataTable: HelperVariables.DtHelperDataApplicationSettings, settingTabPage: "tpg_Application", settingId: "tbx_GeoNames_Pwd");
            }
            catch (Exception)
            {
                UiServices.ShowMessageBox(
                    message: HelperControlAndMessageBoxHandling.ReturnControlText(
                        controlName: "mbx_Helper_ErrorCantReadDefaultSQLiteDB",
                        fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox),
                    icon: UiMessageIcon.Error,
                    buttons: UiMessageButtons.OK);
            }
        }
    }

    /// <summary>
    ///     Asks GeoNames for the height above sea level of a point (the SRTM3 elevation model).
    /// </summary>
    /// <param name="latitude">Signed decimal degrees, invariant text.</param>
    /// <param name="longitude">Signed decimal degrees, invariant text.</param>
    /// <returns>The height in metres, or null when GeoNames has none for the point (open sea) or could not be reached.</returns>
    internal static double? API_GetAltitudeFromWeb(string latitude,
                                                   string longitude)
    {
        EnsureCredentialsLoaded();

        RestClientOptions options = new(baseUrl: "http://api.geonames.org")
        {
            Authenticator = new HttpBasicAuthenticator(username: HelperVariables.UserSettingGeoNamesUserName, password: HelperVariables.UserSettingGeoNamesPwd)
        };
        RestClient client = new(options: options);
        RestResponse response = client.ExecuteGet(request: new RestRequest(resource: $"srtm3JSON?lat={latitude}&lng={longitude}"));

        if (string.IsNullOrWhiteSpace(value: response.Content))
        {
            return null;
        }

        try
        {
            JObject data = JObject.Parse(json: response.Content);
            if (data["srtm3"] == null)
            {
                // an error body: {"status": {"message": ...}}
                return null;
            }

            double metres = data["srtm3"].Value<double>();

            // the model's "no data" marker, which it gives over water
            return Math.Abs(value: metres) > 32000.0
                ? null
                : metres;
        }
        catch (Exception ex)
        {
            Debug.Print(message: ex.Message);
            return null;
        }
    }
}
