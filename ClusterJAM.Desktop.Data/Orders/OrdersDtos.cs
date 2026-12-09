namespace ClusterJAM.Desktop.Data.Orders;

internal sealed class OrderPageDto
{
    public OrderSummaryDto[]? Orders
    {
        get; set;
    }

    public int? Page
    {
        get; set;
    }

    public int? Size
    {
        get; set;
    }

    public long? Total
    {
        get; set;
    }
}

internal sealed class OrderSummaryDto
{
    public Guid? OrderId
    {
        get; set;
    }

    public string? Folio
    {
        get; set;
    }

    public string? Status
    {
        get; set;
    }

    public long? TotalCents
    {
        get; set;
    }

    public string? Currency
    {
        get; set;
    }

    public DateTimeOffset? CreatedAt
    {
        get; set;
    }

    public int? Version
    {
        get; set;
    }

    public bool ProductionPending
    {
        get; set;
    }
}

internal sealed class OrderDetailDto
{
    public Guid? OrderId
    {
        get; set;
    }

    public string? Folio
    {
        get; set;
    }

    public string? Status
    {
        get; set;
    }

    public string? PaymentStatus
    {
        get; set;
    }

    public string? SagaStep
    {
        get; set;
    }

    public bool CancellationPending
    {
        get; set;
    }

    public bool ProductionPending
    {
        get; set;
    }

    public int? Version
    {
        get; set;
    }

    public long? MerchandiseCents
    {
        get; set;
    }

    public long? TotalCents
    {
        get; set;
    }

    public string? Currency
    {
        get; set;
    }

    public DateTimeOffset? CreatedAt
    {
        get; set;
    }

    public OrderContactDto? Contact
    {
        get; set;
    }

    public OrderDeliveryTermsDto? Delivery
    {
        get; set;
    }

    public OrderProductionProgressDto? Production
    {
        get; set;
    }

    public OrderShipmentProgressDto? Shipment
    {
        get; set;
    }

    public Guid? PaymentId
    {
        get; set;
    }

    public OrderLineDto[]? Lines
    {
        get; set;
    }
}

internal sealed class OrderContactDto
{
    public string? Name
    {
        get; set;
    }

    public string? Phone
    {
        get; set;
    }

    public string? Email
    {
        get; set;
    }
}

internal sealed class OrderDeliveryTermsDto
{
    public string? Mode
    {
        get; set;
    }

    public long? ShippingCents
    {
        get; set;
    }

    public OrderShippingAddressDto? Address
    {
        get; set;
    }
}

internal sealed class OrderShippingAddressDto
{
    public Guid? AddressId
    {
        get; set;
    }

    public string? Recipient
    {
        get; set;
    }

    public string? Street
    {
        get; set;
    }

    public string? ExteriorNumber
    {
        get; set;
    }

    public string? InteriorNumber
    {
        get; set;
    }

    public string? Neighborhood
    {
        get; set;
    }

    public string? Municipality
    {
        get; set;
    }

    public string? State
    {
        get; set;
    }

    public string? PostalCode
    {
        get; set;
    }

    public string? Country
    {
        get; set;
    }

    public string? Revision
    {
        get; set;
    }
}

internal sealed class OrderProductionProgressDto
{
    public DateTimeOffset? RequestedAt
    {
        get; set;
    }

    public DateTimeOffset? StartedAt
    {
        get; set;
    }

    public DateTimeOffset? ReadyAt
    {
        get; set;
    }

    public DateTimeOffset? DeliveredAt
    {
        get; set;
    }
}

internal sealed class OrderShipmentProgressDto
{
    public string? State
    {
        get; set;
    }

    public string? Carrier
    {
        get; set;
    }

    public string? TrackingNumber
    {
        get; set;
    }

    public DateTimeOffset? DispatchedAt
    {
        get; set;
    }

    public DateTimeOffset? DeliveredAt
    {
        get; set;
    }
}

internal sealed class OrderLineDto
{
    public Guid? LineId
    {
        get; set;
    }

    public Guid? ProductId
    {
        get; set;
    }

    public Guid? VariantId
    {
        get; set;
    }

    public Guid? SourceDesignId
    {
        get; set;
    }

    public Guid? FrozenDesignId
    {
        get; set;
    }

    public int? DesignVersion
    {
        get; set;
    }

    public string? ProductName
    {
        get; set;
    }

    public string? Type
    {
        get; set;
    }

    public string? Size
    {
        get; set;
    }

    public string? Color
    {
        get; set;
    }

    public int? Quantity
    {
        get; set;
    }

    public long? BaseUnitPriceCents
    {
        get; set;
    }

    public long? CustomizationUnitPriceCents
    {
        get; set;
    }

    public long? LineTotalCents
    {
        get; set;
    }
}
