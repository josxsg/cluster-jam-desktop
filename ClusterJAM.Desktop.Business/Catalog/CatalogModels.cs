namespace ClusterJAM.Desktop.Business.Catalog;

public enum CatalogStatus
{
    Draft,
    Published,
    Retired
}

public enum PhotoSide
{
    Front,
    Back
}

public enum PhotoSlotState
{
    Empty,
    Active,
    Retired
}

public sealed record CatalogTypeRef(int Id, string Name);

public sealed record CatalogSizeRef(int Id, string Code, int Order);

public sealed record CatalogColorRef(int Id, string Name, string Hex);

public sealed record ColorInput(string Name, string Hex);

public sealed record GarmentTypeInput(string Name);

public sealed record CatalogReferences(
    IReadOnlyList<CatalogTypeRef> Types,
    IReadOnlyList<CatalogSizeRef> Sizes,
    IReadOnlyList<CatalogColorRef> Colors);

public sealed record CatalogProduct(
    Guid Id,
    int TypeId,
    string Name,
    string? Description,
    CatalogStatus Status);

public sealed record CreateProductInput(int TypeId, string Name, string? Description);

public sealed record EditProductInput(int TypeId, string Name, string? Description, CatalogStatus Status);

public sealed record CatalogVariant(
    Guid Id,
    Guid ProductId,
    int SizeId,
    int ColorId,
    string Sku,
    long BasePriceCents,
    string Currency,
    CatalogStatus Status);

public sealed record CreateVariantInput(int SizeId, int ColorId, string Sku, long BasePriceCents);

public sealed record EditVariantInput(long BasePriceCents, CatalogStatus Status);

public sealed record InventoryBalance(
    Guid VariantId,
    int PhysicalQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    int Version);

public sealed record InventoryAdjustmentInput(int QuantityDelta, string Reason);

public sealed record InventoryMovement(
    Guid Id,
    Guid VariantId,
    int InventoryVersion,
    string Type,
    int QuantityDelta,
    int PhysicalBefore,
    int PhysicalAfter,
    int ReservedQuantity,
    int AvailableQuantity,
    string Reason,
    Guid ActorRef,
    DateTimeOffset CreatedAt);

public sealed record InventoryAdjustmentResult(
    InventoryMovement Movement,
    bool IdempotencyReplayed,
    Uri? Location);

public sealed record ProductPhoto(
    Guid Id,
    Guid ProductId,
    int ColorId,
    PhotoSide Side,
    bool Active);

public sealed record PhotoLinks(
    Uri ImageUrl,
    Uri ThumbnailUrl,
    DateTimeOffset ExpiresAt);

public sealed record PhotoSlotStatus(
    PhotoSlotState State,
    ProductPhoto? Photo,
    string? ETag);

public sealed record ValidatedPhoto(
    string FileName,
    string ContentType,
    byte[] Content,
    int Width,
    int Height);
