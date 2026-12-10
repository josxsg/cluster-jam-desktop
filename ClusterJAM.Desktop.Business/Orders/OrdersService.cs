using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Business.Orders;

public sealed class OrdersService(
    IOrdersClient client,
    IMediaDownloader? mediaDownloader = null,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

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

    public Task<OrderManufacturing> GetLineManufacturingAsync(
        Guid orderId,
        Guid lineId,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        OrdersValidation.ValidateLineId(lineId);
        return client.GetLineManufacturingAsync(orderId, lineId, cancellationToken);
    }

    public async Task<byte[]> DownloadArtifactAsync(
        Guid orderId,
        Guid lineId,
        Guid artifactId,
        int maxBytes = OrdersValidation.MaxArtifactDownloadBytes,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        OrdersValidation.ValidateLineId(lineId);
        OrdersValidation.ValidateArtifactId(artifactId);

        if (mediaDownloader is null)
        {
            throw new InvalidOperationException("No se configuró el cliente seguro de descarga de medios.");
        }

        var boundedMaxBytes = Math.Clamp(maxBytes, 1, OrdersValidation.MaxArtifactDownloadBytes);
        var link = await GetActiveDownloadLinkAsync(orderId, lineId, artifactId, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            return await mediaDownloader.DownloadAsync(link.DownloadUrl, boundedMaxBytes, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ApiException error) when (error.Status is 401 or 403)
        {
            var refreshedLink = await GetActiveDownloadLinkAsync(orderId, lineId, artifactId, cancellationToken)
                .ConfigureAwait(false);
            try
            {
                return await mediaDownloader.DownloadAsync(refreshedLink.DownloadUrl, boundedMaxBytes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ApiException retryError) when (retryError.Status is 401 or 403)
            {
                throw new ApiException("ARTIFACT_LINK_EXPIRED", 410);
            }
        }
    }

    private async Task<OrderArtifactDownload> GetActiveDownloadLinkAsync(
        Guid orderId,
        Guid lineId,
        Guid artifactId,
        CancellationToken cancellationToken)
    {
        var link = await client.GetArtifactDownloadAsync(orderId, lineId, artifactId, cancellationToken)
            .ConfigureAwait(false);
        if (link.ExpiresAt <= _timeProvider.GetUtcNow())
        {
            link = await client.GetArtifactDownloadAsync(orderId, lineId, artifactId, cancellationToken)
                .ConfigureAwait(false);
            if (link.ExpiresAt <= _timeProvider.GetUtcNow())
            {
                throw new ApiException("ARTIFACT_LINK_EXPIRED", 410);
            }
        }
        return link;
    }

    public Task<OrderStatusChangeResult> ChangeOrderStatusAsync(
        Guid orderId,
        string ifMatch,
        string targetStatus,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        var normalizedIfMatch = OrdersValidation.ValidateIfMatch(ifMatch);
        var normalizedStatus = OrdersValidation.ValidateFulfillmentTargetStatus(targetStatus);
        return client.ChangeOrderStatusAsync(orderId, normalizedIfMatch, normalizedStatus, cancellationToken);
    }

    public Task<VersionedResource<OrderDetail>> DispatchShipmentAsync(
        Guid orderId,
        string ifMatch,
        string carrier,
        string trackingNumber,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        var normalizedIfMatch = OrdersValidation.ValidateIfMatch(ifMatch);
        var input = new ShipmentDispatchInput(
            OrdersValidation.ValidateCarrier(carrier),
            OrdersValidation.ValidateTrackingNumber(trackingNumber));
        return client.DispatchShipmentAsync(orderId, normalizedIfMatch, input, cancellationToken);
    }

    public Task<VersionedResource<OrderDetail>> ConfirmShipmentDeliveryAsync(
        Guid orderId,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        OrdersValidation.ValidateOrderId(orderId);
        var normalizedIfMatch = OrdersValidation.ValidateIfMatch(ifMatch);
        return client.ConfirmShipmentDeliveryAsync(orderId, normalizedIfMatch, cancellationToken);
    }
}
