using System.Collections.Frozen;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.Converters;

public sealed class OrderStatusToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToUpperInvariant() switch
        {
            OrderStatus.PendingPayment => "Pendiente de pago",
            OrderStatus.Confirmed => "Confirmado",
            OrderStatus.Production => "Producción",
            OrderStatus.Ready => "Listo",
            OrderStatus.Delivered => "Entregado",
            OrderStatus.Cancelled => "Cancelado",
            _ => value?.ToString() ?? ""
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class OrderStatusToBackgroundConverter() :
    StatusBrushConverter(OrderStatusPalette.Background, DefaultBrush, true)
{
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF1, 0xF5, 0xF9);
}

public sealed class OrderStatusToForegroundConverter() :
    StatusBrushConverter(OrderStatusPalette.Foreground, DefaultBrush, true)
{
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x17, 0x23, 0x38);
}

internal static class OrderStatusPalette
{
    private static readonly (string Status, uint Background, uint Foreground)[] Colors =
    [
        (OrderStatus.PendingPayment, 0xFEF3C7, 0x92400E),
        (OrderStatus.Confirmed, 0xDBEAFE, 0x1E40AF),
        (OrderStatus.Production, 0xE0E7FF, 0x3730A3),
        (OrderStatus.Ready, 0xCCFBF1, 0x115E59),
        (OrderStatus.Delivered, 0xDCFCE7, 0x166534),
        (OrderStatus.Cancelled, 0xFEE2E2, 0x991B1B)
    ];

    internal static readonly FrozenDictionary<string, SolidColorBrush> Background = Colors.ToFrozenDictionary(
        color => color.Status, color => StatusBrushConverter.CreateBrush(color.Background), StringComparer.Ordinal);
    internal static readonly FrozenDictionary<string, SolidColorBrush> Foreground = Colors.ToFrozenDictionary(
        color => color.Status, color => StatusBrushConverter.CreateBrush(color.Foreground), StringComparer.Ordinal);
}

public sealed class OrderDeliveryModeToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToUpperInvariant() switch
        {
            OrderDeliveryMode.Pickup => "Recolección en tienda",
            OrderDeliveryMode.Shipping => "Envío a domicilio",
            _ => value?.ToString() ?? ""
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class OrderShipmentStateToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToUpperInvariant() switch
        {
            OrderShipmentState.Pending => "Pendiente de envío",
            OrderShipmentState.Dispatched => "Enviado con paquetería",
            OrderShipmentState.Delivered => "Entregado",
            _ => value?.ToString() ?? ""
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
