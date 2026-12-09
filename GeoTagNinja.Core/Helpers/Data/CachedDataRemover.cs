using GeoTagNinja.Model;
using System.Collections.Generic;
using System.Data;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Data;

/// <summary>
///     "Remove cached data" of the file list's right-click menu: forgets what this session has remembered about the
///     selected files' places (the web lookups kept for their coordinates, and the file's checksum).
/// </summary>
internal static class CachedDataRemover
{
    /// <summary>Removes the cached data of the files (folders are skipped).</summary>
    /// <returns>True when a lookup row was actually removed. (WinForms said "removed" whenever the table had any rows.)</returns>
    internal static bool Remove(IEnumerable<DirectoryElement> files)
    {
        bool removed = false;
        foreach (DirectoryElement file in files)
        {
            if (file.Type != DirectoryElement.ElementType.File)
            {
                continue;
            }

            try
            {
                string lat = file.GetAttributeValueAsString(attribute: ElementAttribute.GPSLatitude);
                string lng = file.GetAttributeValueAsString(attribute: ElementAttribute.GPSLongitude);
                DataTable session = HelperVariables.DTToponomySessionData;
                if (session != null && lat != null && lng != null)
                {
                    for (int i = session.Rows.Count - 1; i >= 0; i--)
                    {
                        DataRow row = session.Rows[index: i];
                        if (row[columnName: "lat"].ToString() == lat && row[columnName: "lng"].ToString() == lng)
                        {
                            row.Delete();
                            removed = true;
                        }
                    }

                    session.AcceptChanges();
                }

                _ = HelperVariables.FileChecksumDictionary.TryRemove(key: file.FileNameWithPath, value: out _);
            }
            catch
            {
                // a file whose values can't be read has nothing cached worth removing
            }
        }

        return removed;
    }
}
