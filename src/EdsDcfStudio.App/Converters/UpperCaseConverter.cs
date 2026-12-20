using System.Globalization;
using Avalonia.Data.Converters;

namespace EdsDcfStudio.App.Converters;

/// <summary>Renders a value in upper case: the format <c>Eds</c> as the badge text <c>EDS</c>.</summary>
public sealed class UpperCaseConverter : IValueConverter
{
    public static UpperCaseConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString()?.ToUpperInvariant();

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
