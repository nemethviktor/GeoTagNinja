using System.Collections.Generic;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>How a field of the edit dialog is entered.</summary>
internal enum EditFieldKind
{
    /// <summary>One line of text.</summary>
    Text,

    /// <summary>Several lines of text.</summary>
    MultiLine,

    /// <summary>A number (typed in invariant form, with a range).</summary>
    Number,

    /// <summary>A date and time in the user's culture.</summary>
    DateTime,

    /// <summary>A list of items separated by commas (keywords, categories).</summary>
    List,

    /// <summary>A drop-down list the user may also type into (country, country code).</summary>
    Choice,

    /// <summary>The time zone offset: a drop-down of zones, a "use DST" tick and the read-only offset it gives.</summary>
    Offset
}

/// <summary>One field of the edit dialog: the attribute it edits and how.</summary>
/// <param name="Attribute">The model attribute.</param>
/// <param name="Kind">How the value is entered.</param>
/// <param name="Min">Lowest accepted number, for <see cref="EditFieldKind.Number" />.</param>
/// <param name="Max">Highest accepted number, for <see cref="EditFieldKind.Number" />.</param>
/// <param name="Decimals">Decimal places the number box shows, for <see cref="EditFieldKind.Number" />.</param>
internal sealed record EditFieldDefinition(ElementAttribute Attribute,
                                           EditFieldKind Kind = EditFieldKind.Text,
                                           double? Min = null,
                                           double? Max = null,
                                           int Decimals = 0);

/// <summary>A tab of the edit dialog.</summary>
/// <param name="Name">The WinForms tab-page name, which doubles as the key of its localised caption.</param>
/// <param name="Fields">The fields on the tab, in order.</param>
internal sealed record EditTabDefinition(string Name,
                                         IReadOnlyList<EditFieldDefinition> Fields);

/// <summary>
///     What the edit dialog contains, as data: which tabs, which fields, how each is entered. A front end builds its
///     controls from this table, so adding a field is one line here instead of hand-wired controls and handlers.
/// </summary>
internal static class EditFormLayout
{
    /// <summary>The tabs of the dialog, in order.</summary>
    internal static readonly IReadOnlyList<EditTabDefinition> Tabs =
    [
        new(Name: "tpg_Location",
        [
            new(ElementAttribute.Country, EditFieldKind.Choice), new(ElementAttribute.CountryCode, EditFieldKind.Choice), new(ElementAttribute.State),
            new(ElementAttribute.City), new(ElementAttribute.Sublocation),
            new(ElementAttribute.GPSLatitude, EditFieldKind.Number, Min: -90, Max: 90, Decimals: 6),
            new(ElementAttribute.GPSLongitude, EditFieldKind.Number, Min: -180, Max: 180, Decimals: 6),
            new(ElementAttribute.GPSAltitude, EditFieldKind.Number, Min: -65536, Max: 65536, Decimals: 2),
            new(ElementAttribute.GPSImgDirection, EditFieldKind.Number, Min: 0, Max: 359.99, Decimals: 2),
            new(ElementAttribute.GPSDestLatitude, EditFieldKind.Number, Min: -90, Max: 90, Decimals: 6),
            new(ElementAttribute.GPSDestLongitude, EditFieldKind.Number, Min: -180, Max: 180, Decimals: 6),
            new(ElementAttribute.OffsetTime, EditFieldKind.Offset)
        ]),
        new(Name: "tpg_DateTime",
        [
            new(ElementAttribute.TakenDate, EditFieldKind.DateTime),
            new(ElementAttribute.CreateDate, EditFieldKind.DateTime)
        ]),
        new(Name: "tpg_Keywords",
        [
            new(ElementAttribute.Category), new(ElementAttribute.SupplementalCategories, EditFieldKind.List),
            new(ElementAttribute.IPTCKeywords, EditFieldKind.List)
        ]),
        new(Name: "tpg_SourceDescription",
        [
            new(ElementAttribute.Artist), new(ElementAttribute.CaptionWriter), new(ElementAttribute.Source),
            new(ElementAttribute.Credit), new(ElementAttribute.SourceURL), new(ElementAttribute.ObjectName),
            new(ElementAttribute.Headline), new(ElementAttribute.Copyright, EditFieldKind.MultiLine),
            new(ElementAttribute.Caption, EditFieldKind.MultiLine), new(ElementAttribute.SpecialInstructions, EditFieldKind.MultiLine)
        ]),
        new(Name: "tpg_Contact",
        [
            new(ElementAttribute.Byline), new(ElementAttribute.BylineTitle),
            new(ElementAttribute.CreatorAddress, EditFieldKind.MultiLine), new(ElementAttribute.CreatorCity),
            new(ElementAttribute.CreatorPostalCode), new(ElementAttribute.CreatorRegion), new(ElementAttribute.CreatorCountry),
            new(ElementAttribute.CreatorPhone), new(ElementAttribute.CreatorEmail), new(ElementAttribute.CreatorURL)
        ])
    ];
}
