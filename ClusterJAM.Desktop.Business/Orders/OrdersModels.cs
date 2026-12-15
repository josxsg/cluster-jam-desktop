namespace ClusterJAM.Desktop.Business.Orders;

public static class OrderStatus
{
    public const string PendingPayment = "PENDIENTE_PAGO";
    public const string Confirmed = "CONFIRMADO";
    public const string Production = "PRODUCCION";
    public const string Ready = "LISTO";
    public const string Delivered = "ENTREGADO";
    public const string Cancelled = "CANCELADO";

    public static IReadOnlyList<string> All
    {
        get;
    } =
    [
        PendingPayment,
        Confirmed,
        Production,
        Ready,
        Delivered,
        Cancelled
    ];

    public static bool IsValid(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && All.Contains(value, StringComparer.Ordinal);
}

public static class OrderDeliveryMode
{
    public const string Pickup = "RECOLECCION";
    public const string Shipping = "ENVIO";
}

public static class OrderShipmentState
{
    public const string Pending = "PENDIENTE";
    public const string Dispatched = "ENVIADO";
    public const string Delivered = "ENTREGADO";
}

public static class OrderCancellationReason
{
    public const string OutOfStock = "OUT_OF_STOCK";
    public const string VariantUnavailable = "VARIANT_UNAVAILABLE";
    public const string PriceChanged = "PRICE_CHANGED";
    public const string QuoteExpired = "QUOTE_EXPIRED";
    public const string ReservationExpired = "RESERVATION_EXPIRED";
    public const string PaymentNotCompleted = "PAYMENT_NOT_COMPLETED";
    public const string CustomerCancelled = "CUSTOMER_CANCELLED";
    public const string RefundConfirmed = "REFUND_CONFIRMED";
    public const string PurchaseCompensation = "PURCHASE_COMPENSATION";

    public static bool IsOutOfStock(string? reason) =>
        string.Equals(reason?.Trim(), OutOfStock, StringComparison.OrdinalIgnoreCase);
}

public sealed record IndexedPage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int Size,
    long Total)
{
    public int TotalPages =>
        Size <= 0 || Total <= 0
            ? 0
            : (int)Math.Min(int.MaxValue, (Total + Size - 1) / Size);

    public bool HasPreviousPage => Page > 0;

    public bool HasNextPage => TotalPages > 0 && Page + 1 < TotalPages;
}

public sealed record OrderSummary(
    Guid OrderId,
    string Folio,
    string Status,
    long TotalCents,
    string Currency,
    DateTimeOffset CreatedAt,
    int Version,
    bool ProductionPending,
    string? CancellationReason = null);

public sealed record OrderContact(
    string Name,
    string Phone,
    string Email);

public sealed record OrderShippingAddress(
    Guid AddressId,
    string? Recipient,
    string Street,
    string ExteriorNumber,
    string? InteriorNumber,
    string Neighborhood,
    string Municipality,
    string State,
    string PostalCode,
    string Country,
    string? Revision);

public sealed record OrderDeliveryTerms(
    string Mode,
    long ShippingCents,
    OrderShippingAddress? Address);

public sealed record OrderProductionProgress(
    DateTimeOffset? RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? ReadyAt,
    DateTimeOffset? DeliveredAt);

public sealed record OrderShipmentProgress(
    string State,
    string? Carrier,
    string? TrackingNumber,
    DateTimeOffset? DispatchedAt,
    DateTimeOffset? DeliveredAt);

public sealed record OrderLineItem(
    Guid LineId,
    Guid ProductId,
    Guid VariantId,
    Guid? SourceDesignId,
    Guid? FrozenDesignId,
    int? DesignVersion,
    string ProductName,
    string Type,
    string Size,
    string Color,
    int Quantity,
    long BaseUnitPriceCents,
    long CustomizationUnitPriceCents,
    long LineTotalCents);

public sealed record OrderDetail(
    Guid OrderId,
    string Folio,
    string Status,
    string? PaymentStatus,
    string SagaStep,
    bool CancellationPending,
    bool ProductionPending,
    int Version,
    long MerchandiseCents,
    long TotalCents,
    string Currency,
    DateTimeOffset CreatedAt,
    OrderContact Contact,
    OrderDeliveryTerms Delivery,
    OrderProductionProgress Production,
    OrderShipmentProgress? Shipment,
    Guid? PaymentId,
    IReadOnlyList<OrderLineItem> Lines,
    string? CancellationReason = null);
