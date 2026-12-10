using GeoTagNinja.Model;
using System;
using static GeoTagNinja.Model.SourcesAndAttributes;

namespace GeoTagNinja.Helpers.Exif;

/// <summary>Which of a file's two dates the edit dialog's date/time tab is dealing with.</summary>
internal enum EditDateRole
{
    /// <summary>The date the photo was taken (<see cref="ElementAttribute.TakenDate" />).</summary>
    Taken,

    /// <summary>The date the file was created (<see cref="ElementAttribute.CreateDate" />).</summary>
    Create
}

/// <summary>A time shift in days, hours, minutes and seconds (each may be negative), as the dialog's four number boxes hold it.</summary>
internal readonly record struct EditDateShift(int Days,
                                              int Hours,
                                              int Minutes,
                                              int Seconds)
{
    /// <summary>The largest shift each box accepts (the WinForms limits): days 30, hours 23, minutes 59, seconds 59.</summary>
    internal static readonly EditDateShift Limits = new(Days: 30, Hours: 23, Minutes: 59, Seconds: 59);

    /// <summary>The whole shift in seconds.</summary>
    internal long TotalSeconds => Seconds + (Minutes * 60L) + (Hours * 3600L) + (Days * 86400L);

    /// <summary>True when there is no shift at all.</summary>
    internal bool IsZero => TotalSeconds == 0;
}

/// <summary>
///     The rules behind the date/time tab of the edit dialog, UI-free: reading a file's dates, staging a date, and the
///     "time shift" mode, where the date is the file's original date plus a number of days, hours, minutes and seconds.
///     Like <see cref="EditSession" />, edits are staged as pending (Stage 1) values; the shift boxes are staged too, so
///     they come back when the user returns to the file while the dialog is open.
/// </summary>
internal static class EditDates
{
    private const DirectoryElement.AttributeVersion Pending = DirectoryElement.AttributeVersion.Stage1EditFormIntraTabTransferQueue;
    private const DirectoryElement.AttributeVersion Queued = DirectoryElement.AttributeVersion.Stage3ReadyToWrite;
    private const DirectoryElement.AttributeVersion Original = DirectoryElement.AttributeVersion.Original;

    /// <summary>The attribute holding the date itself.</summary>
    internal static ElementAttribute DateAttribute(EditDateRole role)
    {
        return role == EditDateRole.Taken ? ElementAttribute.TakenDate : ElementAttribute.CreateDate;
    }

    /// <summary>The date the dialog shows for this file (pending, else queued, else the file's own), or null when it has none.</summary>
    internal static DateTime? GetDate(DirectoryElement file,
                                      EditDateRole role)
    {
        DirectoryElement.AttributeVersion? version = EditSession.ShownVersion(file: file, attribute: DateAttribute(role: role));
        return version == null ? null : ValueAt(file: file, role: role, version: version.Value);
    }

    /// <summary>
    ///     The date a time shift counts from: the file's own date, or (for a date that was inserted and already queued,
    ///     so the file has none of its own) the queued one. Null when there is neither, and a shift is not possible.
    /// </summary>
    internal static DateTime? GetShiftBase(DirectoryElement file,
                                           EditDateRole role)
    {
        return ValueAt(file: file, role: role, version: Original) ?? ValueAt(file: file, role: role, version: Queued);
    }

    /// <summary>The shift staged on this file in this dialog session (zero when none).</summary>
    internal static EditDateShift GetShift(DirectoryElement file,
                                           EditDateRole role)
    {
        return new EditDateShift(
            Days: ShiftValue(file: file, attribute: ShiftAttribute(role: role, part: "Days")),
            Hours: ShiftValue(file: file, attribute: ShiftAttribute(role: role, part: "Hours")),
            Minutes: ShiftValue(file: file, attribute: ShiftAttribute(role: role, part: "Minutes")),
            Seconds: ShiftValue(file: file, attribute: ShiftAttribute(role: role, part: "Seconds")));
    }

    /// <summary>
    ///     Stages a date typed or picked by the user, unless it is what the file already shows.
    /// </summary>
    /// <returns>True when something was staged.</returns>
    internal static bool SetDate(DirectoryElement file,
                                 EditDateRole role,
                                 DateTime value)
    {
        value = new DateTime(year: value.Year, month: value.Month, day: value.Day, hour: value.Hour, minute: value.Minute, second: value.Second);
        if (GetDate(file: file, role: role) == value)
        {
            return false;
        }

        file.SetAttributeValueAnyType(attribute: DateAttribute(role: role),
            value: AttributeValueFormatter.FormatDateTime(value: value, context: ValueFormatContext.RoundTrip),
            version: Pending, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
        return true;
    }

    /// <summary>
    ///     Stages a time shift: the four numbers (so they can be shown again) and the date they give, which is the shift
    ///     base plus the shift. Does nothing when the file has no base date.
    /// </summary>
    /// <returns>The date the shift gives, or null when the file has no base date to shift.</returns>
    internal static DateTime? SetShift(DirectoryElement file,
                                       EditDateRole role,
                                       EditDateShift shift)
    {
        DateTime? start = GetShiftBase(file: file, role: role);
        if (start == null)
        {
            return null;
        }

        StageShiftPart(file: file, role: role, part: "Days", value: shift.Days);
        StageShiftPart(file: file, role: role, part: "Hours", value: shift.Hours);
        StageShiftPart(file: file, role: role, part: "Minutes", value: shift.Minutes);
        StageShiftPart(file: file, role: role, part: "Seconds", value: shift.Seconds);

        DateTime result = start.Value.AddSeconds(value: shift.TotalSeconds);
        _ = SetDate(file: file, role: role, value: result);
        return result;
    }

    /// <summary>
    ///     "Insert": gives a file that has no date one, so the date can then be edited. Starts from the given date (the
    ///     other date of the file, say) or from now.
    /// </summary>
    /// <returns>The date that was staged.</returns>
    internal static DateTime Insert(DirectoryElement file,
                                    EditDateRole role,
                                    DateTime? startFrom = null)
    {
        DateTime value = startFrom ?? DateTime.Now;
        _ = SetDate(file: file, role: role, value: value);
        return GetDate(file: file, role: role) ?? value;
    }

    private static DateTime? ValueAt(DirectoryElement file,
                                     EditDateRole role,
                                     DirectoryElement.AttributeVersion version)
    {
        ElementAttribute attribute = DateAttribute(role: role);
        if (!file.HasSpecificAttributeWithVersion(attribute: attribute, version: version) ||
            file.IsMarkedForDeletion(attribute: attribute, version: version))
        {
            return null;
        }

        DateTime? value = file.GetAttributeValue<DateTime>(attribute: attribute, version: version);
        return value == null || value == NullEquivalents.DateTime ? null : value;
    }

    private static ElementAttribute ShiftAttribute(EditDateRole role,
                                                   string part)
    {
        return Enum.Parse<ElementAttribute>(value: $"{(role == EditDateRole.Taken ? "TakenDate" : "CreateDate")}{part}Shift");
    }

    private static int ShiftValue(DirectoryElement file,
                                  ElementAttribute attribute)
    {
        // Pending (this dialog session), else Queued (committed by an earlier OK), as the WinForms dialog does, so a shift
        // that was already applied is still there to be adjusted rather than replaced by a fixed date.
        foreach (DirectoryElement.AttributeVersion version in new[] { Pending, Queued })
        {
            if (file.HasSpecificAttributeWithVersion(attribute: attribute, version: version))
            {
                return file.GetAttributeValue<int>(attribute: attribute, version: version, notFoundValue: 0) ?? 0;
            }
        }

        return 0;
    }

    private static void StageShiftPart(DirectoryElement file,
                                       EditDateRole role,
                                       string part,
                                       int value)
    {
        file.SetAttributeValueAnyType(attribute: ShiftAttribute(role: role, part: part),
            value: value.ToString(provider: System.Globalization.CultureInfo.InvariantCulture),
            version: Pending, isMarkedForDeletion: false, context: ValueFormatContext.RoundTrip);
    }
}
