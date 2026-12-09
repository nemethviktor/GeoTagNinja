using NLog;
using GeoTagNinja.Helpers.UI;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace GeoTagNinja.Helpers.Data;

internal static class Favourites
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>The favourite with this name (case does not matter: "paris" and "Paris" are one favourite), or null.</summary>
    internal static Favourite GetFavouriteByName(string favouriteName)
    {
        return string.IsNullOrWhiteSpace(value: favouriteName)
            ? null
            : HelperVariables.Favourites.FirstOrDefault(predicate: f => string.Equals(a: f.FavouriteName,
                b: favouriteName.Trim(), comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    internal static void RemoveFavouriteByName(string favouriteName)
    {
        Favourite itemToRemove = GetFavouriteByName(favouriteName: favouriteName);

        if (itemToRemove != null)
        {
            _ = HelperVariables.Favourites.Remove(item: itemToRemove);
        }
    }

    #region GeoSetter Favourites/Import

    /// <summary>What importing GeoSetter's favourites did. The caller tells the user; Core shows nothing.</summary>
    /// <param name="Imported">Favourites added or replaced.</param>
    /// <param name="Skipped">Entries left out: no name, or no usable position.</param>
    /// <param name="Error">The reason the file could not be read or the favourites not saved, or null.</param>
    internal sealed class GeoSetterImportResult
    {
        internal GeoSetterImportResult(int Imported,
                                       int Skipped,
                                       string Error)
        {
            this.Imported = Imported;
            this.Skipped = Skipped;
            this.Error = Error;
        }

        internal int Imported { get; }
        internal int Skipped { get; }
        internal string Error { get; }
    }

    /// <summary>
    ///     Imports GeoSetter's favourites and tells the user how it went (the WinForms front end of
    ///     <see cref="ImportGeoSetterFavourites" />).
    /// </summary>
    /// <param name="fileNameToParse">The <c>favorites.xml</c> path.</param>
    internal static void ParseGeoSetterFavouritesXmlToFavourite(string fileNameToParse)
    {
        GeoSetterImportResult result = ImportGeoSetterFavourites(fileNameToParse: fileNameToParse);
        if (result.Error != null)
        {
            UiServices.ShowMessageBox(
                message: HelperControlAndMessageBoxHandling.ReturnControlText(
                    controlName: "mbx_FrmMainApp_ErrorImportGeoSetterFavourites",
                    fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox) +
                    Environment.NewLine + result.Error,
                icon: UiMessageIcon.Error,
                buttons: UiMessageButtons.OK);
            return;
        }

        if (result.Skipped > 0)
        {
            Log.Info(message: $"{result.Skipped} GeoSetter favourites had no name or no usable position and were skipped.");
        }

        if (result.Imported > 0)
        {
            UiServices.ReloadFavouritesDropDown();
        }

        UiServices.ShowMessageBox(
            message: HelperControlAndMessageBoxHandling.ReturnControlText(
                controlName: "mbx_FrmMainApp_InfoImportGeoSetterFavouritesDone",
                fakeControlType: HelperControlAndMessageBoxHandling.FakeControlTypes.MessageBox) +
                Environment.NewLine + result.Imported,
            icon: UiMessageIcon.Information,
            buttons: UiMessageButtons.OK);
    }

    /// <summary>
    ///     Reads GeoSetter's favourites file (<c>favorites.xml</c>) and merges it into the favourites, then saves them.
    /// </summary>
    /// <remarks>
    ///     A favourite with the same name (case aside) is replaced, but keeps its keywords: GeoSetter has none, so
    ///     the import must not wipe the ones the user added here. Nothing is changed if the file cannot be read or the
    ///     save fails.
    /// </remarks>
    /// <param name="fileNameToParse">The <c>favorites.xml</c> path.</param>
    internal static GeoSetterImportResult ImportGeoSetterFavourites(string fileNameToParse)
    {
        List<Favourite> parsed;
        int skipped;
        try
        {
            // Load, not Parse(ReadAllText): the file's own encoding declaration decides how names are read.
            parsed = ParseGeoSetterFavourites(doc: XDocument.Load(uri: fileNameToParse), skipped: out skipped);
        }
        catch (Exception ex)
        {
            Log.Error(message: "Could not read the GeoSetter favourites", argument: ex);
            return new GeoSetterImportResult(Imported: 0, Skipped: 0, Error: ex.Message);
        }

        if (parsed.Count == 0)
        {
            return new GeoSetterImportResult(Imported: 0, Skipped: skipped, Error: null);
        }

        List<Favourite> previous = [.. HelperVariables.Favourites];
        try
        {
            MergeImported(existing: HelperVariables.Favourites, imported: parsed);
            DataWriteSQLiteClearAndUpdateFavourites();
        }
        catch (Exception ex)
        {
            // the write is a transaction, so the database is as it was: put the list back to match.
            HelperVariables.Favourites.Clear();
            foreach (Favourite favourite in previous)
            {
                _ = HelperVariables.Favourites.Add(item: favourite);
            }

            return new GeoSetterImportResult(Imported: 0, Skipped: skipped, Error: ex.Message);
        }

        return new GeoSetterImportResult(Imported: parsed.Count, Skipped: skipped, Error: null);
    }

    /// <summary>
    ///     Turns GeoSetter's <c>geosetterpositions</c> elements into favourites. Pure: no files, no database.
    /// </summary>
    /// <param name="doc">The parsed favorites.xml.</param>
    /// <param name="skipped">How many entries had no name or no usable latitude and longitude.</param>
    internal static List<Favourite> ParseGeoSetterFavourites(XDocument doc,
                                                             out int skipped)
    {
        List<Favourite> result = [];
        skipped = 0;

        foreach (XElement item in doc.Descendants(name: "geosetterpositions").Elements())
        {
            string name = ((string)item.Attribute(name: "name"))?.Trim();

            // a missing or unreadable position is not 0,0 (the Gulf of Guinea): leave the entry out.
            if (string.IsNullOrEmpty(value: name) ||
                !TryDouble(text: (string)item.Attribute(name: "lat"), value: out double lat) ||
                !TryDouble(text: (string)item.Attribute(name: "lng"), value: out double lng) ||
                Math.Abs(value: lat) > 90 || Math.Abs(value: lng) > 180)
            {
                skipped++;
                continue;
            }

            string latText = lat.ToString(format: "R", provider: CultureInfo.InvariantCulture);
            string lngText = lng.ToString(format: "R", provider: CultureInfo.InvariantCulture);

            // GeoSetter's altitude is always in metres, possibly with decimals. No altitude stays blank, not 0.
            string altitude = "";
            string altitudeRef = "";
            if (TryDouble(text: (string)item.Attribute(name: "alt"), value: out double alt))
            {
                altitude = alt.ToString(format: "R", provider: CultureInfo.InvariantCulture);
                altitudeRef = alt >= 0 ? "Above Sea Level" : "Below Sea Level"; // 0 is sea level, so "above"
            }

            result.Add(item: new Favourite
            {
                FavouriteName = name,
                GPSLatitude = latText,
                GPSLatitudeRef = lat < 0.0 ? "South" : "North",
                GPSLongitude = lngText,
                GPSLongitudeRef = lng < 0.0 ? "West" : "East",
                GPSAltitude = altitude,
                GPSAltitudeRef = altitudeRef,
                Coordinates = $"{latText};{lngText}",
                City = (string)item.Attribute(name: "city"),
                CountryCode = (string)item.Attribute(name: "ctrycode"),
                Country = (string)item.Attribute(name: "ctry"),
                State = (string)item.Attribute(name: "state"),
                Sublocation = (string)item.Attribute(name: "subloc"),
                Radius = TryDouble(text: (string)item.Attribute(name: "radius"), value: out double radius)
                    ? Math.Max(val1: 0, val2: (int)radius)
                    : 0,
                AutoAssign = TryDouble(text: (string)item.Attribute(name: "autoassign"), value: out double auto) && auto != 0,
                Snap = TryDouble(text: (string)item.Attribute(name: "snap"), value: out double snap) && snap != 0,
                TimeZoneId = (string)item.Attribute(name: "tz") ?? ""
            });
        }

        return result;

        static bool TryDouble(string text,
                              out double value)
        {
            return double.TryParse(s: text, style: NumberStyles.Float, provider: CultureInfo.InvariantCulture,
                       result: out value) &&
                   !double.IsNaN(d: value) && !double.IsInfinity(d: value);
        }
    }

    /// <summary>
    ///     Adds the imported favourites to the set, each replacing the one with the same name (case aside) but keeping
    ///     that one's keywords, which the import knows nothing about.
    /// </summary>
    internal static void MergeImported(HashSet<Favourite> existing,
                                       IEnumerable<Favourite> imported)
    {
        foreach (Favourite favourite in imported)
        {
            Favourite same = existing.FirstOrDefault(predicate: f => string.Equals(a: f.FavouriteName,
                b: favourite.FavouriteName, comparisonType: StringComparison.OrdinalIgnoreCase));
            if (same != null)
            {
                if (favourite.Keywords.Count == 0)
                {
                    favourite.Keywords = [.. same.Keywords ?? []];
                }

                _ = existing.Remove(item: same);
            }

            _ = existing.Add(item: favourite);
        }
    }

    #endregion

    /// <summary>
    ///     Reads the Favourites table from SQLite.
    /// </summary>
    internal static void DataReadSQLiteFavourites()
    {
        using SQLiteConnection SQLiteDB = new(connectionString:
            $"Data Source={HelperVariables.SettingsDatabaseFilePath}");
        SQLiteDB.Open();

        string commandText = @"
                                SELECT *
                                FROM Favourites
                                WHERE 1=1
                                ORDER BY 1;

								"
            ;

        SQLiteCommand SQLiteCommand = new(commandText: commandText, connection: SQLiteDB);

        SQLiteDataReader reader = SQLiteCommand.ExecuteReader();
        DataTable dataTable = new();
        dataTable.Load(reader: reader);
        HelperVariables.Favourites.Clear();

        foreach (DataRow row in dataTable.Rows)
        {
            Favourite favourite = new()
            {
                FavouriteName = row[columnName: "favouriteName"]?.ToString(),
                GPSLatitude = row[columnName: "GPSLatitude"]?.ToString(),
                GPSLatitudeRef = row[columnName: "GPSLatitudeRef"]?.ToString(),
                GPSLongitude = row[columnName: "GPSLongitude"]?.ToString(),
                GPSLongitudeRef = row[columnName: "GPSLongitudeRef"]?.ToString(),
                GPSAltitude = row[columnName: "GPSAltitude"]?.ToString(),
                GPSAltitudeRef = row[columnName: "GPSAltitudeRef"]?.ToString(),
                Coordinates = row[columnName: "Coordinates"]?.ToString(),
                City = row[columnName: "City"]?.ToString(),
                CountryCode = row[columnName: "CountryCode"]?.ToString(),
                Country = row[columnName: "Country"]?.ToString(),
                State = row[columnName: "State"]?.ToString(),
                Sublocation = row[columnName: "Sublocation"]?.ToString(),
                Radius = ReadInt(row: row, columnName: "Radius"),
                AutoAssign = ReadInt(row: row, columnName: "AutoAssign") != 0,
                Snap = ReadInt(row: row, columnName: "Snap") != 0,
                TimeZoneId = ReadText(row: row, columnName: "TimeZoneId"),
                Keywords = FavouriteKeywords.Split(stored: ReadText(row: row, columnName: "Keywords"))
            };

            _ = HelperVariables.Favourites.Add(item: favourite);
        }
    }

    /// <summary>
    ///     Makes a favourite out of a photo: its position, altitude and location names. The auto-assign settings start
    ///     off (no radius, nothing assigned), for the user to choose.
    /// </summary>
    /// <param name="directoryElement">The photo.</param>
    /// <param name="favouriteName">The name to give the favourite.</param>
    /// <returns>The favourite, or null for a folder (or nothing) and for a photo with no usable position.</returns>
    internal static Favourite FromDirectoryElement(DirectoryElement directoryElement,
                                                   string favouriteName)
    {
        if (directoryElement is not { Type: DirectoryElement.ElementType.File })
        {
            return null;
        }

        Favourite favourite = new()
        {
            FavouriteName = favouriteName,
            GPSLatitude = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSLatitude),
            GPSLatitudeRef = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSLatitudeRef),
            GPSLongitude = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSLongitude),
            GPSLongitudeRef = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSLongitudeRef),
            GPSAltitude = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSAltitude),
            GPSAltitudeRef = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.GPSAltitudeRef),
            Coordinates = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.Coordinates),
            City = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.City),
            CountryCode = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.CountryCode),
            Country = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.Country),
            State = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.State),
            Sublocation = AttributeText(de: directoryElement, attribute: SourcesAndAttributes.ElementAttribute.Sublocation)
        };

        return Geo.FavouriteMatcher.TryGetPosition(favourite: favourite, latitude: out _, longitude: out _)
            ? favourite
            : null;
    }

    /// <summary>
    ///     An attribute as text for storing, with the app's "blank" marker turned into an actual blank.
    /// </summary>
    private static string AttributeText(DirectoryElement de,
                                        SourcesAndAttributes.ElementAttribute attribute)
    {
        string text = de.GetAttributeValueAsString(attribute: attribute, notFoundValue: "",
            context: ValueFormatContext.RoundTrip);

        return text == NullEquivalents.StringGeneric
            ? ""
            : text;
    }

    /// <summary>
    ///     Reads a text column that an older database may not have yet (or may hold NULL in).
    /// </summary>
    private static string ReadText(DataRow row,
                                   string columnName)
    {
        return row.Table.Columns.Contains(name: columnName) && row[columnName: columnName] is not DBNull
            ? row[columnName: columnName].ToString()
            : "";
    }

    /// <summary>
    ///     Reads an integer column that an older database may not have yet (or may hold NULL in).
    /// </summary>
    private static int ReadInt(DataRow row,
                               string columnName)
    {
        return int.TryParse(s: ReadText(row: row, columnName: columnName), style: NumberStyles.Integer,
            provider: CultureInfo.InvariantCulture, result: out int value)
            ? value
            : 0;
    }

    /// <summary>
    ///     Clears the whole Favourites table and rewrites it.
    ///     Obvs chatGPT because I'm lazy.
    /// </summary>
    internal static void DataWriteSQLiteClearAndUpdateFavourites()
    {
        Log.Info(message: "Starting");

        using SQLiteConnection SQLiteDB =
            new(connectionString: $"Data Source={HelperVariables.SettingsDatabaseFilePath}");
        SQLiteDB.Open();

        using SQLiteTransaction SQLiteTransaction = SQLiteDB.BeginTransaction();

        try
        {
            // Clear the table first
            using (SQLiteCommand deleteCommand = new(commandText: "DELETE FROM Favourites;", connection: SQLiteDB,
                       transaction: SQLiteTransaction))
            {
                _ = deleteCommand.ExecuteNonQuery();
            }

            // Prepare the INSERT command once and reuse it
            using (SQLiteCommand insertCommand = new(commandText: @"
            INSERT INTO Favourites (
                favouriteName,
                GPSAltitude,
                GPSAltitudeRef,
                GPSLatitude,
                GPSLatitudeRef,
                GPSLongitude,
                GPSLongitudeRef,
                Coordinates,
                City,
                CountryCode,
                Country,
                State,
                Sublocation,
                Radius,
                AutoAssign,
                Snap,
                TimeZoneId,
                Keywords
            ) VALUES (
                @favouriteName,
                @GPSAltitude,
                @GPSAltitudeRef,
                @GPSLatitude,
                @GPSLatitudeRef,
                @GPSLongitude,
                @GPSLongitudeRef,
                @Coordinates,
                @City,
                @CountryCode,
                @Country,
                @State,
                @Sublocation,
                @Radius,
                @AutoAssign,
                @Snap,
                @TimeZoneId,
                @Keywords
            );", connection: SQLiteDB, transaction: SQLiteTransaction))
            {
                // Add parameters once — values will be updated inside the loop
                _ = insertCommand.Parameters.Add(parameterName: "@favouriteName", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSLatitude", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSLatitudeRef", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSLongitude", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSLongitudeRef", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSAltitude", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@GPSAltitudeRef", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@Coordinates", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@City", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@CountryCode", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@Country", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@State", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@Sublocation", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@Radius", parameterType: DbType.Int32);
                _ = insertCommand.Parameters.Add(parameterName: "@AutoAssign", parameterType: DbType.Int32);
                _ = insertCommand.Parameters.Add(parameterName: "@Snap", parameterType: DbType.Int32);
                _ = insertCommand.Parameters.Add(parameterName: "@TimeZoneId", parameterType: DbType.String);
                _ = insertCommand.Parameters.Add(parameterName: "@Keywords", parameterType: DbType.String);

                foreach (Favourite favourite in HelperVariables.Favourites)
                {
                    insertCommand.Parameters[parameterName: "@favouriteName"].Value = favourite.FavouriteName;
                    insertCommand.Parameters[parameterName: "@GPSLatitude"].Value = favourite.GPSLatitude;
                    insertCommand.Parameters[parameterName: "@GPSLatitudeRef"].Value = favourite.GPSLatitudeRef;
                    insertCommand.Parameters[parameterName: "@GPSLongitude"].Value = favourite.GPSLongitude;
                    insertCommand.Parameters[parameterName: "@GPSLongitudeRef"].Value = favourite.GPSLongitudeRef;
                    insertCommand.Parameters[parameterName: "@GPSAltitude"].Value = favourite.GPSAltitude;
                    insertCommand.Parameters[parameterName: "@GPSAltitudeRef"].Value = favourite.GPSAltitudeRef;
                    insertCommand.Parameters[parameterName: "@Coordinates"].Value = favourite.Coordinates;
                    insertCommand.Parameters[parameterName: "@City"].Value = favourite.City;
                    insertCommand.Parameters[parameterName: "@CountryCode"].Value = favourite.CountryCode;
                    insertCommand.Parameters[parameterName: "@Country"].Value = favourite.Country;
                    insertCommand.Parameters[parameterName: "@State"].Value = favourite.State;
                    insertCommand.Parameters[parameterName: "@Sublocation"].Value = favourite.Sublocation;
                    insertCommand.Parameters[parameterName: "@Radius"].Value = Math.Max(val1: 0, val2: favourite.Radius);
                    insertCommand.Parameters[parameterName: "@AutoAssign"].Value = favourite.AutoAssign ? 1 : 0;
                    insertCommand.Parameters[parameterName: "@Snap"].Value = favourite.Snap ? 1 : 0;
                    insertCommand.Parameters[parameterName: "@TimeZoneId"].Value = favourite.TimeZoneId ?? "";
                    insertCommand.Parameters[parameterName: "@Keywords"].Value =
                        FavouriteKeywords.Join(keywords: favourite.Keywords);

                    _ = insertCommand.ExecuteNonQuery();
                }
            }

            SQLiteTransaction.Commit();
            Log.Info(message: "Favourites successfully saved.");
        }
        catch (Exception ex)
        {
            Log.Error(message: "Error saving favourites", argument: ex);
            SQLiteTransaction.Rollback();
            throw;
        }
    }

    // The "Favourites" table used to be created here as well, from a second copy of the DDL in
    // DatabaseAndStartup.DataCreateSQLiteDB. Both copies now live in DatabaseSchema, which creates the table.
    // (The column is favouriteName rather than locationName because the original name was released before it got
    // renamed; DatabaseAndStartup.DataCreateSQLiteDB migrates the old databases.)
}