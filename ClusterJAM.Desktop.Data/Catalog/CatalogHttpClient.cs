using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Catalog;

public sealed class CatalogHttpClient(AuthenticatedApiExecutor api) : ICatalogClient
{
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];
    private static readonly HttpStatusCode[] CreatedOnly = [HttpStatusCode.Created];
    private static readonly TimeSpan PhotoUploadTimeout = TimeSpan.FromSeconds(60);

    public async Task<CatalogReferences> GetReferencesAsync(CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<ReferencesDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = "api/v1/catalog/references",
            RouteTemplate = "/api/v1/catalog/references",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        if (dto.Types is null || dto.Sizes is null || dto.Colors is null)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }

        var types = dto.Types.Select(MapType).ToArray();
        var sizes = dto.Sizes.Select(MapSize).OrderBy(size => size.Order).ThenBy(size => size.Id).ToArray();
        var colors = dto.Colors.Select(MapColor).ToArray();
        return new CatalogReferences(types, sizes, colors);
    }

    public async Task<VersionedResource<CatalogColorRef>> GetColorAsync(
        int colorId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<ColorDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = string.Create(CultureInfo.InvariantCulture, $"api/v1/admin/colors/{colorId}"),
            RouteTemplate = "/api/v1/admin/colors/{colorId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogColorRef>(MapColor(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogColorRef>> CreateColorAsync(
        ColorInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new ColorInputDto(input.Name, input.Hex);
        var response = await api.SendAsync<ColorDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/colors",
            RouteTemplate = "/api/v1/admin/colors",
            ExpectedStatuses = CreatedOnly,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogColorRef>(MapColor(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogColorRef>> EditColorAsync(
        int colorId,
        string ifMatch,
        ColorInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new ColorInputDto(input.Name, input.Hex);
        var response = await api.SendAsync<ColorDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = string.Create(CultureInfo.InvariantCulture, $"api/v1/admin/colors/{colorId}"),
            RouteTemplate = "/api/v1/admin/colors/{colorId}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogColorRef>(MapColor(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogTypeRef>> GetTypeAsync(
        int typeId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<TypeDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = string.Create(CultureInfo.InvariantCulture, $"api/v1/admin/types/{typeId}"),
            RouteTemplate = "/api/v1/admin/types/{typeId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogTypeRef>(MapType(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogTypeRef>> CreateTypeAsync(
        GarmentTypeInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new GarmentTypeInputDto(input.Name);
        var response = await api.SendAsync<TypeDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/types",
            RouteTemplate = "/api/v1/admin/types",
            ExpectedStatuses = CreatedOnly,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogTypeRef>(MapType(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogTypeRef>> EditTypeAsync(
        int typeId,
        string ifMatch,
        GarmentTypeInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new GarmentTypeInputDto(input.Name);
        var response = await api.SendAsync<TypeDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = string.Create(CultureInfo.InvariantCulture, $"api/v1/admin/types/{typeId}"),
            RouteTemplate = "/api/v1/admin/types/{typeId}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogTypeRef>(MapType(response.Value), RequireETag(response));
    }

    public async Task<PagedResult<CatalogProduct>> ListProductsAsync(
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildCursorQuery(limit, after);
        var response = await api.SendAsync<PageViewDto<ProductViewDto>>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/products{query}",
            RouteTemplate = "/api/v1/admin/products",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        if (dto.Items is null)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return new PagedResult<CatalogProduct>(dto.Items.Select(MapProduct).ToArray(), dto.NextCursor);
    }

    public async Task<VersionedResource<CatalogProduct>> GetProductAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<ProductViewDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/products/{productId:D}",
            RouteTemplate = "/api/v1/admin/products/{productId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogProduct>(MapProduct(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogProduct>> CreateProductAsync(
        CreateProductInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new CreateProductRequestDto(input.TypeId, input.Name, input.Description);
        var response = await api.SendAsync<ProductViewDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/products",
            RouteTemplate = "/api/v1/admin/products",
            ExpectedStatuses = CreatedOnly,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogProduct>(MapProduct(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogProduct>> EditProductAsync(
        Guid productId,
        string ifMatch,
        EditProductInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new EditProductRequestDto(
            input.TypeId,
            input.Name,
            input.Description,
            FormatStatus(input.Status));
        var response = await api.SendAsync<ProductViewDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = $"api/v1/admin/products/{productId:D}",
            RouteTemplate = "/api/v1/admin/products/{productId}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogProduct>(MapProduct(response.Value), RequireETag(response));
    }

    public async Task<PagedResult<CatalogVariant>> ListVariantsAsync(
        Guid productId,
        int limit = 20,
        Guid? after = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildCursorQuery(limit, after);
        var response = await api.SendAsync<PageViewDto<VariantViewDto>>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/products/{productId:D}/variants{query}",
            RouteTemplate = "/api/v1/admin/products/{productId}/variants",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        if (dto.Items is null)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return new PagedResult<CatalogVariant>(dto.Items.Select(MapVariant).ToArray(), dto.NextCursor);
    }

    public async Task<VersionedResource<CatalogVariant>> GetVariantAsync(
        Guid productId,
        Guid variantId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<VariantViewDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/products/{productId:D}/variants/{variantId:D}",
            RouteTemplate = "/api/v1/admin/products/{productId}/variants/{variantId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogVariant>(MapVariant(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogVariant>> CreateVariantAsync(
        Guid productId,
        CreateVariantInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new CreateVariantRequestDto(input.SizeId, input.ColorId, input.Sku, input.BasePriceCents);
        var response = await api.SendAsync<VariantViewDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/products/{productId:D}/variants",
            RouteTemplate = "/api/v1/admin/products/{productId}/variants",
            ExpectedStatuses = CreatedOnly,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogVariant>(MapVariant(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<CatalogVariant>> EditVariantAsync(
        Guid productId,
        Guid variantId,
        string ifMatch,
        EditVariantInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new EditVariantRequestDto(input.BasePriceCents, FormatStatus(input.Status));
        var response = await api.SendAsync<VariantViewDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = $"api/v1/admin/products/{productId:D}/variants/{variantId:D}",
            RouteTemplate = "/api/v1/admin/products/{productId}/variants/{variantId}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<CatalogVariant>(MapVariant(response.Value), RequireETag(response));
    }

    public async Task<InventoryBalance> GetInventoryBalanceAsync(
        Guid variantId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<BalanceDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/variants/{variantId:D}/inventory",
            RouteTemplate = "/api/v1/admin/variants/{variantId}/inventory",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return MapBalance(response.Value);
    }

    public async Task<InventoryAdjustmentResult> AdjustInventoryAsync(
        Guid variantId,
        Guid idempotencyKey,
        InventoryAdjustmentInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new AdjustmentInputDto(input.QuantityDelta, input.Reason);
        var response = await api.SendAsync<MovementDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/variants/{variantId:D}/inventory/adjustments",
            RouteTemplate = "/api/v1/admin/variants/{variantId}/inventory/adjustments",
            ExpectedStatuses = CreatedOnly,
            IdempotencyKey = idempotencyKey,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return new InventoryAdjustmentResult(
            MapMovement(response.Value),
            response.IdempotencyReplayed,
            response.Location);
    }

    public async Task<VersionedHistory<InventoryMovement>> ListInventoryMovementsAsync(
        Guid variantId,
        int afterVersion = 0,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"?afterVersion={afterVersion}&limit={limit}");
        var response = await api.SendAsync<HistoryDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/variants/{variantId:D}/inventory/movements{query}",
            RouteTemplate = "/api/v1/admin/variants/{variantId}/inventory/movements",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        if (dto.Items is null)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return new VersionedHistory<InventoryMovement>(dto.Items.Select(MapMovement).ToArray(), dto.NextAfterVersion);
    }

    public async Task<InventoryMovement> GetInventoryMovementAsync(
        Guid variantId,
        Guid movementId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<MovementDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/variants/{variantId:D}/inventory/movements/{movementId:D}",
            RouteTemplate = "/api/v1/admin/variants/{variantId}/inventory/movements/{movementId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return MapMovement(response.Value);
    }

    public async Task<VersionedResource<ProductPhoto>?> GetPhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        var sideSegment = FormatSide(side);
        try
        {
            var response = await api.SendAsync<PhotoViewDto>(new ApiRequest
            {
                Method = HttpMethod.Get,
                RelativeUri = string.Create(CultureInfo.InvariantCulture,
                    $"api/v1/admin/products/{productId:D}/colors/{colorId}/photos/{sideSegment}"),
                RouteTemplate = "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}",
                ExpectedStatuses = OkOnly
            }, cancellationToken).ConfigureAwait(false);

            return new VersionedResource<ProductPhoto>(MapPhoto(response.Value), RequireETag(response));
        }
        catch (ApiException error) when (error.Status == 404)
        {
            return null;
        }
    }

    public async Task<VersionedResource<ProductPhoto>> CreatePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        var sideSegment = FormatSide(side);
        var response = await api.SendAsync<PhotoViewDto>(new ApiRequest
        {
            Method = HttpMethod.Put,
            RelativeUri = string.Create(CultureInfo.InvariantCulture,
                $"api/v1/admin/products/{productId:D}/colors/{colorId}/photos/{sideSegment}"),
            RouteTemplate = "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}",
            ExpectedStatuses = CreatedOnly,
            IfNoneMatch = "*",
            Timeout = PhotoUploadTimeout,
            ContentFactory = () => BuildPhotoMultipart(fileName, contentType, content)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<ProductPhoto>(MapPhoto(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<ProductPhoto>> ReplacePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        var sideSegment = FormatSide(side);
        var response = await api.SendAsync<PhotoViewDto>(new ApiRequest
        {
            Method = HttpMethod.Put,
            RelativeUri = string.Create(CultureInfo.InvariantCulture,
                $"api/v1/admin/products/{productId:D}/colors/{colorId}/photos/{sideSegment}"),
            RouteTemplate = "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            Timeout = PhotoUploadTimeout,
            ContentFactory = () => BuildPhotoMultipart(fileName, contentType, content)
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<ProductPhoto>(MapPhoto(response.Value), RequireETag(response));
    }

    public async Task<VersionedResource<ProductPhoto>> RetirePhotoAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        var sideSegment = FormatSide(side);
        var response = await api.SendAsync<PhotoViewDto>(new ApiRequest
        {
            Method = HttpMethod.Delete,
            RelativeUri = string.Create(CultureInfo.InvariantCulture,
                $"api/v1/admin/products/{productId:D}/colors/{colorId}/photos/{sideSegment}"),
            RouteTemplate = "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch
        }, cancellationToken).ConfigureAwait(false);

        return new VersionedResource<ProductPhoto>(MapPhoto(response.Value), RequireETag(response));
    }

    public async Task<PhotoLinks> CreatePhotoLinksAsync(
        Guid productId,
        int colorId,
        PhotoSide side,
        CancellationToken cancellationToken = default)
    {
        var sideSegment = FormatSide(side);
        var response = await api.SendAsync<LinksDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = string.Create(CultureInfo.InvariantCulture,
                $"api/v1/admin/products/{productId:D}/colors/{colorId}/photos/{sideSegment}/links"),
            RouteTemplate = "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}/links",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        var imageUrl = ParseHttpsUri(dto.ImageUrl);
        var thumbnailUrl = ParseHttpsUri(dto.ThumbnailUrl);
        if (dto.ExpiresAt == default)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return new PhotoLinks(imageUrl, thumbnailUrl, dto.ExpiresAt);
    }

    private static MultipartFormDataContent BuildPhotoMultipart(string fileName, string contentType, byte[] content)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(content);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);
        return form;
    }

    private static string BuildCursorQuery(int limit, Guid? after) =>
        after is { } cursor
            ? string.Create(CultureInfo.InvariantCulture, $"?limit={limit}&after={cursor:D}")
            : string.Create(CultureInfo.InvariantCulture, $"?limit={limit}");

    private static string RequireETag<T>(ApiResponse<T> response)
    {
        if (!EntityTagHeaderValue.TryParse(response.ETag, out var etag) || etag.IsWeak)
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return response.ETag;
    }

    private static CatalogTypeRef MapType(TypeDto dto)
    {
        if (dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.Name))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new CatalogTypeRef(dto.Id, dto.Name);
    }

    private static CatalogSizeRef MapSize(SizeDto dto)
    {
        if (dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.Code))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new CatalogSizeRef(dto.Id, dto.Code, dto.Order);
    }

    private static CatalogColorRef MapColor(ColorDto dto)
    {
        if (dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.Hex))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new CatalogColorRef(dto.Id, dto.Name, dto.Hex);
    }

    private static CatalogProduct MapProduct(ProductViewDto dto)
    {
        if (dto.Id == Guid.Empty || dto.TypeId <= 0 || string.IsNullOrWhiteSpace(dto.Name))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new CatalogProduct(dto.Id, dto.TypeId, dto.Name, dto.Description, ParseStatus(dto.Status));
    }

    private static CatalogVariant MapVariant(VariantViewDto dto)
    {
        if (dto.Id == Guid.Empty || dto.ProductId == Guid.Empty || dto.SizeId <= 0 || dto.ColorId <= 0
            || string.IsNullOrWhiteSpace(dto.Sku) || dto.BasePriceCents <= 0
            || string.IsNullOrWhiteSpace(dto.Currency))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new CatalogVariant(
            dto.Id,
            dto.ProductId,
            dto.SizeId,
            dto.ColorId,
            dto.Sku,
            dto.BasePriceCents,
            dto.Currency,
            ParseStatus(dto.Status));
    }

    private static InventoryBalance MapBalance(BalanceDto dto)
    {
        if (dto.VariantId == Guid.Empty || dto.PhysicalQuantity < 0 || dto.ReservedQuantity < 0 || dto.Version < 0)
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new InventoryBalance(
            dto.VariantId,
            dto.PhysicalQuantity,
            dto.ReservedQuantity,
            dto.AvailableQuantity,
            dto.Version);
    }

    private static InventoryMovement MapMovement(MovementDto dto)
    {
        if (dto.Id == Guid.Empty || dto.VariantId == Guid.Empty || string.IsNullOrWhiteSpace(dto.Type)
            || dto.CreatedAt == default)
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new InventoryMovement(
            dto.Id,
            dto.VariantId,
            dto.InventoryVersion,
            dto.Type,
            dto.QuantityDelta,
            dto.PhysicalBefore,
            dto.PhysicalAfter,
            dto.ReservedQuantity,
            dto.AvailableQuantity,
            dto.Reason,
            dto.ActorRef,
            dto.CreatedAt);
    }

    private static ProductPhoto MapPhoto(PhotoViewDto dto)
    {
        if (dto.Id == Guid.Empty || dto.ProductId == Guid.Empty || dto.ColorId <= 0)
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new ProductPhoto(dto.Id, dto.ProductId, dto.ColorId, ParseSide(dto.Side), dto.Active);
    }

    private static CatalogStatus ParseStatus(string value) => value switch
    {
        "DRAFT" => CatalogStatus.Draft,
        "PUBLISHED" => CatalogStatus.Published,
        "RETIRED" => CatalogStatus.Retired,
        _ => throw new ApiException("INVALID_RESPONSE")
    };

    private static string FormatStatus(CatalogStatus status) => status switch
    {
        CatalogStatus.Draft => "DRAFT",
        CatalogStatus.Published => "PUBLISHED",
        CatalogStatus.Retired => "RETIRED",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    private static PhotoSide ParseSide(string value) => value switch
    {
        "FRONT" => PhotoSide.Front,
        "BACK" => PhotoSide.Back,
        _ => throw new ApiException("INVALID_RESPONSE")
    };

    private static string FormatSide(PhotoSide side) => side switch
    {
        PhotoSide.Front => "FRONT",
        PhotoSide.Back => "BACK",
        _ => throw new ArgumentOutOfRangeException(nameof(side))
    };

    private static Uri ParseHttpsUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return uri;
    }
}
