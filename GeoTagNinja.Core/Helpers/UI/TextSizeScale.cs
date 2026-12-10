using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoTagNinja.Helpers.UI;

/// <summary>
///     The text-size steps of the Avalonia app (Small, Medium, Large, XL) and the arithmetic that turns a step into font
///     sizes and control heights. Pure logic, so it is tested without a UI. Sizes are device-independent: Windows display
///     scaling is applied on top of them by Avalonia, so nothing here knows about DPI.
///     <para>
///         Headings are defined as a ratio of the body size, so they stay a little larger than normal text at every
///         step. To add a step, add one line to <see cref="Steps" />.
///     </para>
/// </summary>
public static class TextSizeScale
{
    /// <summary>The id used when nothing is stored, or the stored id is no longer known.</summary>
    public const string DefaultId = "medium";

    /// <summary>Body text at the Medium step (the size the app has always used).</summary>
    public const double BaseBodySize = 12;

    /// <summary>A heading is this much larger than the body text.</summary>
    public const double HeadingRatio = 1.17;

    /// <summary>A sub-heading is this much larger than the body text.</summary>
    public const double SubHeadingRatio = 1.08;

    /// <summary>All steps, in picker order.</summary>
    public static IReadOnlyList<TextSizeStep> Steps { get; } =
    [
        new TextSizeStep(Id: "small", DisplayName: "Small", Scale: 0.9),
        new TextSizeStep(Id: DefaultId, DisplayName: "Medium", Scale: 1.0),
        new TextSizeStep(Id: "large", DisplayName: "Large", Scale: 1.25),
        new TextSizeStep(Id: "xlarge", DisplayName: "XL", Scale: 1.5)
    ];

    /// <summary>The step with this id, or Medium for null, empty or unknown ids.</summary>
    public static TextSizeStep Find(string id)
    {
        return Steps.FirstOrDefault(predicate: s => s.Id == id) ?? Steps.First(predicate: s => s.Id == DefaultId);
    }

    /// <summary>The concrete sizes for a step.</summary>
    public static TextSizes SizesFor(TextSizeStep step)
    {
        double body = RoundToHalf(value: BaseBodySize * step.Scale);
        double heading = Math.Max(val1: RoundToHalf(value: body * HeadingRatio), val2: body + 1);
        double subHeading = Math.Max(val1: RoundToHalf(value: body * SubHeadingRatio), val2: body + 0.5);
        return new TextSizes(
            Body: body,
            Heading: heading,
            SubHeading: subHeading,
            Tab: body + 1,
            RowHeight: Math.Round(a: 22 * step.Scale),
            ControlHeight: Math.Round(a: 24 * step.Scale),
            TabHeight: Math.Round(a: 24 * step.Scale),
            DialogTabHeight: Math.Round(a: 32 * step.Scale),
            IconGlyph: Math.Round(a: 18 * step.Scale));
    }

    private static double RoundToHalf(double value)
    {
        return Math.Round(value: value * 2, mode: MidpointRounding.AwayFromZero) / 2;
    }
}

/// <summary>One selectable text size. <paramref name="Scale" /> is relative to Medium.</summary>
public sealed record TextSizeStep(string Id,
                                  string DisplayName,
                                  double Scale);

/// <summary>The sizes (device-independent pixels) derived from one step.</summary>
public sealed record TextSizes(double Body,
                               double Heading,
                               double SubHeading,
                               double Tab,
                               double RowHeight,
                               double ControlHeight,
                               double TabHeight,
                               double DialogTabHeight,
                               double IconGlyph);
