using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakeCatalogClient : ICatalogClient
{
    public static readonly Guid ProductId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public static readonly Guid VariantId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    public static readonly Guid MovementId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    public static readonly Guid PhotoId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    public static readonly Guid ActorId = Guid.Parse("55555555-5555-4555-8555-555555555555");

    public List<string> ReferenceCalls { get; } = [];
    public Func<string, CancellationToken, Task>? BeforeReferenceOperation
    {
        get; set;
    }

    public ApiException? Failure
    {
        get; set;
    }

    public int ReferencesCallCount
    {
        get; private set;
    }

    public int CreatePhotoCallCount
    {
        get; private set;
    }

    public int ReplacePhotoCallCount
    {
        get; private set;
    }

    public int RetirePhotoCallCount
    {
        get; private set;
    }

    public int CreatePhotoLinksCallCount
    {
        get; private set;
    }

    public bool TrackPhotosBySlot
    {
        get; set;
    }

    public Dictionary<(Guid ProductId, int ColorId, PhotoSide Side), VersionedResource<ProductPhoto>> PhotosBySlot { get; } = [];

    public Func<Guid, int, PhotoSide, PhotoLinks>? CreatePhotoLinksHandler
    {
        get; set;
    }

    public Func<Guid, int, PhotoSide, string, VersionedResource<ProductPhoto>>? ReplacePhotoHandler
    {
        get; set;
    }

    public Func<Guid, int, PhotoSide, string, VersionedResource<ProductPhoto>>? RetirePhotoHandler
    {
        get; set;
    }

    public string? LastIfMatch
    {
        get; private set;
    }

    public Guid? LastIdempotencyKey
    {
        get; private set;
    }

    public Func<Task>? BeforeReferences
    {
        get; set;
    }

    public Action<CancellationToken>? ReferencesStarted
    {
        get; set;
    }

    public Func<int, Guid?, PagedResult<CatalogProduct>>? ListProductsHandler
    {
        get; set;
    }

    public Func<Guid, VersionedResource<CatalogProduct>>? GetProductHandler
    {
        get; set;
    }

    public Func<Guid, string, EditProductInput, VersionedResource<CatalogProduct>>? EditProductHandler
    {
        get; set;
    }

    public Func<Guid, int, Guid?, PagedResult<CatalogVariant>>? ListVariantsHandler
    {
        get; set;
    }

    public Func<Guid, Guid, VersionedResource<CatalogVariant>>? GetVariantHandler
    {
        get; set;
    }

    public Func<Guid, CreateVariantInput, VersionedResource<CatalogVariant>>? CreateVariantHandler
    {
        get; set;
    }

    public Func<Guid, Guid, string, EditVariantInput, VersionedResource<CatalogVariant>>? EditVariantHandler
    {
        get; set;
    }

    public Func<Guid, InventoryBalance>? GetInventoryBalanceHandler
    {
        get; set;
    }

    public Func<Guid, Guid, InventoryAdjustmentInput, InventoryAdjustmentResult>? AdjustInventoryHandler
    {
        get; set;
    }

    public Func<Guid, int, int, VersionedHistory<InventoryMovement>>? ListInventoryMovementsHandler
    {
        get; set;
    }

    public VersionedResource<ProductPhoto>? CurrentPhoto
    {
        get; set;
    }

    public CatalogReferences References
    {
        get; set;
    } = new(
        [new CatalogTypeRef(1, "Playera"), new CatalogTypeRef(2, "Sudadera")],
        [new CatalogSizeRef(1, "S", 1), new CatalogSizeRef(2, "M", 2)],
        [new CatalogColorRef(1, "Negro", "#111111"), new CatalogColorRef(2, "Blanco", "#FFFFFF")]);

    public async Task<CatalogReferences> GetReferencesAsync(CancellationToken cancellationToken = default)
    {
        ReferencesCallCount++;
        ReferencesStarted?.Invoke(cancellationToken);
        if (BeforeReferences is not null)
        {
            await BeforeReferences();
        }
        ThrowIfFailed();
        return References;
    }

    public async Task<VersionedResource<CatalogColorRef>> GetColorAsync(
        int colorId,
        CancellationToken cancellationToken = default)
    {
        ReferenceCalls.Add("GetColor");
        if (BeforeReferenceOperation is { } before)
        {
            await before("GetColor", cancellationToken);
        }
        ThrowIfFailed();
        var color = References.Colors.FirstOrDefault(item => item.Id == colorId)
            ?? new CatalogColorRef(colorId, $"Color #{colorId}", "#000000");
        return new VersionedResource<CatalogColorRef>(color, $"\"c-{colorId}-0\"");
    }

    public async Task<VersionedResource<CatalogColorRef>> CreateColorAsync(
        ColorInput input,
        CancellationToken cancellationToken = default)
    {
        ReferenceCalls.Add("CreateColor");
        if (BeforeReferenceOperation is { } before)
        {
            await before("CreateColor", cancellationToken);
        }
        ThrowIfFailed();
        var nextId = References.Colors.Count == 0 ? 1 : References.Colors.Max(item => item.Id) + 1;
        var created = new CatalogColorRef(nextId, input.Name, input.Hex);
        References = References with
        {
            Colors = [.. References.Colors, created]
        };
        return new VersionedResource<CatalogColorRef>(created, $"\"c-{nextId}-0\"");
    }

    public async Task<VersionedResource<CatalogColorRef>> EditColorAsync(
        int colorId,
        string ifMatch,
        ColorInput input,
        CancellationToken cancellationToken = default)
    {
        LastIfMatch = ifMatch;
        ReferenceCalls.Add("EditColor");
        if (BeforeReferenceOperation is { } before)
        {
            await before("EditColor", cancellationToken);
        }
        ThrowIfFailed();
        var updated = new CatalogColorRef(colorId, input.Name, input.Hex);
        References = References with
        {
            Colors = References.Colors.Select(item => item.Id == colorId ? updated : item).ToArray()
        };
        return new VersionedResource<CatalogColorRef>(updated, $"\"c-{colorId}-1\"");
    }

    public async Task<VersionedResource<CatalogTypeRef>> GetTypeAsync(
        int typeId,
        CancellationToken cancellationToken = default)
    {
        ReferenceCalls.Add("GetType");
        if (BeforeReferenceOperation is { } before)
        {
            await before("GetType", cancellationToken);
        }
        ThrowIfFailed();
        var type = References.Types.FirstOrDefault(item => item.Id == typeId)
            ?? new CatalogTypeRef(typeId, $"Tipo #{typeId}");
        return new VersionedResource<CatalogTypeRef>(type, $"\"t-{typeId}-0\"");
    }

    public async Task<VersionedResource<CatalogTypeRef>> CreateTypeAsync(
        GarmentTypeInput input,
        CancellationToken cancellationToken = default)
    {
        ReferenceCalls.Add("CreateType");
        if (BeforeReferenceOperation is { } before)
        {
            await before("CreateType", cancellationToken);
        }
        ThrowIfFailed();
        var nextId = References.Types.Count == 0 ? 1 : References.Types.Max(item => item.Id) + 1;
        var created = new CatalogTypeRef(nextId, input.Name);
        References = References with
        {
            Types = [.. References.Types, created]
        };
        return new VersionedResource<CatalogTypeRef>(created, $"\"t-{nextId}-0\"");
    }

    public async Task<VersionedResource<CatalogTypeRef>> EditTypeAsync(
        int typeId,
        string ifMatch,
        GarmentTypeInput input,
        CancellationToken cancellationToken = default)
    {
        LastIfMatch = ifMatch;
        ReferenceCalls.Add("EditType");
        if (BeforeReferenceOperation is { } before)
        {
            await before("EditType", cancellationToken);
        }
        ThrowIfFailed();
        var updated = new CatalogTypeRef(typeId, input.Name);
        References = References with
        {
            Types = References.Types.Select(item => item.Id == typeId ? updated : item).ToArray()
        };
        return new VersionedResource<CatalogTypeRef>(updated, $"\"t-{typeId}-1\"");
    }

    public Task<PagedResult<CatalogProduct>> ListProductsAsync(
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (ListProductsHandler is not null)
        {
            return Task.FromResult(ListProductsHandler(limit, after));
        }
        var item = new CatalogProduct(ProductId, 1, "Playera Core", "Algodón", CatalogStatus.Draft);
        return Task.FromResult(new PagedResult<CatalogProduct>([item], null));
    }

    public Task<VersionedResource<CatalogProduct>> GetProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (GetProductHandler is not null)
        {
            return Task.FromResult(GetProductHandler(productId));
        }
        var item = new CatalogProduct(productId, 1, "Playera Core", "Algodón", CatalogStatus.Draft);
        return Task.FromResult(new VersionedResource<CatalogProduct>(item, $"\"p-{productId:D}-1\""));
    }

    public Task<VersionedResource<CatalogProduct>> CreateProductAsync(
        CreateProductInput input,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        var item = new CatalogProduct(ProductId, input.TypeId, input.Name, input.Description, CatalogStatus.Draft);
        return Task.FromResult(new VersionedResource<CatalogProduct>(item, $"\"p-{ProductId:D}-0\""));
    }

    public Task<VersionedResource<CatalogProduct>> EditProductAsync(
        Guid productId,
        string ifMatch,
        EditProductInput input,
        CancellationToken cancellationToken = default)
    {
        LastIfMatch = ifMatch;
        ThrowIfFailed();
        if (EditProductHandler is not null)
        {
            return Task.FromResult(EditProductHandler(productId, ifMatch, input));
        }
        var item = new CatalogProduct(productId, input.TypeId, input.Name, input.Description, input.Status);
        return Task.FromResult(new VersionedResource<CatalogProduct>(item, $"\"p-{productId:D}-2\""));
    }

    public Task<PagedResult<CatalogVariant>> ListVariantsAsync(
        Guid productId,
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (ListVariantsHandler is not null)
        {
            return Task.FromResult(ListVariantsHandler(productId, limit, after));
        }
        var item = new CatalogVariant(VariantId, productId, 1, 1, "CORE-S-BLK", 24950, "MXN", CatalogStatus.Draft);
        return Task.FromResult(new PagedResult<CatalogVariant>([item], null));
    }

    public Task<VersionedResource<CatalogVariant>> GetVariantAsync(
        Guid productId,
        Guid variantId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (GetVariantHandler is not null)
        {
            return Task.FromResult(GetVariantHandler(productId, variantId));
        }
        var item = new CatalogVariant(variantId, productId, 1, 1, "CORE-S-BLK", 24950, "MXN", CatalogStatus.Draft);
        return Task.FromResult(new VersionedResource<CatalogVariant>(item, $"\"v-{variantId:D}-1\""));
    }

    public Task<VersionedResource<CatalogVariant>> CreateVariantAsync(
        Guid productId,
        CreateVariantInput input,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (CreateVariantHandler is not null)
        {
            return Task.FromResult(CreateVariantHandler(productId, input));
        }
        var item = new CatalogVariant(
            VariantId, productId, input.SizeId, input.ColorId, input.Sku, input.BasePriceCents, "MXN",
            CatalogStatus.Draft);
        return Task.FromResult(new VersionedResource<CatalogVariant>(item, $"\"v-{VariantId:D}-0\""));
    }

    public Task<VersionedResource<CatalogVariant>> EditVariantAsync(
        Guid productId,
        Guid variantId,
        string ifMatch,
        EditVariantInput input,
        CancellationToken cancellationToken = default)
    {
        LastIfMatch = ifMatch;
        ThrowIfFailed();
        if (EditVariantHandler is not null)
        {
            return Task.FromResult(EditVariantHandler(productId, variantId, ifMatch, input));
        }
        var item = new CatalogVariant(
            variantId, productId, 1, 1, "CORE-S-BLK", input.BasePriceCents, "MXN", input.Status);
        return Task.FromResult(new VersionedResource<CatalogVariant>(item, $"\"v-{variantId:D}-2\""));
    }

    public Task<InventoryBalance> GetInventoryBalanceAsync(
        Guid variantId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (GetInventoryBalanceHandler is not null)
        {
            return Task.FromResult(GetInventoryBalanceHandler(variantId));
        }
        return Task.FromResult(new InventoryBalance(variantId, 15, 3, 12, 4));
    }

    public Task<InventoryAdjustmentResult> AdjustInventoryAsync(
        Guid variantId,
        Guid idempotencyKey,
        InventoryAdjustmentInput input,
        CancellationToken cancellationToken = default)
    {
        LastIdempotencyKey = idempotencyKey;
        ThrowIfFailed();
        if (AdjustInventoryHandler is not null)
        {
            return Task.FromResult(AdjustInventoryHandler(variantId, idempotencyKey, input));
        }
        var movement = new InventoryMovement(
            MovementId,
            variantId,
            5,
            "ADMIN_ADJUSTMENT",
            input.QuantityDelta,
            15,
            15 + input.QuantityDelta,
            3,
            12 + input.QuantityDelta,
            input.Reason,
            ActorId,
            new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        return Task.FromResult(new InventoryAdjustmentResult(
            movement,
            false,
            new Uri($"/api/v1/admin/variants/{variantId:D}/inventory/movements/{MovementId:D}", UriKind.Relative)));
    }

    public Task<VersionedHistory<InventoryMovement>> ListInventoryMovementsAsync(
        Guid variantId,
        int afterVersion = 0,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (ListInventoryMovementsHandler is not null)
        {
            return Task.FromResult(ListInventoryMovementsHandler(variantId, afterVersion, limit));
        }
        var movement = new InventoryMovement(
            MovementId, variantId, 1, "ADMIN_ADJUSTMENT", 10, 0, 10, 0, 10, "Carga inicial", ActorId,
            new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        return Task.FromResult(new VersionedHistory<InventoryMovement>([movement], null));
    }

    public Task<InventoryMovement> GetInventoryMovementAsync(
        Guid variantId,
        Guid movementId,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        return Task.FromResult(new InventoryMovement(
            movementId, variantId, 1, "ADMIN_ADJUSTMENT", 10, 0, 10, 0, 10, "Carga inicial", ActorId,
            new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero)));
    }

    public Task<VersionedResource<ProductPhoto>?> GetPhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        ThrowIfFailed();
        if (TrackPhotosBySlot)
        {
            return Task.FromResult(
                PhotosBySlot.TryGetValue((productId, colorId, side), out var slotPhoto) ? slotPhoto : null);
        }
        return Task.FromResult(CurrentPhoto);
    }

    public Task<VersionedResource<ProductPhoto>> CreatePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        CreatePhotoCallCount++;
        ThrowIfFailed();
        var created = new VersionedResource<ProductPhoto>(
            new ProductPhoto(PhotoId, productId, colorId, side, true),
            $"\"ph-{side.ToString().ToLowerInvariant()}-1\"");
        if (TrackPhotosBySlot)
        {
            PhotosBySlot[(productId, colorId, side)] = created;
        }
        else
        {
            CurrentPhoto = new VersionedResource<ProductPhoto>(
                new ProductPhoto(PhotoId, productId, colorId, side, true),
                "\"ph-1\"");
            created = CurrentPhoto;
        }
        return Task.FromResult(created);
    }

    public Task<VersionedResource<ProductPhoto>> ReplacePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        ReplacePhotoCallCount++;
        LastIfMatch = ifMatch;
        ThrowIfFailed();
        if (ReplacePhotoHandler is not null)
        {
            var custom = ReplacePhotoHandler(productId, colorId, side, ifMatch);
            if (TrackPhotosBySlot)
            {
                PhotosBySlot[(productId, colorId, side)] = custom;
            }
            else
            {
                CurrentPhoto = custom;
            }
            return Task.FromResult(custom);
        }
        var updated = new VersionedResource<ProductPhoto>(
            new ProductPhoto(PhotoId, productId, colorId, side, true),
            $"\"ph-{ReplacePhotoCallCount + 1}\"");
        if (TrackPhotosBySlot)
        {
            PhotosBySlot[(productId, colorId, side)] = updated;
        }
        else
        {
            CurrentPhoto = updated;
        }
        return Task.FromResult(updated);
    }

    public Task<VersionedResource<ProductPhoto>> RetirePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        RetirePhotoCallCount++;
        LastIfMatch = ifMatch;
        ThrowIfFailed();
        if (RetirePhotoHandler is not null)
        {
            var custom = RetirePhotoHandler(productId, colorId, side, ifMatch);
            if (TrackPhotosBySlot)
            {
                PhotosBySlot[(productId, colorId, side)] = custom;
            }
            else
            {
                CurrentPhoto = custom;
            }
            return Task.FromResult(custom);
        }
        var retired = new VersionedResource<ProductPhoto>(
            new ProductPhoto(PhotoId, productId, colorId, side, false),
            "\"ph-retired\"");
        if (TrackPhotosBySlot)
        {
            PhotosBySlot[(productId, colorId, side)] = retired;
        }
        else
        {
            CurrentPhoto = retired;
        }
        return Task.FromResult(retired);
    }

    public Task<PhotoLinks> CreatePhotoLinksAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        CreatePhotoLinksCallCount++;
        ThrowIfFailed();
        if (CreatePhotoLinksHandler is not null)
        {
            return Task.FromResult(CreatePhotoLinksHandler(productId, colorId, side));
        }
        return Task.FromResult(new PhotoLinks(
            new Uri("https://demo.supabase.co/storage/v1/object/sign/catalog-photos/full.png?token=abc"),
            new Uri("https://demo.supabase.co/storage/v1/object/sign/catalog-photos/thumb.png?token=xyz"),
            new DateTimeOffset(2026, 11, 28, 12, 1, 0, TimeSpan.Zero)));
    }

    private void ThrowIfFailed()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }
}

internal sealed class FakeMediaDownloader : IMediaDownloader
{
    public static readonly byte[] MinimalValidPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public byte[] Payload { get; set; } = [0x89, 0x50, 0x4E, 0x47];

    public Func<Uri, int, byte[]>? DownloadHandler
    {
        get; set;
    }

    public int CallCount
    {
        get; private set;
    }

    public int LastMaxBytes
    {
        get; private set;
    }

    public Uri? LastUri
    {
        get; private set;
    }

    public Task<byte[]> DownloadAsync(Uri uri, int maxBytes, CancellationToken cancellationToken = default)
    {
        CallCount++;
        LastUri = uri;
        LastMaxBytes = maxBytes;
        if (DownloadHandler is not null)
        {
            return Task.FromResult(DownloadHandler(uri, maxBytes));
        }
        return Task.FromResult(Payload);
    }
}
