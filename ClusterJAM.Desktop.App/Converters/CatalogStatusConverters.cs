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
        ["DRAFT"] = CreateBrush(0xFE, 0xF3, 0xC7),
        ["PUBLISHED"] = CreateBrush(0xDC, 0xFC, 0xE7),
        ["RETIRED"] = CreateBrush(0xE2, 0xE8, 0xF0),
    };
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF1, 0xF5, 0xF9);
}

public sealed class CatalogStatusToForegroundConverter() : StatusBrushConverter(Palette, DefaultBrush, false)
{
    private static readonly Dictionary<string, SolidColorBrush> Palette = new(StringComparer.Ordinal)
    {
        ["DRAFT"] = CreateBrush(0x92, 0x40, 0x0E),
        ["PUBLISHED"] = CreateBrush(0x16, 0x65, 0x34),
        ["RETIRED"] = CreateBrush(0x47, 0x55, 0x69),
    };
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x17, 0x23, 0x38);
}
