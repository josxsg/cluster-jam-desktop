using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.Business.Catalog;

public interface ICatalogClient
{
    Task<CatalogReferences> GetReferencesAsync(CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogColorRef>> GetColorAsync(
        int colorId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogColorRef>> CreateColorAsync(
        ColorInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogColorRef>> EditColorAsync(
        int colorId,
        string ifMatch,
        ColorInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogTypeRef>> GetTypeAsync(
        int typeId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogTypeRef>> CreateTypeAsync(
        GarmentTypeInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogTypeRef>> EditTypeAsync(
        int typeId,
        string ifMatch,
        GarmentTypeInput input,
        CancellationToken cancellationToken = default);

    Task<PagedResult<CatalogProduct>> ListProductsAsync(
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogProduct>> GetProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogProduct>> CreateProductAsync(
        CreateProductInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogProduct>> EditProductAsync(
        Guid productId,
        string ifMatch,
        EditProductInput input,
        CancellationToken cancellationToken = default);

    Task<PagedResult<CatalogVariant>> ListVariantsAsync(
        Guid productId,
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogVariant>> GetVariantAsync(
        Guid productId,
        Guid variantId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogVariant>> CreateVariantAsync(
        Guid productId,
        CreateVariantInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<CatalogVariant>> EditVariantAsync(
        Guid productId,
        Guid variantId,
        string ifMatch,
        EditVariantInput input,
        CancellationToken cancellationToken = default);

    Task<InventoryBalance> GetInventoryBalanceAsync(
        Guid variantId,
        CancellationToken cancellationToken = default);

    Task<InventoryAdjustmentResult> AdjustInventoryAsync(
        Guid variantId,
        Guid idempotencyKey,
        InventoryAdjustmentInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedHistory<InventoryMovement>> ListInventoryMovementsAsync(
        Guid variantId,
        int afterVersion = 0,
        int limit = 20,
        CancellationToken cancellationToken = default);

    Task<InventoryMovement> GetInventoryMovementAsync(
        Guid variantId,
        Guid movementId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<ProductPhoto>?> GetPhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<ProductPhoto>> CreatePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<ProductPhoto>> ReplacePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<ProductPhoto>> RetirePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        CancellationToken cancellationToken = default);

    Task<PhotoLinks> CreatePhotoLinksAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default);
}
