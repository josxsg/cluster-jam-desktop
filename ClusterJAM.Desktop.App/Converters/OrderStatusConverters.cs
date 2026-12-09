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

public sealed class OrderStatusToBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush PendingBrush = CreateBrush(0xFE, 0xF3, 0xC7);
    private static readonly SolidColorBrush ConfirmedBrush = CreateBrush(0xDB, 0xEA, 0xFE);
    private static readonly SolidColorBrush ProductionBrush = CreateBrush(0xE0, 0xE7, 0xFF);
    private static readonly SolidColorBrush ReadyBrush = CreateBrush(0xCC, 0xFB, 0xF1);
    private static readonly SolidColorBrush DeliveredBrush = CreateBrush(0xDC, 0xFC, 0xE7);
    private static readonly SolidColorBrush CancelledBrush = CreateBrush(0xFE, 0xE2, 0xE2);
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0xF1, 0xF5, 0xF9);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToUpperInvariant() switch
        {
            OrderStatus.PendingPayment => PendingBrush,
            OrderStatus.Confirmed => ConfirmedBrush,
            OrderStatus.Production => ProductionBrush,
            OrderStatus.Ready => ReadyBrush,
            OrderStatus.Delivered => DeliveredBrush,
            OrderStatus.Cancelled => CancelledBrush,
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

public sealed class OrderStatusToForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush PendingBrush = CreateBrush(0x92, 0x40, 0x0E);
    private static readonly SolidColorBrush ConfirmedBrush = CreateBrush(0x1E, 0x40, 0xAF);
    private static readonly SolidColorBrush ProductionBrush = CreateBrush(0x37, 0x30, 0xA3);
    private static readonly SolidColorBrush ReadyBrush = CreateBrush(0x11, 0x5E, 0x59);
    private static readonly SolidColorBrush DeliveredBrush = CreateBrush(0x16, 0x65, 0x34);
    private static readonly SolidColorBrush CancelledBrush = CreateBrush(0x99, 0x1B, 0x1B);
    private static readonly SolidColorBrush DefaultBrush = CreateBrush(0x17, 0x23, 0x38);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.Trim().ToUpperInvariant() switch
        {
            OrderStatus.PendingPayment => PendingBrush,
            OrderStatus.Confirmed => ConfirmedBrush,
            OrderStatus.Production => ProductionBrush,
            OrderStatus.Ready => ReadyBrush,
            OrderStatus.Delivered => DeliveredBrush,
            OrderStatus.Cancelled => CancelledBrush,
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
