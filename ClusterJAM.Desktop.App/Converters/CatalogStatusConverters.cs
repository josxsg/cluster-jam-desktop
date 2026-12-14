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

public sealed class CatalogStatusToBackgroundConverter() : StatusBrushConverter(Palette, DefaultBrush, false)
{
    private static readonly Dictionary<string, SolidColorBrush> Palette = new(StringComparer.Ordinal)
    {
        ["DRAFT"] = CreateBrush(0xF1, 0xE7, 0xD8),
        ["PUBLISHED"] = CreateBrush(0xC3, 0xE8, 0xCF),
        ["RETIRED"] = CreateBrush(0xEE, 0xE7, 0xE3),
    };
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF5, 0xEC, 0xE7);
}

public sealed class CatalogStatusToForegroundConverter() : StatusBrushConverter(Palette, DefaultBrush, false)
{
    private static readonly Dictionary<string, SolidColorBrush> Palette = new(StringComparer.Ordinal)
    {
        ["DRAFT"] = CreateBrush(0x92, 0x40, 0x0E),
        ["PUBLISHED"] = CreateBrush(0x1C, 0x72, 0x5A),
        ["RETIRED"] = CreateBrush(0x60, 0x5B, 0x55),
    };
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x21, 0x1F, 0x1D);
}
