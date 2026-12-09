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

    public List<(string? Status, int Page, int Size)> ListCalls { get; } = [];
    public List<Guid> DetailCalls { get; } = [];

    public Func<string?, int, int, CancellationToken, Task<IndexedPage<OrderSummary>>>? ListOrdersAsyncHandler
    {
        get; set;
    }

    public Func<Guid, CancellationToken, Task<VersionedResource<OrderDetail>>>? GetOrderAsyncHandler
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

    public static OrderSummary CreateSampleSummary(
        Guid? orderId = null,
        string folio = "JAM-000124",
        string status = OrderStatus.Confirmed,
        long totalCents = 58000,
        bool productionPending = false) =>
        new(
            orderId ?? OrderId,
            folio,
            status,
            totalCents,
            "MXN",
            new DateTimeOffset(2026, 12, 1, 15, 30, 0, TimeSpan.Zero),
            3,
            productionPending);

    public static OrderDetail CreateSamplePickupDetail(Guid? orderId = null) =>
        new(
            orderId ?? OrderId,
            "JAM-000124",
            OrderStatus.Confirmed,
            "CONFIRMADO",
            "COMPLETADA",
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
            "CONFIRMADO",
            "COMPLETADA",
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
