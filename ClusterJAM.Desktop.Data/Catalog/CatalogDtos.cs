namespace ClusterJAM.Desktop.Data.Catalog;

internal sealed record ColorInputDto(string Name, string Hex);

internal sealed record GarmentTypeInputDto(string Name);

internal sealed record CreateProductRequestDto(int TypeId, string Name, string? Description);

internal sealed record EditProductRequestDto(int TypeId, string Name, string? Description, string Status);

internal sealed record CreateVariantRequestDto(int SizeId, int ColorId, string Sku, long BasePriceCents);

internal sealed record EditVariantRequestDto(long BasePriceCents, string Status);

internal sealed record AdjustmentInputDto(int QuantityDelta, string Reason);

internal sealed class TypeDto
{
    public int Id
    {
        get; set;
    }

    public string Name { get; set; } = "";
}

internal sealed class SizeDto
{
    public int Id
    {
        get; set;
    }

    public string Code { get; set; } = "";

    public int Order
    {
        get; set;
    }
}

internal sealed class ColorDto
{
    public int Id
    {
        get; set;
    }

    public string Name { get; set; } = "";

    public string Hex { get; set; } = "";
}

internal sealed class ReferencesDto
{
    public List<TypeDto>? Types
    {
        get; set;
    }

    public List<SizeDto>? Sizes
    {
        get; set;
    }

    public List<ColorDto>? Colors
    {
        get; set;
    }
}

internal sealed class ProductViewDto
{
    public Guid Id
    {
        get; set;
    }

    public int TypeId
    {
        get; set;
    }

    public string Name { get; set; } = "";

    public string? Description
    {
        get; set;
    }

    public string Status { get; set; } = "";
}

internal sealed class VariantViewDto
{
    public Guid Id
    {
        get; set;
    }

    public Guid ProductId
    {
        get; set;
    }

    public int SizeId
    {
        get; set;
    }

    public int ColorId
    {
        get; set;
    }

    public string Sku { get; set; } = "";

    public long BasePriceCents
    {
        get; set;
    }

    public string Currency { get; set; } = "";

    public string Status { get; set; } = "";
}

internal sealed class PageViewDto<T>
{
    public List<T>? Items
    {
        get; set;
    }

    public Guid? NextCursor
    {
        get; set;
    }
}

internal sealed class BalanceDto
{
    public Guid VariantId
    {
        get; set;
    }

    public int PhysicalQuantity
    {
        get; set;
    }

    public int ReservedQuantity
    {
        get; set;
    }

    public int AvailableQuantity
    {
        get; set;
    }

    public int Version
    {
        get; set;
    }
}

internal sealed class MovementDto
{
    public Guid Id
    {
        get; set;
    }

    public Guid VariantId
    {
        get; set;
    }

    public int InventoryVersion
    {
        get; set;
    }

    public string Type { get; set; } = "";

    public int QuantityDelta
    {
        get; set;
    }

    public int PhysicalBefore
    {
        get; set;
    }

    public int PhysicalAfter
    {
        get; set;
    }

    public int ReservedQuantity
    {
        get; set;
    }

    public int AvailableQuantity
    {
        get; set;
    }

    public string Reason { get; set; } = "";

    public Guid ActorRef
    {
        get; set;
    }

    public DateTimeOffset CreatedAt
    {
        get; set;
    }
}

internal sealed class HistoryDto
{
    public List<MovementDto>? Items
    {
        get; set;
    }

    public int? NextAfterVersion
    {
        get; set;
    }
}

internal sealed class PhotoViewDto
{
    public Guid Id
    {
        get; set;
    }

    public Guid ProductId
    {
        get; set;
    }

    public int ColorId
    {
        get; set;
    }

    public string Side { get; set; } = "";

    public bool Active
    {
        get; set;
    }
}

internal sealed class LinksDto
{
    public string ImageUrl { get; set; } = "";

    public string ThumbnailUrl { get; set; } = "";

    public DateTimeOffset ExpiresAt
    {
        get; set;
    }
}
