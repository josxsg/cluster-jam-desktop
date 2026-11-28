using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ClusterJAM.Desktop.App.Converters;

public sealed class CatalogStatusToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpperInvariant() switch
        {
            "DRAFT" => "Borrador",
            "PUBLISHED" => "Publicado",
            "RETIRED" => "Retirado",
            _ => value?.ToString() ?? ""
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class CatalogStatusToBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush DraftBrush = CreateBrush(0xFE, 0xF3, 0xC7);
    private static readonly SolidColorBrush PublishedBrush = CreateBrush(0xDC, 0xFC, 0xE7);
    private static readonly SolidColorBrush RetiredBrush = CreateBrush(0xE2, 0xE8, 0xF0);
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF1, 0xF5, 0xF9);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpperInvariant() switch
        {
            "DRAFT" => DraftBrush,
            "PUBLISHED" => PublishedBrush,
            "RETIRED" => RetiredBrush,
            _ => DefaultBrush
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

public sealed class CatalogStatusToForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush DraftBrush = CreateBrush(0x92, 0x40, 0x0E);
    private static readonly SolidColorBrush PublishedBrush = CreateBrush(0x16, 0x65, 0x34);
    private static readonly SolidColorBrush RetiredBrush = CreateBrush(0x47, 0x55, 0x69);
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x17, 0x23, 0x38);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpperInvariant() switch
        {
            "DRAFT" => DraftBrush,
            "PUBLISHED" => PublishedBrush,
            "RETIRED" => RetiredBrush,
            _ => DefaultBrush
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
