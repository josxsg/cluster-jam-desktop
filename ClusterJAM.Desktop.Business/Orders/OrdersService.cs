using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.Business.Orders;

public sealed class OrdersService(IOrdersClient client)
{
    public Task<IndexedPage<OrderSummary>> ListOrdersAsync(
        string? status = null,
        int page = OrdersValidation.MinPage,
        int size = OrdersValidation.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var normalizedStatus = OrdersValidation.NormalizeStatusFilter(status);
        OrdersValidation.ValidatePageBounds(page, size);
        return client.ListOrdersAsync(normalizedStatus, page, size, cancellationToken);
    }

    public Task<VersionedResource<OrderDetail>> GetOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        return client.GetOrderAsync(orderId, cancellationToken);
    }
}
