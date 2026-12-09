using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace GeoTagNinja.Avalonia.ViewModels;

/// <summary>Binding converter: the negative of a number (the shift boxes run from minus the limit to plus it).</summary>
public sealed class Negate : IValueConverter
{
    /// <summary>The one instance, for <c>{x:Static vm:Negate.Instance}</c>.</summary>
    public static readonly Negate Instance = new();

    /// <inheritdoc />
    public object Convert(object value,
                          Type targetType,
                          object parameter,
                          CultureInfo culture)
    {
        return value is decimal number ? -number : value;
    }

    /// <inheritdoc />
    public object ConvertBack(object value,
                              Type targetType,
                              object parameter,
                              CultureInfo culture)
    {
        return value is decimal number ? -number : value;
    }
}
