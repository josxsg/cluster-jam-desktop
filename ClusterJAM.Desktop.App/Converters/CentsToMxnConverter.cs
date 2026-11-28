using System.Globalization;
using System.Windows.Data;

namespace ClusterJAM.Desktop.App.Converters;

public sealed class CentsToMxnConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        decimal? cents = value switch
        {
            long longValue => longValue,
            int intValue => intValue,
            decimal decimalValue => decimalValue,
            _ => null
        };
        if (cents is null)
        {
            return "";
        }
        var pesos = cents.Value / 100m;
        return $"${pesos.ToString("N2", CultureInfo.InvariantCulture)} MXN";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
