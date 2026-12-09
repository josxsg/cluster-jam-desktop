using System.Globalization;
using System.Windows.Media;
using ClusterJAM.Desktop.App.Converters;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class OrdersViewModelsTests
{
    [Fact]
    public async Task OrdersListLoadsFiltersPaginatesAndRecoversFromError()
    {
        var shouldFail = true;
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (status, page, size, _) =>
            {
                if (shouldFail)
                {
                    throw new ApiException("SERVICE_UNAVAILABLE", 503);
                }

                if (status == OrderStatus.Cancelled)
                {
                    return Task.FromResult(new IndexedPage<OrderSummary>([], page, size, 0));
                }

                var folio = page == 0 ? "JAM-000124" : "JAM-000100";
                var summary = FakeOrdersClient.CreateSampleSummary(
                    page == 0 ? FakeOrdersClient.OrderId : FakeOrdersClient.SecondOrderId,
                    folio,
                    status ?? OrderStatus.Confirmed,
                    productionPending: page == 0);
                return Task.FromResult(new IndexedPage<OrderSummary>([summary], page, size, 45));
            }
        };

        using var viewModel = new OrdersListViewModel(new OrdersService(fake));

        await viewModel.EnsureLoadedAsync();
        Assert.Contains("no está disponible", viewModel.ErrorMessage);
        Assert.False(viewModel.ShowEmptyState);

        shouldFail = false;
        await viewModel.ReloadCommand.ExecuteAsync();
        Assert.Empty(viewModel.ErrorMessage);
        Assert.Single(viewModel.Orders);
        Assert.Equal("JAM-000124", viewModel.Orders[0].Folio);
        Assert.Contains("Producción solicitada", viewModel.Orders[0].ProductionNotice);
        Assert.False(viewModel.HasPreviousPage);
        Assert.True(viewModel.HasNextPage);
        Assert.Equal("Página 1 de 3 · 45 pedido(s) en total", viewModel.PageSummary);

        await viewModel.NextPageCommand.ExecuteAsync();
        Assert.Equal(1, viewModel.CurrentPage);
        Assert.Equal("JAM-000100", viewModel.Orders[0].Folio);
        Assert.True(viewModel.HasPreviousPage);

        await viewModel.PreviousPageCommand.ExecuteAsync();
        Assert.Equal(0, viewModel.CurrentPage);

        viewModel.SelectedStatusFilter = viewModel.StatusFilterOptions.Single(
            option => option.ApiStatus == OrderStatus.Cancelled);
        await WaitUntilAsync(() => !viewModel.IsBusy && viewModel.ShowEmptyState);
        Assert.True(viewModel.HasActiveFilter);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Contains("estado seleccionado", viewModel.EmptyStateTitle);

        await viewModel.ClearFiltersCommand.ExecuteAsync();
        Assert.False(viewModel.HasActiveFilter);
        Assert.Single(viewModel.Orders);
    }

    [Fact]
    public async Task StaleFilterResponseDoesNotOverwriteNewerSelection()
    {
        var slowFirst = new TaskCompletionSource<IndexedPage<OrderSummary>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var callCount = 0;

        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (status, page, size, _) =>
            {
                callCount++;
                if (callCount == 1)
                {
                    return slowFirst.Task;
                }

                return Task.FromResult(new IndexedPage<OrderSummary>(
                    [FakeOrdersClient.CreateSampleSummary(FakeOrdersClient.SecondOrderId, "JAM-READY", OrderStatus.Ready)],
                    page,
                    size,
                    1));
            }
        };

        using var viewModel = new OrdersListViewModel(new OrdersService(fake));

        var firstLoad = viewModel.LoadPageAsync(0);
        await viewModel.LoadPageAsync(0);

        // Complete the stale request after the newer one finished.
        slowFirst.TrySetResult(new IndexedPage<OrderSummary>(
            [FakeOrdersClient.CreateSampleSummary(FakeOrdersClient.OrderId, "JAM-STALE", OrderStatus.Confirmed)],
            0,
            20,
            1));
        await firstLoad;

        var visible = Assert.Single(viewModel.Orders);
        Assert.Equal("JAM-READY", visible.Folio);
    }

    [Fact]
    public async Task SessionResetCancelsInFlightLoadsAndBlocksLateRepopulation()
    {
        var listPending = new TaskCompletionSource<IndexedPage<OrderSummary>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var detailPending = new TaskCompletionSource<VersionedResource<OrderDetail>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var listTokenCancelled = false;
        var detailTokenCancelled = false;

        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (_, _, _, token) =>
            {
                token.Register(() => listTokenCancelled = true);
                return listPending.Task;
            },
            GetOrderAsyncHandler = (_, token) =>
            {
                token.Register(() => detailTokenCancelled = true);
                return detailPending.Task;
            }
        };

        using var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake));
        var listTask = workspace.List.LoadPageAsync(0);
        var detailTask = workspace.OpenOrderDetailAsync(FakeOrdersClient.CreateSampleSummary());
        var activeDetail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);

        workspace.OnSessionEnded();

        Assert.True(listTokenCancelled);
        Assert.True(detailTokenCancelled);
        Assert.Same(workspace.List, workspace.ActiveView);

        // Simulate late server responses arriving after logout.
        listPending.TrySetResult(new IndexedPage<OrderSummary>(
            [FakeOrdersClient.CreateSampleSummary()], 0, 20, 1));
        detailPending.TrySetResult(new VersionedResource<OrderDetail>(
            FakeOrdersClient.CreateSamplePickupDetail(), "\"v3\""));

        await listTask;
        await detailTask;

        Assert.Empty(workspace.List.Orders);
        Assert.False(workspace.List.IsBusy);
        Assert.Null(activeDetail.Order);
        Assert.Empty(activeDetail.Lines);
    }

    [Fact]
    public async Task OrderDetailFormatsShippingAndPickupDetailsAndHandlesErrors()
    {
        var mode = "error";
        var fake = new FakeOrdersClient
        {
            GetOrderAsyncHandler = (orderId, _) =>
            {
                if (mode == "error")
                {
                    throw new ApiException("NOT_FOUND", 404);
                }

                var detail = mode == "shipping"
                    ? FakeOrdersClient.CreateSampleShippingDetail(orderId)
                    : FakeOrdersClient.CreateSamplePickupDetail(orderId);
                return Task.FromResult(new VersionedResource<OrderDetail>(detail, "\"v6\""));
            }
        };

        using var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake));
        await workspace.OpenOrderDetailAsync(FakeOrdersClient.CreateSampleSummary(FakeOrdersClient.SecondOrderId, "JAM-000125"));
        var detail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);

        Assert.False(detail.HasOrder);
        Assert.Contains("no existe", detail.ErrorMessage);

        mode = "shipping";
        await detail.ReloadCommand.ExecuteAsync();
        Assert.True(detail.HasOrder);
        Assert.Equal("\"v6\"", detail.ETag);
        Assert.Equal("Pedido JAM-000125", detail.HeaderTitle);
        Assert.Equal("Confirmado", detail.PaymentStatusText);
        Assert.True(detail.HasShippingAddress);
        Assert.Contains("Av. Xalapa 120, Int. 3B", detail.ShippingAddressSummary);
        Assert.True(detail.HasShipment);
        Assert.Contains("Estafeta", detail.ShipmentDetailsSummary);
        Assert.Contains("EST-998877", detail.ShipmentDetailsSummary);
        Assert.Contains("Solicitada:", detail.ProductionTimelineSummary);
        Assert.Single(detail.Lines);

        detail.BackCommand.Execute(null);
        Assert.Same(workspace.List, workspace.ActiveView);
    }

    [Fact]
    public void OrderConvertersAndErrorMessagesMapAllExpectedValues()
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new OrderStatusToTextConverter();
        var bg = new OrderStatusToBackgroundConverter();
        var fg = new OrderStatusToForegroundConverter();
        var delivery = new OrderDeliveryModeToTextConverter();
        var shipment = new OrderShipmentStateToTextConverter();

        foreach (var status in OrderStatus.All)
        {
            Assert.NotEqual(status, text.Convert(status, typeof(string), null, culture));
            Assert.IsType<SolidColorBrush>(bg.Convert(status, typeof(Brush), null, culture));
            Assert.IsType<SolidColorBrush>(fg.Convert(status, typeof(Brush), null, culture));
        }

        Assert.Equal("Recolección en tienda", delivery.Convert(OrderDeliveryMode.Pickup, typeof(string), null, culture));
        Assert.Equal("Envío a domicilio", delivery.Convert(OrderDeliveryMode.Shipping, typeof(string), null, culture));
        Assert.Equal("Enviado con paquetería", shipment.Convert(OrderShipmentState.Dispatched, typeof(string), null, culture));
        Assert.Equal("Entregado", shipment.Convert(OrderShipmentState.Delivered, typeof(string), null, culture));

        Assert.Contains("inactividad", OrdersErrorMessages.For(new ApiException("SESSION_IDLE_TIMEOUT", 401)));
        Assert.Contains("administrador", OrdersErrorMessages.For(new ApiException("FORBIDDEN", 403)));
        Assert.Contains("conectar", OrdersErrorMessages.For(new ApiException("CONNECTION_FAILED")));
        Assert.Contains("Espera al menos 5 segundos",
            OrdersErrorMessages.For(new ApiException("RATE_LIMITED", 429, retryAfter: TimeSpan.FromSeconds(5))));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (condition())
            {
                return;
            }
            await Task.Delay(10);
        }
    }
}
