using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakeOrdersClient : IOrdersClient
{
    public static readonly Guid OrderId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    public static readonly Guid SecondOrderId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
    public static readonly Guid LineId = Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccccc");
    public static readonly Guid ProductId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public static readonly Guid VariantId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    public static readonly Guid AddressId = Guid.Parse("dddddddd-dddd-4ddd-8ddd-dddddddddddd");
    public static readonly Guid DesignId = Guid.Parse("99999999-9999-4999-8999-999999999992");
    public static readonly Guid OriginalArtifactId = Guid.Parse("12121212-1212-4121-8121-121212121212");
    public static readonly Guid PreviewArtifactId = Guid.Parse("34343434-3434-4343-8343-343434343434");
    public static readonly Guid ApplicationId = Guid.Parse("56565656-5656-4565-8565-565656565656");

    public List<(string? Status, int Page, int Size)> ListCalls { get; } = [];
    public List<Guid> DetailCalls { get; } = [];
    public List<(Guid OrderId, Guid LineId)> ManufacturingCalls { get; } = [];
    public List<(Guid OrderId, Guid LineId, Guid ArtifactId)> DownloadLinkCalls { get; } = [];
    public List<(Guid OrderId, string IfMatch, string TargetStatus)> StatusChangeCalls { get; } = [];
    public List<(Guid OrderId, string IfMatch, ShipmentDispatchInput Input)> DispatchCalls { get; } = [];
    public List<(Guid OrderId, string IfMatch)> DeliveryCalls { get; } = [];

    public Func<string?, int, int, CancellationToken, Task<IndexedPage<OrderSummary>>>? ListOrdersAsyncHandler
    {
        get; set;
    }

    public Func<Guid, CancellationToken, Task<VersionedResource<OrderDetail>>>? GetOrderAsyncHandler
    {
        get; set;
    }

    public Func<Guid, Guid, CancellationToken, Task<OrderManufacturing>>? GetLineManufacturingAsyncHandler
    {
        get; set;
    }

    public Func<Guid, Guid, Guid, CancellationToken, Task<OrderArtifactDownload>>? GetArtifactDownloadAsyncHandler
    {
        get; set;
    }

    public Func<Guid, string, string, CancellationToken, Task<OrderStatusChangeResult>>? ChangeOrderStatusAsyncHandler
    {
        get; set;
    }

    public Func<Guid, string, ShipmentDispatchInput, CancellationToken, Task<VersionedResource<OrderDetail>>>? DispatchShipmentAsyncHandler
    {
        get; set;
    }

    public Func<Guid, string, CancellationToken, Task<VersionedResource<OrderDetail>>>? ConfirmShipmentDeliveryAsyncHandler
    {
        get; set;
    }

    public Task<IndexedPage<OrderSummary>> ListOrdersAsync(
        string? status = null,
        int page = OrdersValidation.MinPage,
        int size = OrdersValidation.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        ListCalls.Add((status, page, size));
        if (ListOrdersAsyncHandler is not null)
        {
            return ListOrdersAsyncHandler(status, page, size, cancellationToken);
        }

        return Task.FromResult(new IndexedPage<OrderSummary>(
            [CreateSampleSummary()],
            page,
            size,
            1));
    }

    public Task<VersionedResource<OrderDetail>> GetOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        DetailCalls.Add(orderId);
        if (GetOrderAsyncHandler is not null)
        {
            return GetOrderAsyncHandler(orderId, cancellationToken);
        }

        return Task.FromResult(new VersionedResource<OrderDetail>(
            CreateSamplePickupDetail(orderId),
            "\"order-v3\""));
    }

    public Task<OrderManufacturing> GetLineManufacturingAsync(
        Guid orderId,
        Guid lineId,
        CancellationToken cancellationToken = default)
    {
        ManufacturingCalls.Add((orderId, lineId));
        if (GetLineManufacturingAsyncHandler is not null)
        {
            return GetLineManufacturingAsyncHandler(orderId, lineId, cancellationToken);
        }

        return Task.FromResult(CreateSampleManufacturing(orderId, lineId));
    }

    public Task<OrderArtifactDownload> GetArtifactDownloadAsync(
        Guid orderId,
        Guid lineId,
        Guid artifactId,
        CancellationToken cancellationToken = default)
    {
        DownloadLinkCalls.Add((orderId, lineId, artifactId));
        if (GetArtifactDownloadAsyncHandler is not null)
        {
            return GetArtifactDownloadAsyncHandler(orderId, lineId, artifactId, cancellationToken);
        }

        return Task.FromResult(CreateSampleArtifactDownload(artifactId));
    }

    public Task<OrderStatusChangeResult> ChangeOrderStatusAsync(
        Guid orderId,
        string ifMatch,
        string targetStatus,
        CancellationToken cancellationToken = default)
    {
        StatusChangeCalls.Add((orderId, ifMatch, targetStatus));
        if (ChangeOrderStatusAsyncHandler is not null)
        {
            return ChangeOrderStatusAsyncHandler(orderId, ifMatch, targetStatus, cancellationToken);
        }

        var accepted = targetStatus == OrderStatus.Production;
        var detail = CreateSamplePickupDetail(orderId) with
        {
            Status = accepted ? OrderStatus.Confirmed : targetStatus,
            ProductionPending = accepted,
            Version = 4
        };
        return Task.FromResult(new OrderStatusChangeResult(detail, "\"order-v4\"", accepted));
    }

    public Task<VersionedResource<OrderDetail>> DispatchShipmentAsync(
        Guid orderId,
        string ifMatch,
        ShipmentDispatchInput input,
        CancellationToken cancellationToken = default)
    {
        DispatchCalls.Add((orderId, ifMatch, input));
        if (DispatchShipmentAsyncHandler is not null)
        {
            return DispatchShipmentAsyncHandler(orderId, ifMatch, input, cancellationToken);
        }

        var detail = CreateSampleShippingDetail(orderId) with
        {
            Version = 7,
            Shipment = new OrderShipmentProgress(
                OrderShipmentState.Dispatched,
                input.Carrier,
                input.TrackingNumber,
                DateTimeOffset.UtcNow,
                null)
        };
        return Task.FromResult(new VersionedResource<OrderDetail>(detail, "\"order-v7\""));
    }

    public Task<VersionedResource<OrderDetail>> ConfirmShipmentDeliveryAsync(
        Guid orderId,
        string ifMatch,
        CancellationToken cancellationToken = default)
    {
        DeliveryCalls.Add((orderId, ifMatch));
        if (ConfirmShipmentDeliveryAsyncHandler is not null)
        {
            return ConfirmShipmentDeliveryAsyncHandler(orderId, ifMatch, cancellationToken);
        }

        var detail = CreateSampleShippingDetail(orderId) with
        {
            Status = OrderStatus.Delivered,
            Version = 8,
            Shipment = new OrderShipmentProgress(
                OrderShipmentState.Delivered,
                "Estafeta",
                "EST-998877",
                DateTimeOffset.UtcNow.AddDays(-1),
                DateTimeOffset.UtcNow)
        };
        return Task.FromResult(new VersionedResource<OrderDetail>(detail, "\"order-v8\""));
    }

    public static OrderManufacturing CreateSampleManufacturing(Guid? orderId = null, Guid? lineId = null) =>
        new(
            orderId ?? OrderId,
            lineId ?? LineId,
            DesignId,
            2,
            "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
            [
                new OrderArtifactPreview(
                    PreviewArtifactId,
                    ManufacturingFace.Front,
                    "image/png",
                    245_000,
                    1200,
                    1400)
            ],
            [
                new OrderArtifactOriginal(
                    OriginalArtifactId,
                    "image/png",
                    2_150_000,
                    1800,
                    1800)
            ],
            [
                new OrderManufacturingApplication(
                    ApplicationId,
                    ManufacturingFace.Front,
                    "pecho-centro",
                    80.5m,
                    100m,
                    200m,
                    200m,
                    OriginalArtifactId)
            ]);

    public static OrderArtifactDownload CreateSampleArtifactDownload(
        Guid? artifactId = null,
        DateTimeOffset? expiresAt = null,
        string url = "https://storage.clusterjam.example/signed/artifact?token=secret-signed-token") =>
        new(
            artifactId ?? OriginalArtifactId,
            new Uri(url),
            expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5));

    public static OrderSummary CreateSampleSummary(
        Guid? orderId = null,
        string folio = "JAM-000124",
        string status = OrderStatus.Confirmed,
        long totalCents = 58000,
        bool productionPending = false,
        string? cancellationReason = null) =>
        new(
            orderId ?? OrderId,
            folio,
            status,
            totalCents,
            "MXN",
            new DateTimeOffset(2026, 12, 1, 15, 30, 0, TimeSpan.Zero),
            3,
            productionPending,
            cancellationReason);

    public static OrderDetail CreateSamplePickupDetail(Guid? orderId = null) =>
        new(
            orderId ?? OrderId,
            "JAM-000124",
            OrderStatus.Confirmed,
            OrderPaymentStatus.Paid,
            OrderSagaStep.Completed,
            CancellationPending: false,
            ProductionPending: false,
            Version: 3,
            MerchandiseCents: 58000,
            TotalCents: 58000,
            Currency: "MXN",
            CreatedAt: new DateTimeOffset(2026, 12, 1, 15, 30, 0, TimeSpan.Zero),
            Contact: new OrderContact("Ana López", "2281234567", "ana.pedidos@example.com"),
            Delivery: new OrderDeliveryTerms(OrderDeliveryMode.Pickup, 0, null),
            Production: new OrderProductionProgress(null, null, null, null),
            Shipment: null,
            PaymentId: Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee"),
            Lines:
            [
                new OrderLineItem(
                    LineId,
                    ProductId,
                    VariantId,
                    Guid.Parse("99999999-9999-4999-8999-999999999991"),
                    Guid.Parse("99999999-9999-4999-8999-999999999992"),
                    2,
                    "Playera Manga Corta Clásica",
                    "Playera",
                    "M",
                    "Blanco",
                    2,
                    22000,
                    7000,
                    58000)
            ]);

    public static OrderDetail CreateSampleShippingDetail(Guid? orderId = null) =>
        new(
            orderId ?? SecondOrderId,
            "JAM-000125",
            OrderStatus.Ready,
            OrderPaymentStatus.Paid,
            OrderSagaStep.Completed,
            CancellationPending: false,
            ProductionPending: false,
            Version: 6,
            MerchandiseCents: 45000,
            TotalCents: 55000,
            Currency: "MXN",
            CreatedAt: new DateTimeOffset(2026, 12, 2, 18, 0, 0, TimeSpan.Zero),
            Contact: new OrderContact("Carlos Ruiz", "2289876543", "carlos@example.com"),
            Delivery: new OrderDeliveryTerms(
                OrderDeliveryMode.Shipping,
                10000,
                new OrderShippingAddress(
                    AddressId,
                    "Carlos Ruiz",
                    "Av. Xalapa",
                    "120",
                    "3B",
                    "Centro",
                    "Xalapa",
                    "Veracruz",
                    "91000",
                    "MX",
                    "rev-1")),
            Production: new OrderProductionProgress(
                new DateTimeOffset(2026, 12, 2, 19, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 2, 19, 5, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero),
                null),
            Shipment: new OrderShipmentProgress(
                OrderShipmentState.Dispatched,
                "Estafeta",
                "EST-998877",
                new DateTimeOffset(2026, 12, 3, 16, 0, 0, TimeSpan.Zero),
                null),
            PaymentId: Guid.Parse("ffffffff-ffff-4fff-8fff-ffffffffffff"),
            Lines:
            [
                new OrderLineItem(
                    LineId,
                    ProductId,
                    VariantId,
                    null,
                    null,
                    null,
                    "Sudadera Studio",
                    "Sudadera",
                    "L",
                    "Negro",
                    1,
                    45000,
                    0,
                    45000)
            ]);
}
