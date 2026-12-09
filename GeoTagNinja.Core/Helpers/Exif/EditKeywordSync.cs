using GeoTagNinja.Helpers.Geo;
using GeoTagNinja.Model;
using System.Collections.Generic;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     Keeps the keyword list of an "edit file data" dialog in step with the location fields while the dialog is open,
///     so the swap of place-name keywords shows (and can be corrected) before anything is saved. UI-free.
/// </summary>
/// <remarks>
///     It works from the location the keywords were last matched to rather than from the file's original, so several edits
///     in a row, and keywords the user added or removed by hand in between, are all respected. The front end calls
///     <see cref="Sync" /> when a location field is left (not on every keystroke: a half-typed name must never be mistaken
///     for a keyword) and once more for every file on OK. Saving does it again for files that were not edited in the dialog
///     (see <c>WriteSaveToFile</c>).
/// </remarks>
internal sealed class EditKeywordSync
{
    /// <summary>The attributes whose change makes the keywords worth re-matching.</summary>
    internal static readonly IReadOnlySet<ElementAttribute> LocationAttributes = new HashSet<ElementAttribute>
    {
        ElementAttribute.Country, ElementAttribute.CountryCode, ElementAttribute.State, ElementAttribute.City,
        ElementAttribute.Sublocation, ElementAttribute.GPSLatitude, ElementAttribute.GPSLongitude
    };

    /// <summary>The location each file's keywords were last matched to.</summary>
    private readonly Dictionary<DirectoryElement, GeoKeywordLocation> _matchedTo = [];

    /// <summary>Forgets what was matched, for when the pending edits are saved or thrown away.</summary>
    internal void Forget()
    {
        _matchedTo.Clear();
    }

    /// <summary>
    ///     Swaps the place-name keywords of the file for ones that match its location as it stands now and stages them
    ///     as a pending edit. Does nothing when the user has turned the sync off or the location has not changed.
    /// </summary>
    /// <returns>True when the keywords were changed (the keyword list needs redrawing).</returns>
    internal bool Sync(DirectoryElement element)
    {
        if (element == null || !HelperVariables.UserSettingSyncGeoKeywords)
        {
            return false;
        }

        GeoKeywordLocation now = GeoKeywordSync.Snapshot(element: element, version: null);
        if (!_matchedTo.TryGetValue(key: element, value: out GeoKeywordLocation before))
        {
            before = GeoKeywordSync.Snapshot(element: element, version: DirectoryElement.AttributeVersion.Original);
        }

        if (before.Equals(other: now))
        {
            return false;
        }

        _matchedTo[key: element] = now;

        TagList current = GeoKeywordSync.CurrentKeywords(element: element);
        TagList updated = GeoKeywordSync.Apply(keywords: current, before: before, after: now);
        if (updated.Equals(other: current))
        {
            return false;
        }

        element.SetAttributeValue(attribute: ElementAttribute.IPTCKeywords, value: updated,
            version: DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue, isMarkedForDeletion: false);
        return true;
    }
}
