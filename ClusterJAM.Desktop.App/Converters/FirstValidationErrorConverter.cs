using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;

namespace ClusterJAM.Desktop.App.Converters;

public sealed class FirstValidationErrorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is IEnumerable<ValidationError> errors)
        {
            return errors.FirstOrDefault()?.ErrorContent?.ToString() ?? "";
        }
        return "";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
