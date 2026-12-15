using System.Globalization;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed record OrderStatusFilterOption(string? ApiStatus, string Label);

public sealed record OrderSummaryRowViewModel(OrderSummary Order)
{
    public const string ActiveGroupLabel = "Pedidos activos y completados";
    public const string CancelledGroupLabel = "Cancelados";

    public Guid OrderId => Order.OrderId;

    public string Folio => Order.Folio;

    public string Status => Order.Status;

    public long TotalCents => Order.TotalCents;

    public string Currency => Order.Currency;

    public int Version => Order.Version;

    public bool ProductionPending => Order.ProductionPending;

    public string? CancellationReason => Order.CancellationReason;

    public bool IsCancelled =>
        string.Equals(Order.Status, OrderStatus.Cancelled, StringComparison.OrdinalIgnoreCase);

    public bool IsCancelledOutOfStock =>
        IsCancelled && OrderCancellationReason.IsOutOfStock(Order.CancellationReason);

    public string CancellationReasonText => FormatCancellationReason(Order.Status, Order.CancellationReason);

    public string GroupName => IsCancelled ? CancelledGroupLabel : ActiveGroupLabel;

    public int GroupOrder => IsCancelled ? 1 : 0;

    public string CreatedAtText =>
        Order.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string ProductionNotice =>
        Order.ProductionPending ? "Producción solicitada (consumo pendiente)" : "";

    public static string FormatCancellationReason(string status, string? cancellationReason)
    {
        var isCancelled = string.Equals(status, OrderStatus.Cancelled, StringComparison.OrdinalIgnoreCase);
        var trimmed = cancellationReason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return isCancelled ? "Sin motivo reportado" : "—";
        }

        return trimmed.ToUpperInvariant() switch
        {
            OrderCancellationReason.OutOfStock => "Falta de stock",
            OrderCancellationReason.VariantUnavailable => "Variante no disponible",
            OrderCancellationReason.PriceChanged => "Cambio de precio",
            OrderCancellationReason.QuoteExpired => "Cotización vencida",
            OrderCancellationReason.ReservationExpired => "Reserva de stock vencida",
            OrderCancellationReason.PaymentNotCompleted => "Pago no completado",
            OrderCancellationReason.CustomerCancelled => "Cancelado por el cliente",
            OrderCancellationReason.RefundConfirmed => "Reembolso confirmado",
            OrderCancellationReason.PurchaseCompensation => "Compensación del sistema",
            _ => trimmed
        };
    }
}

public sealed record OrderLineRowViewModel(OrderLineItem Line)
{
    public Guid LineId => Line.LineId;

    public string ProductName => Line.ProductName;

    public string VariantSummary => $"{Line.Type} · Talla {Line.Size} · {Line.Color}";

    public int Quantity => Line.Quantity;

    public long BaseUnitPriceCents => Line.BaseUnitPriceCents;

    public long CustomizationUnitPriceCents => Line.CustomizationUnitPriceCents;

    public long LineTotalCents => Line.LineTotalCents;

    public string DesignLabel => Line.DesignVersion is { } version
        ? $"Diseño v{version}"
        : "Sin diseño";
}
