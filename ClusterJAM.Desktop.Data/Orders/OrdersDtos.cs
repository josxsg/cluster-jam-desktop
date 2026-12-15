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

    public string? CancellationReason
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

    public string? CancellationReason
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

internal sealed class OrderManufacturingDto
{
    public Guid? OrderId
    {
        get; set;
    }

    public Guid? LineId
    {
        get; set;
    }

    public Guid? DesignId
    {
        get; set;
    }

    public int? DesignVersion
    {
        get; set;
    }

    public string? DesignRevision
    {
        get; set;
    }

    public OrderPreviewDto[]? Previews
    {
        get; set;
    }

    public OrderOriginalDto[]? Originals
    {
        get; set;
    }

    public OrderManufacturingApplicationDto[]? Applications
    {
        get; set;
    }
}

internal sealed class OrderOriginalDto
{
    public Guid? ArtifactId
    {
        get; set;
    }

    public string? MimeType
    {
        get; set;
    }

    public long? SizeBytes
    {
        get; set;
    }

    public int? WidthPx
    {
        get; set;
    }

    public int? HeightPx
    {
        get; set;
    }
}

internal sealed class OrderPreviewDto
{
    public Guid? ArtifactId
    {
        get; set;
    }

    public string? Face
    {
        get; set;
    }

    public string? MimeType
    {
        get; set;
    }

    public long? SizeBytes
    {
        get; set;
    }

    public int? WidthPx
    {
        get; set;
    }

    public int? HeightPx
    {
        get; set;
    }
}

internal sealed class OrderManufacturingApplicationDto
{
    public Guid? ApplicationId
    {
        get; set;
    }

    public string? Face
    {
        get; set;
    }

    public string? ZoneCode
    {
        get; set;
    }

    public decimal? XMm
    {
        get; set;
    }

    public decimal? YMm
    {
        get; set;
    }

    public decimal? WidthMm
    {
        get; set;
    }

    public decimal? HeightMm
    {
        get; set;
    }

    public Guid? OriginalArtifactId
    {
        get; set;
    }

    public decimal? RotationDegrees
    {
        get; set;
    }
}

internal sealed class OrderArtifactDownloadDto
{
    public Guid? ArtifactId
    {
        get; set;
    }

    public string? DownloadUrl
    {
        get; set;
    }

    public DateTimeOffset? ExpiresAt
    {
        get; set;
    }
}

internal sealed record ProductionStatusRequestDto(string Status);

internal sealed record ShipmentDispatchRequestDto(string Carrier, string TrackingNumber);

internal sealed class ShipmentDeliveryRequestDto
{
}
