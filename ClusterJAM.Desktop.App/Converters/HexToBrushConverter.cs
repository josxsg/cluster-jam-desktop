using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ClusterJAM.Desktop.App.Converters;

public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush FallbackBrush = CreateFallback();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
        {
            return FallbackBrush;
        }
        try
        {
            var normalized = hex.Trim();
            if (!normalized.StartsWith('#'))
            {
                normalized = "#" + normalized;
            }
            if (ColorConverter.ConvertFromString(normalized) is Color color)
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
        catch (FormatException)
        {
            // Malformed hex falls back safely without raising WPF binding errors.
        }
        return FallbackBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush CreateFallback()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
        brush.Freeze();
        return brush;
    }
}
