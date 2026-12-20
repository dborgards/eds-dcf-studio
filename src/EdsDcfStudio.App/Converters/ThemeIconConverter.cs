using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using EdsDcfStudio.Core.Settings;

namespace EdsDcfStudio.App.Converters;

/// <summary>Picks the icon for a theme choice: a monitor for System, a sun for Light, a moon for Dark.</summary>
public sealed class ThemeIconConverter : IValueConverter
{
    public static ThemeIconConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is ThemePreference preference
            && Application.Current is { } application
            && application.TryFindResource($"Icon.Theme.{preference}", out object? icon)
                ? icon as Geometry
                : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
