using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class OrdersServiceTests
{
    [Fact]
    public async Task ListOrdersNormalizesValidStatusAndDelegates()
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        var result = await service.ListOrdersAsync(" confirmado ", page: 2, size: 15);

        Assert.Single(result.Items);
        var call = Assert.Single(fake.ListCalls);
        Assert.Equal(OrderStatus.Confirmed, call.Status);
        Assert.Equal(2, call.Page);
        Assert.Equal(15, call.Size);
    }

    [Theory]
    [InlineData("PAGADO")]
    [InlineData("UNKNOWN")]
    public async Task ListOrdersRejectsUnsupportedStatusBeforeCallingClient(string invalidStatus)
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        await Assert.ThrowsAsync<ArgumentException>(() => service.ListOrdersAsync(invalidStatus));
        Assert.Empty(fake.ListCalls);
    }

    [Theory]
    [InlineData(-1, 20)]
    [InlineData(100_001, 20)]
    [InlineData(0, 0)]
    [InlineData(0, 101)]
    public async Task ListOrdersRejectsOutOfRangePageBoundsBeforeCallingClient(int page, int size)
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ListOrdersAsync(null, page, size));
        Assert.Empty(fake.ListCalls);
    }

    [Fact]
    public async Task GetOrderRejectsEmptyOrderIdBeforeCallingClient()
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetOrderAsync(Guid.Empty));
        Assert.Empty(fake.DetailCalls);
    }

    [Fact]
    public async Task GetOrderDelegatesValidOrderId()
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        var resource = await service.GetOrderAsync(FakeOrdersClient.OrderId);

        Assert.Equal(FakeOrdersClient.OrderId, resource.Value.OrderId);
        Assert.Equal("\"order-v3\"", resource.ETag);
        Assert.Equal([FakeOrdersClient.OrderId], fake.DetailCalls);
    }

    [Fact]
    public async Task ManufacturingAndDownloadValidateIdsAndMediaDownloaderPresence()
    {
        var fake = new FakeOrdersClient();
        var serviceWithoutMedia = new OrdersService(fake);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            serviceWithoutMedia.GetLineManufacturingAsync(Guid.Empty, FakeOrdersClient.LineId));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            serviceWithoutMedia.GetLineManufacturingAsync(FakeOrdersClient.OrderId, Guid.Empty));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            serviceWithoutMedia.DownloadArtifactAsync(FakeOrdersClient.OrderId, FakeOrdersClient.LineId, Guid.Empty));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            serviceWithoutMedia.DownloadArtifactAsync(
                FakeOrdersClient.OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId));

        Assert.Empty(fake.ManufacturingCalls);
        Assert.Empty(fake.DownloadLinkCalls);

        var manifest = await serviceWithoutMedia.GetLineManufacturingAsync(
            FakeOrdersClient.OrderId, FakeOrdersClient.LineId);
        Assert.Equal(FakeOrdersClient.DesignId, manifest.DesignId);
        Assert.Single(fake.ManufacturingCalls);
    }

    [Fact]
    public async Task DownloadArtifactRefreshesExpiredLinkOnceAndFailsIfStillExpired()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        var linkCall = 0;
        var fake = new FakeOrdersClient
        {
            GetArtifactDownloadAsyncHandler = (_, _, artifactId, _) =>
            {
                linkCall++;
                var expiry = linkCall == 1
                    ? clock.GetUtcNow().AddSeconds(-1)
                    : clock.GetUtcNow().AddMinutes(5);
                return Task.FromResult(FakeOrdersClient.CreateSampleArtifactDownload(
                    artifactId, expiry, $"https://storage.example/file-{linkCall}"));
            }
        };
        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var service = new OrdersService(fake, downloader, clock);

        var bytes = await service.DownloadArtifactAsync(
            FakeOrdersClient.OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId);

        Assert.Equal(FakeMediaDownloader.MinimalValidPng, bytes);
        Assert.Equal(2, fake.DownloadLinkCalls.Count);
        Assert.Equal(1, downloader.CallCount);
        Assert.Equal("https://storage.example/file-2", downloader.LastUri?.ToString());

        // If Storage rejects with 403 twice, surface ARTIFACT_LINK_EXPIRED (410).
        fake.GetArtifactDownloadAsyncHandler = (_, _, artifactId, _) =>
            Task.FromResult(FakeOrdersClient.CreateSampleArtifactDownload(
                artifactId, clock.GetUtcNow().AddMinutes(5)));
        downloader.DownloadHandler = (_, _) => throw new ApiException("HTTP_403", 403);

        var expiredError = await Assert.ThrowsAsync<ApiException>(() =>
            service.DownloadArtifactAsync(
                FakeOrdersClient.OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId));
        Assert.Equal("ARTIFACT_LINK_EXPIRED", expiredError.Code);
        Assert.Equal(410, expiredError.Status);
    }

    [Fact]
    public async Task DownloadArtifactRetriesOnceOnStorage403AndSucceeds()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        var fake = new FakeOrdersClient
        {
            GetArtifactDownloadAsyncHandler = (_, _, artifactId, _) =>
                Task.FromResult(FakeOrdersClient.CreateSampleArtifactDownload(
                    artifactId, clock.GetUtcNow().AddMinutes(5)))
        };
        var attempt = 0;
        var downloader = new FakeMediaDownloader
        {
            DownloadHandler = (_, _) =>
            {
                attempt++;
                if (attempt == 1)
                {
                    throw new ApiException("HTTP_403", 403);
                }
                return FakeMediaDownloader.MinimalValidPng;
            }
        };
        var service = new OrdersService(fake, downloader, clock);

        var bytes = await service.DownloadArtifactAsync(
            FakeOrdersClient.OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId);

        Assert.Equal(FakeMediaDownloader.MinimalValidPng, bytes);
        Assert.Equal(2, attempt);
        Assert.Equal(2, fake.DownloadLinkCalls.Count);
    }

    [Fact]
    public async Task FulfillmentValidatesPreconditionsTargetStatusesAndShipmentInputs()
    {
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ChangeOrderStatusAsync(FakeOrdersClient.OrderId, " ", OrderStatus.Production));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ChangeOrderStatusAsync(FakeOrdersClient.OrderId, "\"v1\"", OrderStatus.Confirmed));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ChangeOrderStatusAsync(FakeOrdersClient.OrderId, "\"v1\"", OrderStatus.PendingPayment));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ChangeOrderStatusAsync(FakeOrdersClient.OrderId, "\"v1\"", OrderStatus.Cancelled));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DispatchShipmentAsync(FakeOrdersClient.OrderId, "\"v1\"", "", "TRACK-1"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DispatchShipmentAsync(FakeOrdersClient.OrderId, "\"v1\"", "!!!invalid!!!", "TRACK-1"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DispatchShipmentAsync(FakeOrdersClient.OrderId, "\"v1\"", "Estafeta", ""));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.DispatchShipmentAsync(FakeOrdersClient.OrderId, "\"v1\"", "Estafeta", "bad tracking with spaces"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ConfirmShipmentDeliveryAsync(FakeOrdersClient.OrderId, ""));

        Assert.Empty(fake.StatusChangeCalls);
        Assert.Empty(fake.DispatchCalls);
        Assert.Empty(fake.DeliveryCalls);

        var statusResult = await service.ChangeOrderStatusAsync(FakeOrdersClient.OrderId, " \"v3\" ", " produccion ");
        Assert.True(statusResult.AcceptedPending);
        Assert.Equal("\"v3\"", fake.StatusChangeCalls.Single().IfMatch);
        Assert.Equal(OrderStatus.Production, fake.StatusChangeCalls.Single().TargetStatus);

        var dispatchResult = await service.DispatchShipmentAsync(
            FakeOrdersClient.OrderId, "\"v4\"", "  Estafeta Express  ", "  EST-123_45.6  ");
        Assert.Equal("Estafeta Express", dispatchResult.Value.Shipment?.Carrier);
        Assert.Equal("ShipmentDispatchInput[redacted]", fake.DispatchCalls.Single().Input.ToString());

        var deliveryResult = await service.ConfirmShipmentDeliveryAsync(FakeOrdersClient.OrderId, "\"v7\"");
        Assert.Equal(OrderStatus.Delivered, deliveryResult.Value.Status);
    }

    [Fact]
    public void FulfillmentPolicyEnforcesExactPaidAndDeliveryModeTransitions()
    {
        var pickupBase = FakeOrdersClient.CreateSamplePickupDetail();
        var shippingBase = FakeOrdersClient.CreateSampleShippingDetail();

        // Unpaid, incomplete saga, or pending cancellation never expose actions.
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                PaymentStatus = OrderPaymentStatus.Pending
            }));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                SagaStep = "RESERVADO"
            }));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                CancellationPending = true
            }));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                Status = OrderStatus.PendingPayment
            }));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                Status = OrderStatus.Cancelled
            }));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                Status = OrderStatus.Delivered
            }));

        // Pickup progression: Confirmed -> Production -> Ready -> Delivered.
        Assert.Equal(OrderFulfillmentAction.StartProduction,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                ProductionPending = true
            }));
        Assert.Equal(OrderFulfillmentAction.MarkReady,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                Status = OrderStatus.Production
            }));
        Assert.Equal(OrderFulfillmentAction.MarkPickupDelivered,
            OrderFulfillmentPolicy.GetAvailableAction(pickupBase with
            {
                Status = OrderStatus.Ready
            }));

        // Shipping progression at Ready: null/Pending -> DispatchShipment, Dispatched -> ConfirmShipmentDelivery, Delivered -> None.
        Assert.Equal(OrderFulfillmentAction.DispatchShipment,
            OrderFulfillmentPolicy.GetAvailableAction(shippingBase with
            {
                Shipment = null
            }));
        Assert.Equal(OrderFulfillmentAction.DispatchShipment,
            OrderFulfillmentPolicy.GetAvailableAction(shippingBase with
            {
                Shipment = new OrderShipmentProgress(OrderShipmentState.Pending, null, null, null, null)
            }));
        Assert.Equal(OrderFulfillmentAction.ConfirmShipmentDelivery,
            OrderFulfillmentPolicy.GetAvailableAction(shippingBase));
        Assert.Equal(OrderFulfillmentAction.None,
            OrderFulfillmentPolicy.GetAvailableAction(shippingBase with
            {
                Shipment = shippingBase.Shipment! with
                {
                    State = OrderShipmentState.Delivered
                }
            }));

        Assert.Equal(OrderStatus.Production, OrderFulfillmentPolicy.TargetStatusFor(OrderFulfillmentAction.StartProduction));
        Assert.Equal(OrderStatus.Ready, OrderFulfillmentPolicy.TargetStatusFor(OrderFulfillmentAction.MarkReady));
        Assert.Equal(OrderStatus.Delivered, OrderFulfillmentPolicy.TargetStatusFor(OrderFulfillmentAction.MarkPickupDelivered));
        Assert.Null(OrderFulfillmentPolicy.TargetStatusFor(OrderFulfillmentAction.DispatchShipment));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
