using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.Business.Orders;

public interface IOrdersClient
{
    Task<IndexedPage<OrderSummary>> ListOrdersAsync(
        string? status = null,
        int page = OrdersValidation.MinPage,
        int size = OrdersValidation.DefaultPageSize,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<OrderDetail>> GetOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default);

    Task<OrderManufacturing> GetLineManufacturingAsync(
        Guid orderId,
        Guid lineId,
        CancellationToken cancellationToken = default);

    Task<OrderArtifactDownload> GetArtifactDownloadAsync(
        Guid orderId,
        Guid lineId,
        Guid artifactId,
        CancellationToken cancellationToken = default);
}
