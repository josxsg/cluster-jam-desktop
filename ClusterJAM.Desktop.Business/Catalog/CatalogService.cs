using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.Business.Catalog;

public sealed class CatalogService(
    ICatalogClient client,
    IMediaDownloader mediaDownloader,
    TimeProvider? timeProvider = null)
{
    public const int MaxSignedImageDownloadBytes = 12 * 1024 * 1024;
    private static readonly TimeSpan DefaultLinkRefreshMargin = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim _referencesGate = new(1, 1);
    private readonly object _referencesLock = new();
    private CatalogReferences? _cachedReferences;
    private int _referencesGeneration;

    public async Task<CatalogReferences> GetReferencesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_referencesLock)
        {
            if (!forceRefresh && _cachedReferences is { } cached)
            {
                return cached;
            }
        }

        await _referencesGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            int generation;
            lock (_referencesLock)
            {
                if (!forceRefresh && _cachedReferences is { } existing)
                {
                    return existing;
                }
                generation = _referencesGeneration;
            }
            var loaded = await client.GetReferencesAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            lock (_referencesLock)
            {
                if (generation == _referencesGeneration)
                {
                    _cachedReferences = loaded;
                }
            }
            return loaded;
        }
        finally
        {
            _referencesGate.Release();
        }
    }

    public void InvalidateReferencesCache()
    {
        lock (_referencesLock)
        {
            _cachedReferences = null;
            _referencesGeneration++;
        }
    }

    public Task<VersionedResource<CatalogColorRef>> GetColorAsync(
        int colorId,
        CancellationToken cancellationToken = default) =>
        client.GetColorAsync(CatalogValidation.ReferenceId(colorId, "color"), cancellationToken);

    public async Task<VersionedResource<CatalogColorRef>> CreateColorAsync(
        string name,
        string hex,
        CancellationToken cancellationToken = default)
    {
        var input = new ColorInput(
            CatalogValidation.ReferenceName(name, "color"),
            CatalogValidation.ColorHex(hex));
        var created = await client.CreateColorAsync(input, cancellationToken).ConfigureAwait(false);
        InvalidateReferencesCache();
        return created;
    }

    public async Task<VersionedResource<CatalogColorRef>> EditColorAsync(
        int colorId,
        string ifMatch,
        string name,
        string hex,
        CancellationToken cancellationToken = default)
    {
        var validId = CatalogValidation.ReferenceId(colorId, "color");
        var etag = CatalogValidation.RequiredETag(ifMatch);
        var input = new ColorInput(
            CatalogValidation.ReferenceName(name, "color"),
            CatalogValidation.ColorHex(hex));
        var updated = await client.EditColorAsync(validId, etag, input, cancellationToken).ConfigureAwait(false);
        InvalidateReferencesCache();
        return updated;
    }

    public Task<VersionedResource<CatalogTypeRef>> GetTypeAsync(
        int typeId,
        CancellationToken cancellationToken = default) =>
        client.GetTypeAsync(CatalogValidation.ReferenceId(typeId, "tipo de prenda"), cancellationToken);

    public async Task<VersionedResource<CatalogTypeRef>> CreateTypeAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var input = new GarmentTypeInput(CatalogValidation.ReferenceName(name, "tipo de prenda"));
        var created = await client.CreateTypeAsync(input, cancellationToken).ConfigureAwait(false);
        InvalidateReferencesCache();
        return created;
    }

    public async Task<VersionedResource<CatalogTypeRef>> EditTypeAsync(
        int typeId,
        string ifMatch,
        string name,
        CancellationToken cancellationToken = default)
    {
        var validId = CatalogValidation.ReferenceId(typeId, "tipo de prenda");
        var etag = CatalogValidation.RequiredETag(ifMatch);
        var input = new GarmentTypeInput(CatalogValidation.ReferenceName(name, "tipo de prenda"));
        var updated = await client.EditTypeAsync(validId, etag, input, cancellationToken).ConfigureAwait(false);
        InvalidateReferencesCache();
        return updated;
    }

    public Task<PagedResult<CatalogProduct>> ListProductsAsync(
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default) =>
        client.ListProductsAsync(CatalogValidation.PageLimit(limit), after, cancellationToken);

    public Task<VersionedResource<CatalogProduct>> GetProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default) =>
        client.GetProductAsync(CatalogValidation.ResourceId(productId, "producto"), cancellationToken);

    public Task<VersionedResource<CatalogProduct>> CreateProductAsync(
        int typeId,
        string name,
        string? description,
        CancellationToken cancellationToken = default)
    {
        var input = new CreateProductInput(
            CatalogValidation.ReferenceId(typeId, "tipo de producto"),
            CatalogValidation.ProductName(name),
            CatalogValidation.ProductDescription(description));
        return client.CreateProductAsync(input, cancellationToken);
    }

    public Task<VersionedResource<CatalogProduct>> EditProductAsync(
        Guid productId,
        string ifMatch,
        CatalogStatus currentStatus,
        int typeId,
        string name,
        string? description,
        CatalogStatus nextStatus,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        var etag = CatalogValidation.RequiredETag(ifMatch);
        CatalogValidation.EnsureValidStatusTransition(currentStatus, nextStatus);
        var input = new EditProductInput(
            CatalogValidation.ReferenceId(typeId, "tipo de producto"),
            CatalogValidation.ProductName(name),
            CatalogValidation.ProductDescription(description),
            nextStatus);
        return client.EditProductAsync(productId, etag, input, cancellationToken);
    }

    public Task<PagedResult<CatalogVariant>> ListVariantsAsync(
        Guid productId,
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default) =>
        client.ListVariantsAsync(
            CatalogValidation.ResourceId(productId, "producto"),
            CatalogValidation.PageLimit(limit),
            after,
            cancellationToken);

    public Task<VersionedResource<CatalogVariant>> GetVariantAsync(
        Guid productId,
        Guid variantId,
        CancellationToken cancellationToken = default) =>
        client.GetVariantAsync(
            CatalogValidation.ResourceId(productId, "producto"),
            CatalogValidation.ResourceId(variantId, "variante"),
            cancellationToken);

    public Task<VersionedResource<CatalogVariant>> CreateVariantAsync(
        Guid productId,
        int sizeId,
        int colorId,
        string sku,
        long basePriceCents,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        var input = new CreateVariantInput(
            CatalogValidation.ReferenceId(sizeId, "talla"),
            CatalogValidation.ReferenceId(colorId, "color"),
            CatalogValidation.VariantSku(sku),
            CatalogValidation.BasePriceCents(basePriceCents));
        return client.CreateVariantAsync(productId, input, cancellationToken);
    }

    public Task<VersionedResource<CatalogVariant>> EditVariantAsync(
        Guid productId,
        Guid variantId,
        string ifMatch,
        CatalogStatus currentStatus,
        long basePriceCents,
        CatalogStatus nextStatus,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        CatalogValidation.ResourceId(variantId, "variante");
        var etag = CatalogValidation.RequiredETag(ifMatch);
        CatalogValidation.EnsureValidStatusTransition(currentStatus, nextStatus);
        var input = new EditVariantInput(CatalogValidation.BasePriceCents(basePriceCents), nextStatus);
        return client.EditVariantAsync(productId, variantId, etag, input, cancellationToken);
    }

    public Task<InventoryBalance> GetInventoryBalanceAsync(
        Guid variantId,
        CancellationToken cancellationToken = default) =>
        client.GetInventoryBalanceAsync(CatalogValidation.ResourceId(variantId, "variante"), cancellationToken);

    public Task<InventoryAdjustmentResult> AdjustInventoryAsync(
        Guid variantId,
        Guid idempotencyKey,
        int quantityDelta,
        string reason,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(variantId, "variante");
        CatalogValidation.ResourceId(idempotencyKey, "idempotencia");
        var input = new InventoryAdjustmentInput(
            CatalogValidation.AdjustmentDelta(quantityDelta),
            CatalogValidation.AdjustmentReason(reason));
        return client.AdjustInventoryAsync(variantId, idempotencyKey, input, cancellationToken);
    }

    public Task<VersionedHistory<InventoryMovement>> ListInventoryMovementsAsync(
        Guid variantId,
        int afterVersion = 0,
        int limit = 20,
        CancellationToken cancellationToken = default) =>
        client.ListInventoryMovementsAsync(
            CatalogValidation.ResourceId(variantId, "variante"),
            CatalogValidation.AfterVersion(afterVersion),
            CatalogValidation.PageLimit(limit),
            cancellationToken);

    public Task<InventoryMovement> GetInventoryMovementAsync(
        Guid variantId,
        Guid movementId,
        CancellationToken cancellationToken = default) =>
        client.GetInventoryMovementAsync(
            CatalogValidation.ResourceId(variantId, "variante"),
            CatalogValidation.ResourceId(movementId, "movimiento"),
            cancellationToken);

    public async Task<PhotoSlotStatus> GetPhotoSlotAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        CatalogValidation.ReferenceId(colorId, "color");
        var resource = await client.GetPhotoAsync(productId, colorId, side, cancellationToken).ConfigureAwait(false);
        if (resource is null)
        {
            return new PhotoSlotStatus(PhotoSlotState.Empty, null, null);
        }
        var state = resource.Value.Active ? PhotoSlotState.Active : PhotoSlotState.Retired;
        return new PhotoSlotStatus(state, resource.Value, resource.ETag);
    }

    public async Task<PhotoSlotStatus> UploadPhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        PhotoSlotStatus currentSlot,
        byte[] content,
        string? fileName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currentSlot);
        CatalogValidation.ResourceId(productId, "producto");
        CatalogValidation.ReferenceId(colorId, "color");
        var photo = CatalogValidation.ValidatePhoto(content, fileName);

        VersionedResource<ProductPhoto> saved;
        if (currentSlot.State == PhotoSlotState.Empty)
        {
            saved = await client.CreatePhotoAsync(
                productId, colorId, side, photo.FileName, photo.ContentType, photo.Content, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            // Both Active and Retired slots keep a database row and ETag; replacement requires If-Match.
            var etag = CatalogValidation.RequiredETag(currentSlot.ETag);
            saved = await client.ReplacePhotoAsync(
                productId, colorId, side, etag, photo.FileName, photo.ContentType, photo.Content, cancellationToken)
                .ConfigureAwait(false);
        }

        return new PhotoSlotStatus(
            saved.Value.Active ? PhotoSlotState.Active : PhotoSlotState.Retired,
            saved.Value,
            saved.ETag);
    }

    public async Task<PhotoSlotStatus> RetirePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        CatalogValidation.ReferenceId(colorId, "color");
        var etag = CatalogValidation.RequiredETag(ifMatch);
        var retired = await client.RetirePhotoAsync(productId, colorId, side, etag, cancellationToken)
            .ConfigureAwait(false);
        return new PhotoSlotStatus(
            retired.Value.Active ? PhotoSlotState.Active : PhotoSlotState.Retired,
            retired.Value,
            retired.ETag);
    }

    public Task<PhotoLinks> GetPhotoLinksAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        CatalogValidation.ResourceId(productId, "producto");
        CatalogValidation.ReferenceId(colorId, "color");
        return client.CreatePhotoLinksAsync(productId, colorId, side, cancellationToken);
    }

    public bool AreLinksExpiringSoon(PhotoLinks links, TimeSpan? margin = null)
    {
        ArgumentNullException.ThrowIfNull(links);
        return links.ExpiresAt <= _timeProvider.GetUtcNow().Add(margin ?? DefaultLinkRefreshMargin);
    }

    public Task<byte[]> DownloadPhotoBytesAsync(Uri signedUrl, CancellationToken cancellationToken = default) =>
        mediaDownloader.DownloadAsync(signedUrl, MaxSignedImageDownloadBytes, cancellationToken);
}
