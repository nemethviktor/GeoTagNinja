using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>One value in the <see cref="CopyPool" />.</summary>
/// <param name="Value">
///     The value as the type the attribute has (string, int, double or DateTime), so pasting never renders it to text and
///     parses it back. Null means the source had it marked for removal.
/// </param>
/// <param name="Changed">True when the value was a queued edit of the source (not yet written to the file).</param>
internal sealed record CopiedValue(object Value,
                                   bool Changed);

/// <summary>
///     The main window's "Copy geo data" / "Paste geo data" (WinForms: the copy pool of <c>FrmMainApp</c> and the main-window
///     side of <c>FrmPasteWhat</c>). Copy takes the values of one file; paste puts the ticked ones onto other files'
///     write queue (Stage 3). The values are kept here rather than read from the source on paste because the user may open
///     another folder in between, which drops the source's element. UI-free.
/// </summary>
internal static class CopyPool
{
    private const DirectoryElement.AttributeVersion Queued = DirectoryElement.AttributeVersion.Stage3ReadyToWrite;
    private const DirectoryElement.AttributeVersion Original = DirectoryElement.AttributeVersion.Original;

    private static Dictionary<ElementAttribute, CopiedValue> _entries = [];

    /// <summary>The copied values.</summary>
    internal static IReadOnlyDictionary<ElementAttribute, CopiedValue> Entries => _entries;

    /// <summary>The element they were copied from (so pasting skips it when it is still among the selected files).</summary>
    internal static DirectoryElement Source { get; private set; }

    /// <summary>True when nothing has been copied.</summary>
    internal static bool IsEmpty => _entries.Count == 0;

    /// <summary>Forgets what was copied.</summary>
    internal static void Clear()
    {
        _entries = [];
        Source = null;
    }

    /// <summary>
    ///     Copies the values of <see cref="CopyPasteTags.TagsToCopy" /> from a file: the queued value where it has one
    ///     (marked as changed), else the one read from the file. A folder is not copied.
    /// </summary>
    /// <returns>False for a folder (the pool is left as it was).</returns>
    internal static bool CopyFrom(DirectoryElement source)
    {
        if (source == null || source.Type != DirectoryElement.ElementType.File)
        {
            return false;
        }

        Dictionary<ElementAttribute, CopiedValue> entries = [];
        foreach (ElementAttribute attribute in CopyPasteTags.TagsToCopy)
        {
            if (source.HasSpecificAttributeWithVersion(attribute: attribute, version: Queued))
            {
                entries[key: attribute] = new CopiedValue(
                    Value: source.IsMarkedForDeletion(attribute: attribute, version: Queued) ? null : ValueOf(source: source, attribute: attribute, version: Queued),
                    Changed: true);
            }
            else if (source.HasSpecificAttributeWithVersion(attribute: attribute, version: Original))
            {
                entries[key: attribute] = new CopiedValue(Value: ValueOf(source: source, attribute: attribute, version: Original), Changed: false);
            }
        }

        _entries = entries;
        Source = source;
        return true;
    }

    /// <summary>
    ///     The attributes worth ticking when the dialog opens: what the source had queued as an edit (the assumption being
    ///     that what was just changed is what is to be pasted), plus the position, which is nearly always the point.
    /// </summary>
    internal static HashSet<ElementAttribute> ItemsToTick()
    {
        HashSet<ElementAttribute> ticked = [];
        foreach (PasteItem item in EditPaste.AllItems)
        {
            bool inPool = _entries.TryGetValue(key: item.Attribute, value: out CopiedValue copied);
            if (inPool && (copied.Changed || item.Attribute is ElementAttribute.GPSLatitude or ElementAttribute.GPSLongitude))
            {
                _ = ticked.Add(item: item.Attribute);
            }
        }

        return ticked;
    }

    /// <summary>True when the copied file had a time shift for the date (so "Shift" can be pasted).</summary>
    internal static bool HasShift(EditDateRole role)
    {
        return ShiftAttributes(role: role).Any(predicate: attribute => _entries.ContainsKey(key: attribute));
    }

    /// <summary>
    ///     Puts the ticked items onto the write queue of each file (folders and the source file itself are skipped). An item
    ///     the pool has no value for is pasted as a removal of that tag, as in WinForms.
    /// </summary>
    /// <param name="attributes">The ticked items' attributes.</param>
    /// <param name="taken">Whether the Taken date goes as the date or as the time shift that gave it.</param>
    /// <param name="create">The same for the Create date.</param>
    /// <returns>The files that were changed.</returns>
    internal static IReadOnlyList<DirectoryElement> Paste(IEnumerable<DirectoryElement> targets,
                                                          IReadOnlyCollection<ElementAttribute> attributes,
                                                          PasteDateMode taken,
                                                          PasteDateMode create)
    {
        List<DirectoryElement> changed = [];
        foreach (DirectoryElement target in targets.Where(predicate: file => file != null && file.Type == DirectoryElement.ElementType.File && file != Source))
        {
            foreach (PasteItem item in EditPaste.AllItems.Where(predicate: item => attributes.Contains<ElementAttribute>(value: item.Attribute)))
            {
                switch (item.Attribute)
                {
                    case ElementAttribute.TakenDate:
                        PasteDate(target: target, role: EditDateRole.Taken, mode: taken);
                        break;
                    case ElementAttribute.CreateDate:
                        PasteDate(target: target, role: EditDateRole.Create, mode: create);
                        break;
                    default:
                        foreach (ElementAttribute attribute in new[] { item.Attribute }.Concat(second: item.Also))
                        {
                            PasteValue(target: target, attribute: attribute);
                        }

                        break;
                }
            }

            changed.Add(item: target);
        }

        return changed;
    }

    private static void PasteValue(DirectoryElement target,
                                   ElementAttribute attribute)
    {
        object value = _entries.TryGetValue(key: attribute, value: out CopiedValue copied) ? copied.Value : null;
        CopyPasteTags.ApplyCopiedValue(target: target, attribute: attribute, copiedValue: value, version: Queued);
    }

    /// <summary>
    ///     A date goes as the date itself, or as the date the copied shift gives: the target's own date plus the shift.
    ///     (A target with no date to shift is left alone: WinForms wrote "now" plus the shift there, and skipped the
    ///     Create date when the Taken date was shifted too.)
    /// </summary>
    private static void PasteDate(DirectoryElement target,
                                  EditDateRole role,
                                  PasteDateMode mode)
    {
        ElementAttribute dateAttribute = EditDates.DateAttribute(role: role);
        if (mode == PasteDateMode.Actual)
        {
            PasteValue(target: target, attribute: dateAttribute);
            return;
        }

        DateTime? start = EditDates.GetShiftBase(file: target, role: role);
        if (start == null)
        {
            return;
        }

        long seconds = 0;
        foreach ((ElementAttribute attribute, long unit) in ShiftAttributes(role: role).Zip(second: new long[] { 86400, 3600, 60, 1 }))
        {
            if (_entries.TryGetValue(key: attribute, value: out CopiedValue part) && part.Value is int amount)
            {
                seconds += amount * unit;
            }
        }

        CopyPasteTags.ApplyCopiedValue(target: target, attribute: dateAttribute, copiedValue: start.Value.AddSeconds(value: seconds), version: Queued);
    }

    /// <summary>Days, hours, minutes and seconds shift attributes of a date, in that order.</summary>
    private static ElementAttribute[] ShiftAttributes(EditDateRole role)
    {
        string prefix = role == EditDateRole.Taken ? "TakenDate" : "CreateDate";
        return new[] { "Days", "Hours", "Minutes", "Seconds" }
              .Select(selector: part => GetElementAttributesElementAttribute(attributeToFind: $"{prefix}{part}Shift")).ToArray();
    }

    private static object ValueOf(DirectoryElement source,
                                  ElementAttribute attribute,
                                  DirectoryElement.AttributeVersion version)
    {
        Type type = GetElementAttributesType(attributeToFind: attribute);
        return type == typeof(int)
            ? source.GetAttributeValue<int>(attribute: attribute, version: version)
            : type == typeof(double)
                ? source.GetAttributeValue<double>(attribute: attribute, version: version)
                : type == typeof(DateTime)
                    ? source.GetAttributeValue<DateTime>(attribute: attribute, version: version)
                    : source.GetAttributeValueAsString(attribute: attribute, version: version, context: ValueFormatContext.RoundTrip);
    }
}
