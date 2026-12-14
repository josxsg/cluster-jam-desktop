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
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF5, 0xEC, 0xE7);
}

public sealed class OrderStatusToForegroundConverter() :
    StatusBrushConverter(OrderStatusPalette.Foreground, DefaultBrush, true)
{
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x21, 0x1F, 0x1D);
}

internal static class OrderStatusPalette
{
    private static readonly (string Status, uint Background, uint Foreground)[] Colors =
    [
        (OrderStatus.PendingPayment, 0xF1E7D8, 0x785D33),
        (OrderStatus.Confirmed, 0xEAF3FE, 0x1D4E89),
        (OrderStatus.Production, 0xECE8E3, 0x605B55),
        (OrderStatus.Ready, 0xEAF6F0, 0x1C725A),
        (OrderStatus.Delivered, 0xC3E8CF, 0x1C725A),
        (OrderStatus.Cancelled, 0xFCECEF, 0xB42336)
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
