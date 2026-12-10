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

    Task<OrderStatusChangeResult> ChangeOrderStatusAsync(
        Guid orderId,
        string ifMatch,
        string targetStatus,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<OrderDetail>> DispatchShipmentAsync(
        Guid orderId,
        string ifMatch,
        ShipmentDispatchInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<OrderDetail>> ConfirmShipmentDeliveryAsync(
        Guid orderId,
        string ifMatch,
        CancellationToken cancellationToken = default);
}
