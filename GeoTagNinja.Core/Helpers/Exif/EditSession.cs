using GeoTagNinja.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>
///     The state behind an "edit file data" dialog: the files being edited, what each field currently shows, and the
///     edits made so far. UI-free, so any front end can drive it with plain text.
/// </summary>
/// <remarks>
///     Edits are staged on the file as <see cref="DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue" />
///     values while the dialog is open (so they survive moving between files), and <see cref="Commit" /> moves them to
///     <see cref="DirectoryElement.AttributeVersion.Stage3ReadyToWrite" />, the write queue. <see cref="Cancel" /> drops
///     them. What a field shows is the newest of Stage1, Stage3 and the original value, in that order.
/// </remarks>
internal sealed class EditSession
{
    private const DirectoryElement.AttributeVersion Pending = DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue;
    private const DirectoryElement.AttributeVersion Queued = DirectoryElement.AttributeVersion.Stage3ReadyToWrite;

    /// <summary>The versions a field can show, newest first. Not the model's own order: a pending edit wins over a queued one.</summary>
    private static readonly DirectoryElement.AttributeVersion[] ShownOrder =
    [
        Pending, Queued, DirectoryElement.AttributeVersion.Original
    ];

    /// <summary>Starts a session on these files, discarding any half-finished edits an earlier dialog left on them.</summary>
    internal EditSession(IEnumerable<DirectoryElement> files)
    {
        Files = files.ToList();
        foreach (DirectoryElement file in Files)
        {
            DropPending(file: file);
        }
    }

    /// <summary>The files this session edits, in the order given.</summary>
    internal IReadOnlyList<DirectoryElement> Files { get; }

    /// <summary>The version a field shows for this file (Stage1, else Stage3, else Original), or null when there is none.</summary>
    internal static DirectoryElement.AttributeVersion? ShownVersion(DirectoryElement file,
                                                                    ElementAttribute attribute)
    {
        foreach (DirectoryElement.AttributeVersion version in ShownOrder)
        {
            if (file.HasSpecificAttributeWithVersion(attribute: attribute, version: version))
            {
                return file.IsMarkedForDeletion(attribute: attribute, version: version) ? null : version;
            }
        }

        return null;
    }

    /// <summary>
    ///     What a field shows for this file, as text the user can read and type back (their culture for dates, invariant
    ///     for numbers). Nothing, or a value that stands for "nothing" ("-", 0 date), shows as empty.
    /// </summary>
    internal static string GetText(DirectoryElement file,
                                   ElementAttribute attribute)
    {
        DirectoryElement.AttributeVersion? version = ShownVersion(file: file, attribute: attribute);
        if (version == null)
        {
            return string.Empty;
        }

        Type type = GetElementAttributesType(attributeToFind: attribute);
        if (type == typeof(DateTime) &&
            file.GetAttributeValue<DateTime>(attribute: attribute, version: version) == NullEquivalents.DateTime)
        {
            return string.Empty;
        }

        string text = file.GetAttributeValueAsString(attribute: attribute, version: version, notFoundValue: string.Empty,
            context: ValueFormatContext.Display) ?? string.Empty;
        return text == NullEquivalents.StringGeneric ? string.Empty : text;
    }

    /// <summary>True when the field's shown value is an edit (pending or queued) rather than what the file had.</summary>
    internal static bool IsEdited(DirectoryElement file,
                                  ElementAttribute attribute)
    {
        DirectoryElement.AttributeVersion? version = ShownVersion(file: file, attribute: attribute);
        return version != null && version != DirectoryElement.AttributeVersion.Original;
    }

    /// <summary>
    ///     Whether this text would be accepted for the attribute: any text for a string, a number (within the range, when
    ///     one is given) or a date in the user's culture otherwise; empty is always accepted (it clears the field).
    /// </summary>
    internal static bool IsAcceptable(ElementAttribute attribute,
                                      string text,
                                      double? min = null,
                                      double? max = null)
    {
        if (string.IsNullOrWhiteSpace(value: text))
        {
            return true;
        }

        Type type = GetElementAttributesType(attributeToFind: attribute);
        if (type == typeof(string))
        {
            return true;
        }

        if (!AttributeValueFormatter.TryParse(value: text, targetType: type, context: ValueFormatContext.Display, result: out IConvertible parsed) ||
            parsed == null)
        {
            return false;
        }

        if (type == typeof(double) || type == typeof(int))
        {
            double number = Convert.ToDouble(value: parsed, provider: System.Globalization.CultureInfo.InvariantCulture);
            return (min == null || number >= min) && (max == null || number <= max);
        }

        return true;
    }

    /// <summary>
    ///     Stages the text a user typed for a field of this file, unless it is what the field already shows.
    ///     Empty clears the value. The caller checks <see cref="IsAcceptable" /> first.
    /// </summary>
    /// <returns>True when something was staged.</returns>
    internal bool SetText(DirectoryElement file,
                          ElementAttribute attribute,
                          string text)
    {
        if (text == GetText(file: file, attribute: attribute))
        {
            return false;
        }

        // A cleared number box must remove the tag. Staged as an ordinary blank it would become the number 0 (the blank value
        // of the type) and be written as 0, so it is marked for deletion instead, as the string fields are with "-".
        Type type = GetElementAttributesType(attributeToFind: attribute);
        bool clearsNumber = string.IsNullOrWhiteSpace(value: text) && (type == typeof(double) || type == typeof(int));
        file.SetAttributeValueAnyType(attribute: attribute, value: text ?? string.Empty, version: Pending, isMarkedForDeletion: clearsNumber);
        return true;
    }

    /// <summary>True when the file has edits in this session that OK would queue for writing.</summary>
    internal static bool HasPendingEdits(DirectoryElement file)
    {
        return file.HasDirtyAttributes(whichAttributeVersion: Pending);
    }

    /// <summary>
    ///     OK: moves every pending edit of the files to the write queue (Stage 3) and clears the staging. A changed
    ///     latitude or longitude also refreshes the combined Coordinates value, which the list shows.
    /// </summary>
    /// <returns>The files that had edits (their list rows need redrawing).</returns>
    internal IReadOnlyList<DirectoryElement> Commit()
    {
        List<DirectoryElement> changed = [];
        foreach (DirectoryElement file in Files)
        {
            if (!HasPendingEdits(file: file))
            {
                DropPending(file: file);
                continue;
            }

            bool positionEdited = file.HasSpecificAttributeWithVersion(attribute: ElementAttribute.GPSLatitude, version: Pending) ||
                                  file.HasSpecificAttributeWithVersion(attribute: ElementAttribute.GPSLongitude, version: Pending);

            foreach (ElementAttribute attribute in Enum.GetValues(enumType: typeof(ElementAttribute)))
            {
                if (!file.HasSpecificAttributeWithVersion(attribute: attribute, version: Pending))
                {
                    continue;
                }

                file.SetAttributeValueAnyType(
                    attribute: attribute,
                    value: file.GetAttributeValueAsString(attribute: attribute, version: Pending, context: ValueFormatContext.RoundTrip),
                    version: Queued,
                    isMarkedForDeletion: file.IsMarkedForDeletion(attribute: attribute, version: Pending),
                    context: ValueFormatContext.RoundTrip);
            }

            if (positionEdited)
            {
                string lat = GetText(file: file, attribute: ElementAttribute.GPSLatitude);
                string lng = GetText(file: file, attribute: ElementAttribute.GPSLongitude);
                file.SetAttributeValueAnyType(attribute: ElementAttribute.Coordinates,
                    value: lat.Length == 0 && lng.Length == 0 ? string.Empty : $"{lat};{lng}",
                    version: Queued, isMarkedForDeletion: false);
            }

            DropPending(file: file);
            changed.Add(item: file);
        }

        return changed;
    }

    /// <summary>
    ///     Remembers what was entered into the free-text fields of the files about to be committed, so the field's
    ///     drop-down and "Most Recently Used Items" menu can offer it again. Call it before <see cref="Commit" />.
    ///     A list's items go in one by one; a multi-line text is kept whole.
    /// </summary>
    internal void RememberHistory(IEnumerable<ElementAttribute> attributes)
    {
        ElementAttribute[] fields = attributes.ToArray();
        foreach (DirectoryElement file in Files)
        {
            foreach (ElementAttribute attribute in fields)
            {
                if (!file.HasSpecificAttributeWithVersion(attribute: attribute, version: Pending) ||
                    file.IsMarkedForDeletion(attribute: attribute, version: Pending))
                {
                    continue;
                }

                string text = file.GetAttributeValueAsString(attribute: attribute, version: Pending, notFoundValue: string.Empty,
                    context: ValueFormatContext.Display);
                IEnumerable<string> values = GetElementAttributesType(attributeToFind: attribute) == typeof(TagList)
                    ? TagList.Parse(text: text)
                    : [text];
                Data.FieldHistory.Remember(attributeName: GetElementAttributesName(attributeToFind: attribute), values: values);
            }
        }
    }

    /// <summary>Cancel: throws away every pending edit of the session's files.</summary>
    internal void Cancel()
    {
        foreach (DirectoryElement file in Files)
        {
            DropPending(file: file);
        }
    }

    /// <summary>Removes the staging versions (Stage 1 and the old Stage 2) of every attribute of a file.</summary>
    private static void DropPending(DirectoryElement file)
    {
        foreach (ElementAttribute attribute in Enum.GetValues(enumType: typeof(ElementAttribute)))
        {
            file.RemoveAttributeValue(attribute: attribute, version: Pending);
            file.RemoveAttributeValue(attribute: attribute, version: DirectoryElement.AttributeVersion.Stage2EditFormReadyToSaveAndMoveToWriteQueue);
        }
    }
}
