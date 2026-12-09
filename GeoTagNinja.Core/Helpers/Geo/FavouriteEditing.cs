using GeoTagNinja.Helpers.Data;
using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Geo;

/// <summary>What is wrong with an edited favourite, if anything.</summary>
internal enum FavouriteProblem
{
    None,
    NameBlank,
    NameTaken,
    AltitudeInvalid
}

/// <summary>
///     The values on the Manage Favourites details panel, as the user typed them. Nothing is checked until
///     <see cref="FavouriteEditing.TryAccept" /> copies them into the favourite.
/// </summary>
internal sealed class FavouriteDraft
{
    internal string Name { get; set; } = "";
    internal int Radius { get; set; }
    internal bool AutoAssign { get; set; }
    internal bool Snap { get; set; }

    /// <summary>The altitude in metres as typed (in the user's number format), or blank for none.</summary>
    internal string Altitude { get; set; } = "";

    internal string TimeZoneId { get; set; } = "";
    internal string CountryCode { get; set; } = "";
    internal string Country { get; set; } = "";
    internal string State { get; set; } = "";
    internal string City { get; set; } = "";
    internal string Sublocation { get; set; } = "";
    internal List<string> Keywords { get; set; } = [];
}

/// <summary>
///     The rules for editing the list of favourites (the Manage Favourites dialog) and for using one on a photo. No
///     window and no database here, so the rules are tested; the dialog edits a working copy of the list and only the
///     OK button writes (<see cref="Commit" />).
/// </summary>
internal static class FavouriteEditing
{
    /// <summary>The favourite as the details panel shows it.</summary>
    internal static FavouriteDraft DraftOf(Favourite favourite)
    {
        return new FavouriteDraft
        {
            Name = favourite?.FavouriteName ?? "",
            Radius = Math.Max(val1: 0, val2: favourite?.Radius ?? 0),
            AutoAssign = favourite?.AutoAssign ?? false,
            Snap = favourite?.Snap ?? false,
            Altitude = favourite?.GPSAltitude ?? "",
            TimeZoneId = favourite?.TimeZoneId ?? "",
            CountryCode = favourite?.CountryCode ?? "",
            Country = favourite?.Country ?? "",
            State = favourite?.State ?? "",
            City = favourite?.City ?? "",
            Sublocation = favourite?.Sublocation ?? "",
            Keywords = [.. favourite?.Keywords ?? []]
        };
    }

    /// <summary>
    ///     Checks the draft and, if it is fine, copies it into <paramref name="target" />. Nothing is changed when it
    ///     is not.
    /// </summary>
    /// <param name="target">The favourite being edited (in the working list).</param>
    /// <param name="draft">What the user typed.</param>
    /// <param name="all">The working list, to keep names unique (case aside).</param>
    internal static FavouriteProblem TryAccept(Favourite target,
                                               FavouriteDraft draft,
                                               IEnumerable<Favourite> all)
    {
        string name = draft.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            return FavouriteProblem.NameBlank;
        }

        if ((all ?? []).Any(predicate: favourite => !ReferenceEquals(objA: favourite, objB: target) &&
                                                    string.Equals(a: favourite.FavouriteName, b: name,
                                                        comparisonType: StringComparison.OrdinalIgnoreCase)))
        {
            return FavouriteProblem.NameTaken;
        }

        // The stored altitude is invariant text; a user in a comma-decimal locale types "12,5". The "Above/Below Sea
        // Level" flips only when the number changed, so editing something else keeps what GeoSetter or the photo said.
        string altitude = "";
        string altitudeRef = target.GPSAltitudeRef;
        string altitudeText = draft.Altitude?.Trim() ?? "";
        if (altitudeText.Length > 0)
        {
            if (!AttributeValueFormatter.TryParseDouble(value: altitudeText, context: ValueFormatContext.Display,
                    result: out double altitudeValue) &&
                !AttributeValueFormatter.TryParseDouble(value: altitudeText, context: ValueFormatContext.RoundTrip,
                    result: out altitudeValue))
            {
                return FavouriteProblem.AltitudeInvalid;
            }

            altitude = AttributeValueFormatter.FormatDouble(value: altitudeValue,
                context: ValueFormatContext.RoundTrip);
            if (altitude != target.GPSAltitude)
            {
                altitudeRef = altitudeValue >= 0 ? "Above Sea Level" : "Below Sea Level";
            }
        }
        else
        {
            altitudeRef = "";
        }

        target.FavouriteName = name;
        target.Radius = Math.Max(val1: 0, val2: draft.Radius);
        target.AutoAssign = draft.AutoAssign;
        target.Snap = draft.AutoAssign && draft.Snap; // snapping only means something for auto-assigned photos
        target.GPSAltitude = altitude;
        target.GPSAltitudeRef = altitudeRef;
        target.TimeZoneId = draft.TimeZoneId?.Trim() ?? "";
        target.CountryCode = draft.CountryCode?.Trim() ?? "";
        target.Country = draft.Country?.Trim() ?? "";
        target.State = draft.State?.Trim() ?? "";
        target.City = draft.City?.Trim() ?? "";
        target.Sublocation = draft.Sublocation?.Trim() ?? "";
        target.Keywords = FavouriteKeywords.Split(stored: FavouriteKeywords.Join(keywords: draft.Keywords));
        return FavouriteProblem.None;
    }

    /// <summary>A copy under a free name ("Paris (2)").</summary>
    internal static Favourite Duplicate(Favourite source,
                                        IEnumerable<Favourite> all)
    {
        Favourite copy = source.Clone();
        copy.FavouriteName = FavouriteGrouping.UniqueName(baseName: source.FavouriteName,
            existingNames: (all ?? []).Select(selector: favourite => favourite.FavouriteName));
        return copy;
    }

    /// <summary>
    ///     A new favourite from a photo (its position, altitude and place names), named after its city or its file
    ///     (made unique). Null for a folder or a photo with no usable position.
    /// </summary>
    internal static Favourite FromPhoto(DirectoryElement directoryElement,
                                        IEnumerable<Favourite> all)
    {
        Favourite favourite = Favourites.FromDirectoryElement(directoryElement: directoryElement, favouriteName: "");
        if (favourite == null)
        {
            return null;
        }

        string suggestedName = string.IsNullOrWhiteSpace(value: favourite.City)
            ? Path.GetFileNameWithoutExtension(path: directoryElement.ItemNameWithoutPath)
            : favourite.City;
        favourite.FavouriteName = FavouriteGrouping.UniqueName(baseName: suggestedName,
            existingNames: (all ?? []).Select(selector: existing => existing.FavouriteName));
        return favourite;
    }

    /// <summary>
    ///     The favourite the Save button makes: the photo's position, altitude and place names under
    ///     <paramref name="name" />. Saving over an existing favourite refreshes those but keeps what a photo cannot
    ///     tell us: radius, auto-assign, snap, time zone and keywords. Null for a folder or a photo with no position.
    /// </summary>
    internal static Favourite SaveFromPhoto(DirectoryElement directoryElement,
                                            string name,
                                            Favourite existing)
    {
        Favourite favourite = Favourites.FromDirectoryElement(directoryElement: directoryElement, favouriteName: name?.Trim());
        if (favourite != null && existing != null)
        {
            favourite.Radius = existing.Radius;
            favourite.AutoAssign = existing.AutoAssign;
            favourite.Snap = existing.Snap;
            favourite.TimeZoneId = existing.TimeZoneId;
            favourite.Keywords = [.. existing.Keywords ?? []];
        }

        return favourite;
    }

    /// <summary>The position as the details panel shows it, in a fixed format ("47.5071; 19.0456").</summary>
    internal static string DescribePosition(Favourite favourite)
    {
        if (favourite == null)
        {
            return "";
        }

        return FavouriteMatcher.TryGetPosition(favourite: favourite, latitude: out double latitude,
            longitude: out double longitude)
            ? FormattableString.Invariant(formattable: $"{latitude:0.######}; {longitude:0.######}")
            : favourite.Coordinates ?? "";
    }

    /// <summary>
    ///     Stages a favourite's position and place names on a photo (the Load button), like any other edit: the user
    ///     reviews and saves. The altitude goes too when the favourite has one.
    /// </summary>
    /// <returns>False for a folder, or when the favourite has no usable position (nothing is staged then).</returns>
    internal static bool ApplyToElement(Favourite favourite,
                                        DirectoryElement directoryElement)
    {
        if (directoryElement is not { Type: DirectoryElement.ElementType.File } ||
            !FavouriteMatcher.TryGetPosition(favourite: favourite, latitude: out _, longitude: out _))
        {
            return false;
        }

        Stage(de: directoryElement, attribute: ElementAttribute.GPSLatitude, value: favourite.GPSLatitude);
        Stage(de: directoryElement, attribute: ElementAttribute.GPSLatitudeRef, value: favourite.GPSLatitudeRef);
        Stage(de: directoryElement, attribute: ElementAttribute.GPSLongitude, value: favourite.GPSLongitude);
        Stage(de: directoryElement, attribute: ElementAttribute.GPSLongitudeRef, value: favourite.GPSLongitudeRef);
        Stage(de: directoryElement, attribute: ElementAttribute.Coordinates, value: favourite.Coordinates);
        if (!string.IsNullOrWhiteSpace(value: favourite.GPSAltitude))
        {
            Stage(de: directoryElement, attribute: ElementAttribute.GPSAltitude, value: favourite.GPSAltitude);
            Stage(de: directoryElement, attribute: ElementAttribute.GPSAltitudeRef, value: favourite.GPSAltitudeRef);
        }

        // the place names always follow the favourite: a blank one clears a name left from somewhere else.
        Stage(de: directoryElement, attribute: ElementAttribute.CountryCode, value: favourite.CountryCode);
        Stage(de: directoryElement, attribute: ElementAttribute.Country, value: favourite.Country);
        Stage(de: directoryElement, attribute: ElementAttribute.State, value: favourite.State);
        Stage(de: directoryElement, attribute: ElementAttribute.City, value: favourite.City);
        Stage(de: directoryElement, attribute: ElementAttribute.Sublocation, value: favourite.Sublocation);
        return true;

        static void Stage(DirectoryElement de,
                          ElementAttribute attribute,
                          string value)
        {
            de.SetAttributeValueAnyType(attribute: attribute, value: value ?? "",
                version: DirectoryElement.AttributeVersion.Stage3ReadyToWrite, isMarkedForDeletion: false,
                context: ValueFormatContext.RoundTrip);
        }
    }

    /// <summary>
    ///     Replaces the live favourites with the working copy and saves them. If saving fails the live set is put back
    ///     as it was (the database write is a transaction, so it is unchanged too) and the exception is rethrown.
    /// </summary>
    /// <param name="live">The app's favourites.</param>
    /// <param name="working">What the dialog edited.</param>
    /// <param name="persist">Writes <paramref name="live" /> to the database.</param>
    internal static void Commit(HashSet<Favourite> live,
                                IEnumerable<Favourite> working,
                                Action persist)
    {
        List<Favourite> previous = [.. live];
        try
        {
            live.Clear();
            foreach (Favourite favourite in working)
            {
                _ = live.Add(item: favourite);
            }

            persist();
        }
        catch
        {
            live.Clear();
            foreach (Favourite favourite in previous)
            {
                _ = live.Add(item: favourite);
            }

            throw;
        }
    }
}
