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
        if (dto.Orders is null || dto.Page is not >= 0 || dto.Size is not >= 1 || dto.Total is not >= 0)
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        var items = dto.Orders.Select(item => MapSummary(item, statusCode)).ToArray();
        return new IndexedPage<OrderSummary>(items, dto.Page.Value, dto.Size.Value, dto.Total.Value);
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

    private static OrderSummary MapSummary(OrderSummaryDto dto, int statusCode)
    {
        if (dto.OrderId is not { } orderId || orderId == Guid.Empty
            || string.IsNullOrWhiteSpace(dto.Folio)
            || string.IsNullOrWhiteSpace(dto.Status)
            || dto.TotalCents is not >= 0
            || string.IsNullOrWhiteSpace(dto.Currency)
            || dto.CreatedAt is not { } createdAt
            || dto.Version is not >= 0)
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        return new OrderSummary(
            orderId,
            dto.Folio.Trim(),
            dto.Status.Trim(),
            dto.TotalCents.Value,
            dto.Currency.Trim(),
            createdAt,
            dto.Version.Value,
            dto.ProductionPending);
    }

    private static OrderDetail MapDetail(OrderDetailDto dto, int statusCode)
    {
        if (dto.OrderId is not { } orderId || orderId == Guid.Empty
            || string.IsNullOrWhiteSpace(dto.Folio)
            || string.IsNullOrWhiteSpace(dto.Status)
            || string.IsNullOrWhiteSpace(dto.SagaStep)
            || dto.Version is not >= 0
            || dto.MerchandiseCents is not >= 0
            || dto.TotalCents is not >= 0
            || string.IsNullOrWhiteSpace(dto.Currency)
            || dto.CreatedAt is not { } createdAt
            || dto.Contact is null
            || dto.Delivery is null
            || dto.Lines is null)
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        var contact = MapContact(dto.Contact, statusCode);
        var delivery = MapDelivery(dto.Delivery, statusCode);
        var production = MapProduction(dto.Production);
        var shipment = dto.Shipment is null ? null : MapShipment(dto.Shipment, statusCode);
        var lines = dto.Lines.Select(line => MapLine(line, statusCode)).ToArray();

        return new OrderDetail(
            orderId,
            dto.Folio.Trim(),
            dto.Status.Trim(),
            string.IsNullOrWhiteSpace(dto.PaymentStatus) ? null : dto.PaymentStatus.Trim(),
            dto.SagaStep.Trim(),
            dto.CancellationPending,
            dto.ProductionPending,
            dto.Version.Value,
            dto.MerchandiseCents.Value,
            dto.TotalCents.Value,
            dto.Currency.Trim(),
            createdAt,
            contact,
            delivery,
            production,
            shipment,
            dto.PaymentId,
            lines);
    }

    private static OrderContact MapContact(OrderContactDto dto, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(dto.Name)
            || string.IsNullOrWhiteSpace(dto.Phone)
            || string.IsNullOrWhiteSpace(dto.Email))
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        return new OrderContact(dto.Name.Trim(), dto.Phone.Trim(), dto.Email.Trim());
    }

    private static OrderDeliveryTerms MapDelivery(OrderDeliveryTermsDto dto, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(dto.Mode) || dto.ShippingCents is not >= 0)
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        var address = dto.Address is null ? null : MapAddress(dto.Address, statusCode);
        return new OrderDeliveryTerms(dto.Mode.Trim(), dto.ShippingCents.Value, address);
    }

    private static OrderShippingAddress MapAddress(OrderShippingAddressDto dto, int statusCode)
    {
        if (dto.AddressId is not { } addressId || addressId == Guid.Empty
            || string.IsNullOrWhiteSpace(dto.Street)
            || string.IsNullOrWhiteSpace(dto.ExteriorNumber)
            || string.IsNullOrWhiteSpace(dto.Neighborhood)
            || string.IsNullOrWhiteSpace(dto.Municipality)
            || string.IsNullOrWhiteSpace(dto.State)
            || string.IsNullOrWhiteSpace(dto.PostalCode)
            || string.IsNullOrWhiteSpace(dto.Country))
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        return new OrderShippingAddress(
            addressId,
            string.IsNullOrWhiteSpace(dto.Recipient) ? null : dto.Recipient.Trim(),
            dto.Street.Trim(),
            dto.ExteriorNumber.Trim(),
            string.IsNullOrWhiteSpace(dto.InteriorNumber) ? null : dto.InteriorNumber.Trim(),
            dto.Neighborhood.Trim(),
            dto.Municipality.Trim(),
            dto.State.Trim(),
            dto.PostalCode.Trim(),
            dto.Country.Trim(),
            string.IsNullOrWhiteSpace(dto.Revision) ? null : dto.Revision.Trim());
    }

    private static OrderProductionProgress MapProduction(OrderProductionProgressDto? dto) =>
        new(dto?.RequestedAt, dto?.StartedAt, dto?.ReadyAt, dto?.DeliveredAt);

    private static OrderShipmentProgress MapShipment(OrderShipmentProgressDto dto, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(dto.State))
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        return new OrderShipmentProgress(
            dto.State.Trim(),
            string.IsNullOrWhiteSpace(dto.Carrier) ? null : dto.Carrier.Trim(),
            string.IsNullOrWhiteSpace(dto.TrackingNumber) ? null : dto.TrackingNumber.Trim(),
            dto.DispatchedAt,
            dto.DeliveredAt);
    }

    private static OrderLineItem MapLine(OrderLineDto dto, int statusCode)
    {
        if (dto.LineId is not { } lineId || lineId == Guid.Empty
            || dto.ProductId is not { } productId || productId == Guid.Empty
            || dto.VariantId is not { } variantId || variantId == Guid.Empty
            || string.IsNullOrWhiteSpace(dto.ProductName)
            || string.IsNullOrWhiteSpace(dto.Type)
            || string.IsNullOrWhiteSpace(dto.Size)
            || string.IsNullOrWhiteSpace(dto.Color)
            || dto.Quantity is not > 0
            || dto.BaseUnitPriceCents is not >= 0
            || dto.CustomizationUnitPriceCents is not >= 0
            || dto.LineTotalCents is not >= 0)
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }

        return new OrderLineItem(
            lineId,
            productId,
            variantId,
            dto.SourceDesignId,
            dto.FrozenDesignId,
            dto.DesignVersion,
            dto.ProductName.Trim(),
            dto.Type.Trim(),
            dto.Size.Trim(),
            dto.Color.Trim(),
            dto.Quantity.Value,
            dto.BaseUnitPriceCents.Value,
            dto.CustomizationUnitPriceCents.Value,
            dto.LineTotalCents.Value);
    }

    private static string RequireETag<T>(ApiResponse<T> response)
    {
        if (string.IsNullOrWhiteSpace(response.ETag))
        {
            throw new ApiException("INVALID_RESPONSE", (int)response.StatusCode);
        }
        return response.ETag;
    }
}
