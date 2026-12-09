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
}
