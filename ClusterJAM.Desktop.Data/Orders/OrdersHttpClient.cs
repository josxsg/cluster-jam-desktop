using System.Globalization;
using System.Net;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Orders;

public sealed class OrdersHttpClient(AuthenticatedApiExecutor api) : IOrdersClient
{
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];
    private static readonly HttpStatusCode[] OkOrAccepted = [HttpStatusCode.OK, HttpStatusCode.Accepted];

    public async Task<IndexedPage<OrderSummary>> ListOrdersAsync(
        string? status = null,
        int page = OrdersValidation.MinPage,
        int size = OrdersValidation.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var query = BuildListQuery(status, page, size);
        var response = await api.SendAsync<OrderPageDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/orders{query}",
            RouteTemplate = "/api/v1/admin/orders",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var statusCode = (int)response.StatusCode;
        var dto = response.Value;
        var orders = RequireValue(dto.Orders, statusCode);
        var pageNumber = RequireNonNegative(dto.Page, statusCode);
        var pageSize = RequirePositive(dto.Size, statusCode);
        var total = RequireNonNegative(dto.Total, statusCode);

        var items = orders.Select(item => MapSummary(item, statusCode)).ToArray();
        return new IndexedPage<OrderSummary>(items, pageNumber, pageSize, total);
    }

    public async Task<VersionedResource<OrderDetail>> GetOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderDetailDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}",
            RouteTemplate = "/api/v1/admin/orders/{orderId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var detail = MapDetail(response.Value, (int)response.StatusCode);
        return new VersionedResource<OrderDetail>(detail, RequireETag(response));
    }

    public async Task<OrderManufacturing> GetLineManufacturingAsync(
        Guid orderId,
        Guid lineId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderManufacturingDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}/lines/{lineId:D}/manufacturing",
            RouteTemplate = "/api/v1/admin/orders/{orderId}/lines/{lineId}/manufacturing",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return MapManufacturing(response.Value, (int)response.StatusCode);
    }

    public async Task<OrderArtifactDownload> GetArtifactDownloadAsync(
        Guid orderId,
        Guid lineId,
        Guid artifactId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderArtifactDownloadDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}/lines/{lineId:D}/artifacts/{artifactId:D}/download",
            RouteTemplate = "/api/v1/admin/orders/{orderId}/lines/{lineId}/artifacts/{artifactId}/download",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var statusCode = (int)response.StatusCode;
        var dto = response.Value;
        return new OrderArtifactDownload(
            RequireGuid(dto.ArtifactId, statusCode),
            RequireHttpsUri(dto.DownloadUrl, statusCode),
            RequireTimestamp(dto.ExpiresAt, statusCode));
    }

    public async Task<OrderStatusChangeResult> ChangeOrderStatusAsync(
        Guid orderId,
        string ifMatch,
        string targetStatus,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderDetailDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}/status",
            RouteTemplate = "/api/v1/admin/orders/{orderId}/status",
            ExpectedStatuses = OkOrAccepted,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(new ProductionStatusRequestDto(targetStatus))
        }, cancellationToken).ConfigureAwait(false);

        var detail = MapDetail(response.Value, (int)response.StatusCode);
        return new OrderStatusChangeResult(
            detail,
            RequireETag(response),
            response.StatusCode == HttpStatusCode.Accepted);
    }

    public async Task<VersionedResource<OrderDetail>> DispatchShipmentAsync(
        Guid orderId,
        string ifMatch,
        ShipmentDispatchInput input,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderDetailDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}/shipment",
            RouteTemplate = "/api/v1/admin/orders/{orderId}/shipment",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(new ShipmentDispatchRequestDto(input.Carrier, input.TrackingNumber))
        }, cancellationToken).ConfigureAwait(false);

        var detail = MapDetail(response.Value, (int)response.StatusCode);
        return new VersionedResource<OrderDetail>(detail, RequireETag(response));
    }

    public async Task<VersionedResource<OrderDetail>> ConfirmShipmentDeliveryAsync(
        Guid orderId,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<OrderDetailDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/orders/{orderId:D}/shipment/delivery",
            RouteTemplate = "/api/v1/admin/orders/{orderId}/shipment/delivery",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(new ShipmentDeliveryRequestDto())
        }, cancellationToken).ConfigureAwait(false);

        var detail = MapDetail(response.Value, (int)response.StatusCode);
        return new VersionedResource<OrderDetail>(detail, RequireETag(response));
    }

    private static string BuildListQuery(string? status, int page, int size)
    {
        var parameters = new List<string>(3)
        {
            string.Create(CultureInfo.InvariantCulture, $"page={page}"),
            string.Create(CultureInfo.InvariantCulture, $"size={size}")
        };
        if (!string.IsNullOrWhiteSpace(status))
        {
            parameters.Add($"status={Uri.EscapeDataString(status.Trim())}");
        }
        return "?" + string.Join("&", parameters);
    }

    private static OrderSummary MapSummary(OrderSummaryDto dto, int statusCode) =>
        new(
            RequireGuid(dto.OrderId, statusCode),
            RequireText(dto.Folio, statusCode),
            RequireText(dto.Status, statusCode),
            RequireNonNegative(dto.TotalCents, statusCode),
            RequireText(dto.Currency, statusCode),
            RequireTimestamp(dto.CreatedAt, statusCode),
            RequireNonNegative(dto.Version, statusCode),
            dto.ProductionPending);

    private static OrderDetail MapDetail(OrderDetailDto dto, int statusCode)
    {
        var contact = MapContact(RequireValue(dto.Contact, statusCode), statusCode);
        var delivery = MapDelivery(RequireValue(dto.Delivery, statusCode), statusCode);
        var production = MapProduction(dto.Production);
        var shipment = dto.Shipment is null ? null : MapShipment(dto.Shipment, statusCode);
        var lines = RequireValue(dto.Lines, statusCode).Select(line => MapLine(line, statusCode)).ToArray();

        return new OrderDetail(
            RequireGuid(dto.OrderId, statusCode),
            RequireText(dto.Folio, statusCode),
            RequireText(dto.Status, statusCode),
            NormalizeOptional(dto.PaymentStatus),
            RequireText(dto.SagaStep, statusCode),
            dto.CancellationPending,
            dto.ProductionPending,
            RequireNonNegative(dto.Version, statusCode),
            RequireNonNegative(dto.MerchandiseCents, statusCode),
            RequireNonNegative(dto.TotalCents, statusCode),
            RequireText(dto.Currency, statusCode),
            RequireTimestamp(dto.CreatedAt, statusCode),
            contact,
            delivery,
            production,
            shipment,
            dto.PaymentId,
            lines);
    }

    private static OrderContact MapContact(OrderContactDto dto, int statusCode) =>
        new(
            RequireText(dto.Name, statusCode),
            RequireText(dto.Phone, statusCode),
            RequireText(dto.Email, statusCode));

    private static OrderDeliveryTerms MapDelivery(OrderDeliveryTermsDto dto, int statusCode)
    {
        var address = dto.Address is null ? null : MapAddress(dto.Address, statusCode);
        return new OrderDeliveryTerms(
            RequireText(dto.Mode, statusCode),
            RequireNonNegative(dto.ShippingCents, statusCode),
            address);
    }

    private static OrderShippingAddress MapAddress(OrderShippingAddressDto dto, int statusCode) =>
        new(
            RequireGuid(dto.AddressId, statusCode),
            NormalizeOptional(dto.Recipient),
            RequireText(dto.Street, statusCode),
            RequireText(dto.ExteriorNumber, statusCode),
            NormalizeOptional(dto.InteriorNumber),
            RequireText(dto.Neighborhood, statusCode),
            RequireText(dto.Municipality, statusCode),
            RequireText(dto.State, statusCode),
            RequireText(dto.PostalCode, statusCode),
            RequireText(dto.Country, statusCode),
            NormalizeOptional(dto.Revision));

    private static OrderProductionProgress MapProduction(OrderProductionProgressDto? dto) =>
        new(dto?.RequestedAt, dto?.StartedAt, dto?.ReadyAt, dto?.DeliveredAt);

    private static OrderShipmentProgress MapShipment(OrderShipmentProgressDto dto, int statusCode) =>
        new(
            RequireText(dto.State, statusCode),
            NormalizeOptional(dto.Carrier),
            NormalizeOptional(dto.TrackingNumber),
            dto.DispatchedAt,
            dto.DeliveredAt);

    private static OrderLineItem MapLine(OrderLineDto dto, int statusCode) =>
        new(
            RequireGuid(dto.LineId, statusCode),
            RequireGuid(dto.ProductId, statusCode),
            RequireGuid(dto.VariantId, statusCode),
            dto.SourceDesignId,
            dto.FrozenDesignId,
            dto.DesignVersion,
            RequireText(dto.ProductName, statusCode),
            RequireText(dto.Type, statusCode),
            RequireText(dto.Size, statusCode),
            RequireText(dto.Color, statusCode),
            RequirePositive(dto.Quantity, statusCode),
            RequireNonNegative(dto.BaseUnitPriceCents, statusCode),
            RequireNonNegative(dto.CustomizationUnitPriceCents, statusCode),
            RequireNonNegative(dto.LineTotalCents, statusCode));

    private static OrderManufacturing MapManufacturing(OrderManufacturingDto dto, int statusCode) =>
        new(
            RequireGuid(dto.OrderId, statusCode),
            RequireGuid(dto.LineId, statusCode),
            RequireGuid(dto.DesignId, statusCode),
            RequirePositive(dto.DesignVersion, statusCode),
            RequireText(dto.DesignRevision, statusCode),
            RequireValue(dto.Previews, statusCode).Select(item => MapPreview(item, statusCode)).ToArray(),
            RequireValue(dto.Originals, statusCode).Select(item => MapOriginal(item, statusCode)).ToArray(),
            RequireValue(dto.Applications, statusCode).Select(item => MapApplication(item, statusCode)).ToArray());

    private static OrderArtifactOriginal MapOriginal(OrderOriginalDto dto, int statusCode) =>
        new(
            RequireGuid(dto.ArtifactId, statusCode),
            RequireText(dto.MimeType, statusCode),
            RequirePositive(dto.SizeBytes, statusCode),
            RequirePositive(dto.WidthPx, statusCode),
            RequirePositive(dto.HeightPx, statusCode));

    private static OrderArtifactPreview MapPreview(OrderPreviewDto dto, int statusCode) =>
        new(
            RequireGuid(dto.ArtifactId, statusCode),
            RequireText(dto.Face, statusCode),
            RequireText(dto.MimeType, statusCode),
            RequirePositive(dto.SizeBytes, statusCode),
            RequirePositive(dto.WidthPx, statusCode),
            RequirePositive(dto.HeightPx, statusCode));

    private static OrderManufacturingApplication MapApplication(
        OrderManufacturingApplicationDto dto,
        int statusCode) =>
        new(
            RequireGuid(dto.ApplicationId, statusCode),
            RequireText(dto.Face, statusCode),
            RequireText(dto.ZoneCode, statusCode),
            RequireNonNegative(dto.XMm, statusCode),
            RequireNonNegative(dto.YMm, statusCode),
            RequirePositive(dto.WidthMm, statusCode),
            RequirePositive(dto.HeightMm, statusCode),
            RequireGuid(dto.OriginalArtifactId, statusCode));

    private static T RequireValue<T>(T? value, int statusCode) where T : class =>
        value ?? throw new ApiException("INVALID_RESPONSE", statusCode);

    private static Guid RequireGuid(Guid? value, int statusCode) =>
        value is { } guid && guid != Guid.Empty
            ? guid
            : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static string RequireText(string? value, int statusCode) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ApiException("INVALID_RESPONSE", statusCode)
            : value.Trim();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int RequireNonNegative(int? value, int statusCode) =>
        value is >= 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static long RequireNonNegative(long? value, int statusCode) =>
        value is >= 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static int RequirePositive(int? value, int statusCode) =>
        value is > 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static long RequirePositive(long? value, int statusCode) =>
        value is > 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static decimal RequireNonNegative(decimal? value, int statusCode) =>
        value is >= 0m ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static decimal RequirePositive(decimal? value, int statusCode) =>
        value is > 0m ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static Uri RequireHttpsUri(string? value, int statusCode)
    {
        var text = RequireText(value, statusCode);
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }
        return uri;
    }

    private static DateTimeOffset RequireTimestamp(DateTimeOffset? value, int statusCode) =>
        value ?? throw new ApiException("INVALID_RESPONSE", statusCode);

    private static string RequireETag<T>(ApiResponse<T> response) =>
        RequireText(response.ETag, (int)response.StatusCode);
}
