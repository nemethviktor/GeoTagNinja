using GeoTagNinja.Helpers.Localisation;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Helpers.FileSystem;

/// <summary>
///     What each drop-down of the Batch Rename dialog offers, and in which order: shared by every front end. The caption
///     of a choice is <c>lbl_BatchRename_&lt;prefix&gt;_&lt;enum name&gt;</c> in <c>Strings.resx</c> (checked by
///     <c>BatchRenameTextTests</c>).
/// </summary>
internal static class BatchRenameChoices
{
    /// <summary>The kinds of piece, in the order the drop-down lists them.</summary>
    internal static readonly BatchRenameKind[] KindOrder =
    [
        BatchRenameKind.Text, BatchRenameKind.NewExtension, BatchRenameKind.CurrentFilename, BatchRenameKind.PreservedFilename,
        BatchRenameKind.SequenceNumber, BatchRenameKind.SequenceLetter, BatchRenameKind.DateTime, BatchRenameKind.Metadata,
        BatchRenameKind.FolderName, BatchRenameKind.StringSubstitution
    ];

    /// <summary>The ways to case a piece.</summary>
    internal static readonly BatchRenameCase[] CaseOrder = [BatchRenameCase.Original, BatchRenameCase.Lower, BatchRenameCase.Upper];

    /// <summary>The parts of a file name a piece can show.</summary>
    internal static readonly BatchRenameFilePart[] PartOrder =
    [
        BatchRenameFilePart.NameAndExtension, BatchRenameFilePart.Name, BatchRenameFilePart.Extension, BatchRenameFilePart.NumberSuffix
    ];

    /// <summary>The dates on offer, in the order the drop-down lists them.</summary>
    internal static readonly BatchRenameDateSource[] DateSourceOrder =
    [
        BatchRenameDateSource.DateTaken, BatchRenameDateSource.DateCreated, BatchRenameDateSource.FileModified,
        BatchRenameDateSource.FileCreated, BatchRenameDateSource.Today, BatchRenameDateSource.Yesterday
    ];

    /// <summary>What a find-and-replace can search in.</summary>
    internal static readonly BatchRenameSubstituteSource[] SubstituteSourceOrder =
        [BatchRenameSubstituteSource.OriginalFilename, BatchRenameSubstituteSource.PreservedFilename];

    /// <summary>The most digits a sequence number can be padded to in the drop-down.</summary>
    internal const int MaxDigitsOffered = 6;

    /// <summary>The biggest number a sequence can start at.</summary>
    internal const int MaxSequenceStart = 999999;

    /// <summary>The date formats the editable box suggests (Adobe Bridge's tokens).</summary>
    internal static readonly string[] DateFormats =
    [
        "YYYYMMDD", "YYYY-MM-DD", "YYMMDD", "MMDDYYYY", "DDMMYYYY", "YYYY", "MM", "DD",
        "hhmmss", "hh-mm-ss", "YYYYMMDD_hhmmss", "YYYY-MM-DD_hh-mm-ss"
    ];

    /// <summary>The captions of <paramref name="values" />, in order.</summary>
    internal static string[] Captions<TEnum>(string prefix,
                                             IEnumerable<TEnum> values)
    {
        return values.Select(selector: value => BatchRenameText.Get(key: $"{prefix}_{value}")).ToArray();
    }

    /// <summary>The captions of 1 to <see cref="MaxDigitsOffered" /> digits.</summary>
    internal static string[] DigitCaptions()
    {
        return Enumerable.Range(start: 1, count: MaxDigitsOffered).Select(selector: n => BatchRenameText.Get(key: $"lbl_BatchRename_Digits_{n}")).ToArray();
    }

    /// <summary>A piece of the kind <paramref name="kind" /> with the defaults the dialog starts it with.</summary>
    /// <param name="kind">The kind of piece.</param>
    /// <param name="firstFieldKey">The attribute a new Metadata piece starts on (empty if there is none).</param>
    internal static BatchRenameComponent NewComponent(BatchRenameKind kind,
                                                      string firstFieldKey)
    {
        return kind switch
        {
            BatchRenameKind.DateTime => new BatchRenameComponent { Kind = kind, Text = "YYYYMMDD", DateSource = BatchRenameDateSource.DateTaken },
            BatchRenameKind.Metadata => new BatchRenameComponent { Kind = kind, Text = firstFieldKey ?? string.Empty },
            BatchRenameKind.CurrentFilename or BatchRenameKind.PreservedFilename => new BatchRenameComponent { Kind = kind, Part = BatchRenameFilePart.Name },
            _ => new BatchRenameComponent { Kind = kind }
        };
    }
}
