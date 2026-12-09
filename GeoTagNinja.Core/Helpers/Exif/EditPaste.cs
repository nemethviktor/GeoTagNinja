using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>One checkbox of the "Paste What" dialog: an attribute (plus the ones that only make sense with it).</summary>
/// <param name="Attribute">What the checkbox is named for.</param>
/// <param name="Also">Attributes pasted along with it (a position's N/S/E/W reference, a country's code).</param>
internal sealed record PasteItem(ElementAttribute Attribute,
                                 params ElementAttribute[] Also);

/// <summary>A group of checkboxes of the "Paste What" dialog.</summary>
/// <param name="Key">The group box's caption key in the language files.</param>
/// <param name="English">Caption for a language without one.</param>
/// <param name="Items">The checkboxes.</param>
internal sealed record PasteGroup(string Key,
                                  string English,
                                  IReadOnlyList<PasteItem> Items);

/// <summary>How a date is pasted: the date itself, or the time shift that gave it.</summary>
internal enum PasteDateMode
{
    Actual,
    Shift
}

/// <summary>
///     "Paste What" of the edit dialog: copies chosen values of the file being shown to the other files being edited.
///     UI-free. The pasted values are ordinary pending edits, like anything typed by hand.
/// </summary>
internal static class EditPaste
{
    private const DirectoryElement.AttributeVersion Pending = DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue;

    /// <summary>What the dialog offers, in its order.</summary>
    internal static readonly IReadOnlyList<PasteGroup> Groups =
    [
        new(Key: "gbx_LocationData", English: "Location data",
        [
            new PasteItem(ElementAttribute.Country, ElementAttribute.CountryCode), new PasteItem(ElementAttribute.State),
            new PasteItem(ElementAttribute.City), new PasteItem(ElementAttribute.Sublocation)
        ]),
        new(Key: "gbx_GPSData", English: "GPS data",
        [
            new PasteItem(ElementAttribute.GPSLatitude, ElementAttribute.GPSLatitudeRef),
            new PasteItem(ElementAttribute.GPSLongitude, ElementAttribute.GPSLongitudeRef),
            new PasteItem(ElementAttribute.GPSAltitude, ElementAttribute.GPSAltitudeRef),
            new PasteItem(ElementAttribute.GPSImgDirection, ElementAttribute.GPSImgDirectionRef),
            new PasteItem(ElementAttribute.GPSDestLatitude, ElementAttribute.GPSDestLatitudeRef),
            new PasteItem(ElementAttribute.GPSDestLongitude, ElementAttribute.GPSDestLongitudeRef),
            new PasteItem(ElementAttribute.GPSSpeed, ElementAttribute.GPSSpeedRef)
        ]),
        new(Key: "gbx_Dates", English: "Dates",
        [
            new PasteItem(ElementAttribute.TakenDate), new PasteItem(ElementAttribute.CreateDate), new PasteItem(ElementAttribute.OffsetTime)
        ])
    ];

    /// <summary>Every item of every group.</summary>
    internal static IEnumerable<PasteItem> AllItems => Groups.SelectMany(selector: group => group.Items);

    private static ElementAttribute[] ShiftAttributes(EditDateRole role)
    {
        string prefix = role == EditDateRole.Taken ? "TakenDate" : "CreateDate";
        return new[] { "Days", "Hours", "Minutes", "Seconds" }
              .Select(selector: part => GetElementAttributesElementAttribute(attributeToFind: $"{prefix}{part}Shift")).ToArray();
    }

    /// <summary>
    ///     The items worth ticking when the dialog opens: the ones the file has an edit for in this session (the
    ///     assumption being that what has just been changed is what is to be pasted).
    /// </summary>
    internal static HashSet<ElementAttribute> EditedItems(DirectoryElement source)
    {
        return AllItems.Select(selector: item => item.Attribute)
                       .Where(predicate: attribute => source.HasSpecificAttributeWithVersion(attribute: attribute, version: Pending))
                       .ToHashSet();
    }

    /// <summary>True when the file has a time shift staged for the date (so "Shift" can be pasted).</summary>
    internal static bool HasShift(DirectoryElement source,
                                  EditDateRole role)
    {
        return ShiftAttributes(role: role).Any(predicate: attribute => source.HasSpecificAttributeWithVersion(attribute: attribute, version: Pending));
    }

    /// <summary>
    ///     Pastes the ticked items of <paramref name="source" /> onto each target (never onto the source itself).
    /// </summary>
    /// <param name="attributes">The ticked items' attributes.</param>
    /// <param name="taken">Whether the Taken date is pasted as the date or as its shift.</param>
    /// <param name="create">The same for the Create date.</param>
    internal static void Apply(DirectoryElement source,
                               IEnumerable<DirectoryElement> targets,
                               IReadOnlyCollection<ElementAttribute> attributes,
                               PasteDateMode taken,
                               PasteDateMode create)
    {
        foreach (DirectoryElement target in targets.Where(predicate: file => file != source))
        {
            foreach (PasteItem item in AllItems.Where(predicate: item => attributes.Contains<ElementAttribute>(value: item.Attribute)))
            {
                switch (item.Attribute)
                {
                    case ElementAttribute.TakenDate:
                        PasteDate(source: source, target: target, role: EditDateRole.Taken, mode: taken);
                        break;
                    case ElementAttribute.CreateDate:
                        PasteDate(source: source, target: target, role: EditDateRole.Create, mode: create);
                        break;
                    default:
                        foreach (ElementAttribute attribute in new[] { item.Attribute }.Concat(second: item.Also))
                        {
                            PasteValue(source: source, target: target, attribute: attribute);
                        }

                        break;
                }
            }
        }
    }

    private static void PasteDate(DirectoryElement source,
                                  DirectoryElement target,
                                  EditDateRole role,
                                  PasteDateMode mode)
    {
        if (mode == PasteDateMode.Shift)
        {
            _ = EditDates.SetShift(file: target, role: role, shift: EditDates.GetShift(file: source, role: role));
            return;
        }

        DateTime? date = EditDates.GetDate(file: source, role: role);
        if (date != null)
        {
            _ = EditDates.SetDate(file: target, role: role, value: date.Value);
        }
    }

    /// <summary>
    ///     Hands the source's newest value of an attribute (pending, else queued, else its own) to the target as a typed
    ///     value, so nothing is rendered to text and parsed back. An attribute the source has nothing for is skipped.
    /// </summary>
    private static void PasteValue(DirectoryElement source,
                                   DirectoryElement target,
                                   ElementAttribute attribute)
    {
        DirectoryElement.AttributeVersion? version = EditSession.ShownVersion(file: source, attribute: attribute);
        if (version == null)
        {
            return;
        }

        Type type = GetElementAttributesType(attributeToFind: attribute);
        object value = type == typeof(string)
            ? source.GetAttributeValueAsString(attribute: attribute, version: version, context: ValueFormatContext.RoundTrip)
            : type == typeof(int)
                ? source.GetAttributeValue<int>(attribute: attribute, version: version)
                : type == typeof(double)
                    ? source.GetAttributeValue<double>(attribute: attribute, version: version)
                    : type == typeof(DateTime)
                        ? source.GetAttributeValue<DateTime>(attribute: attribute, version: version)
                        : null;
        CopyPasteTags.ApplyCopiedValue(target: target, attribute: attribute, copiedValue: value, version: Pending);
    }
}
