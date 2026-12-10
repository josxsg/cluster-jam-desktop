using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ClusterJAM.Desktop.App.Converters;

public abstract class StatusBrushConverter(
    IReadOnlyDictionary<string, SolidColorBrush> palette, SolidColorBrush fallback, bool trim) : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var status = value?.ToString() ?? "";
        if (trim)
        {
            status = status.Trim();
        }
        return palette.TryGetValue(status.ToUpperInvariant(), out var brush) ? brush : fallback;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    protected static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static SolidColorBrush CreateBrush(uint rgb) =>
        CreateBrush((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
