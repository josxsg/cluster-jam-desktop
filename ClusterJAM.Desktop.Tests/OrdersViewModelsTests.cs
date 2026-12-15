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

        viewModel.SelectedOrder = viewModel.Orders[0];
        OrderSummary? opened = null;
        viewModel.OrderDetailRequested += (_, order) => opened = order;
        Assert.True(viewModel.OpenDetailCommand.CanExecute(null));
        viewModel.OpenDetailCommand.Execute(null);
        Assert.NotNull(opened);
        Assert.Equal("JAM-000124", opened!.Folio);

        // Reload keeps selected order when present and supports changing page size.
        await viewModel.ReloadCommand.ExecuteAsync();
        Assert.Equal(FakeOrdersClient.OrderId, viewModel.SelectedOrder?.OrderId);

        viewModel.SelectedPageSize = 50;
        await WaitUntilAsync(() => !viewModel.IsBusy && fake.ListCalls.Any(c => c.Size == 50));
        Assert.Equal(0, viewModel.CurrentPage);
        Assert.Contains(fake.ListCalls, c => c.Size == 50 && c.Page == 0);
    }

    [Fact]
    public async Task OrdersListShowsUnfilteredEmptyStateAndGuardsDisposedLoads()
    {
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (_, page, size, _) =>
                Task.FromResult(new IndexedPage<OrderSummary>([], page, size, 0))
        };

        var viewModel = new OrdersListViewModel(new OrdersService(fake));
        await viewModel.EnsureLoadedAsync();

        Assert.True(viewModel.ShowEmptyState);
        Assert.Equal("0 pedidos encontrados", viewModel.PageSummary);
        Assert.Contains("Todavía no hay pedidos", viewModel.EmptyStateTitle);
        Assert.Contains("aparecerán aquí", viewModel.EmptyStateMessage);
        Assert.False(viewModel.ClearFiltersCommand.CanExecute(null));
        Assert.False(viewModel.OpenDetailCommand.CanExecute(null));

        // Second EnsureLoadedAsync is a no-op once loaded.
        await viewModel.EnsureLoadedAsync();
        Assert.Single(fake.ListCalls);

        viewModel.Dispose();
        viewModel.Dispose();
        await viewModel.LoadPageAsync(0);
        Assert.Single(fake.ListCalls);
    }

    [Fact]
    public async Task OrdersListHandlesArgumentValidationErrors()
    {
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (_, _, _, _) => throw new ArgumentException("Consulta inválida.")
        };

        using var viewModel = new OrdersListViewModel(new OrdersService(fake));
        await viewModel.LoadPageAsync(0);

        Assert.Equal("Consulta inválida.", viewModel.ErrorMessage);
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
    public async Task OrderDetailFormatsAllPendingFlagsPaymentStatusesAddressAndTimelineVariants()
    {
        var currentDetail = FakeOrdersClient.CreateSamplePickupDetail() with
        {
            PaymentStatus = null,
            ProductionPending = true,
            CancellationPending = true,
            Delivery = new OrderDeliveryTerms(
                OrderDeliveryMode.Shipping,
                10000,
                new OrderShippingAddress(
                    FakeOrdersClient.AddressId,
                    null,
                    "Calle Principal",
                    "10",
                    null,
                    "Centro",
                    "Xalapa",
                    "Veracruz",
                    "91000",
                    "MX",
                    null)),
            Production = new OrderProductionProgress(
                new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero)),
            Shipment = new OrderShipmentProgress(OrderShipmentState.Pending, null, null, null, null)
        };

        var fake = new FakeOrdersClient
        {
            GetOrderAsyncHandler = (_, _) =>
                Task.FromResult(new VersionedResource<OrderDetail>(currentDetail, "\"v7\""))
        };

        using var detail = new OrderDetailViewModel(new OrdersService(fake), FakeOrdersClient.OrderId);
        Assert.Equal($"Pedido {FakeOrdersClient.OrderId:D}", detail.HeaderTitle);
        Assert.Equal("", detail.CreatedAtText);
        Assert.Equal("", detail.PendingFlagsNotice);
        Assert.Equal("", detail.ShippingAddressSummary);
        Assert.Equal("", detail.ShipmentDetailsSummary);
        Assert.Equal("", detail.ProductionTimelineSummary);

        await detail.LoadAsync();
        Assert.Equal("Sin registro de pago", detail.PaymentStatusText);
        Assert.Contains("Producción y cancelación pendientes", detail.PendingFlagsNotice);
        Assert.StartsWith("Calle Principal 10,", detail.ShippingAddressSummary, StringComparison.Ordinal);
        Assert.Contains("Sin datos de despacho", detail.ShipmentDetailsSummary);
        Assert.Contains("Entregada:", detail.ProductionTimelineSummary);

        string[] paymentVariants =
            ["PENDIENTE", "FALLIDO", "REEMBOLSADO", "REEMBOLSO_PENDIENTE", "OTRO_ESTADO"];
        foreach (var paymentStatus in paymentVariants)
        {
            currentDetail = currentDetail with
            {
                PaymentStatus = paymentStatus,
                ProductionPending = paymentStatus == "PENDIENTE",
                CancellationPending = paymentStatus == "FALLIDO",
                Shipment = currentDetail.Shipment! with
                {
                    DeliveredAt = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)
                }
            };
            await detail.LoadAsync();
            Assert.NotEmpty(detail.PaymentStatusText);
            Assert.Contains("Entregado:", detail.ShipmentDetailsSummary);
        }

        detail.Reset();
        Assert.False(detail.HasOrder);
        Assert.Null(detail.ETag);
        Assert.Empty(detail.Lines);

        // ArgumentException and disposed LoadAsync safety
        fake.GetOrderAsyncHandler = (_, _) => throw new ArgumentException("Id inválido.");
        await detail.LoadAsync();
        Assert.Equal("Id inválido.", detail.ErrorMessage);

        detail.Dispose();
        detail.Dispose();
        await detail.LoadAsync();
    }

    [Fact]
    public async Task OrdersWorkspaceOpensDetailFromListCommandAndGuardsDisposedState()
    {
        var fake = new FakeOrdersClient();
        var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake));

        await workspace.OnActivatedAsync();
        workspace.List.SelectedOrder = workspace.List.Orders[0];
        workspace.List.OpenDetailCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ActiveView is OrderDetailViewModel { HasOrder: true });

        Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);
        workspace.Dispose();
        workspace.Dispose();
        await workspace.OpenOrderDetailAsync(FakeOrdersClient.CreateSampleSummary());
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

        Assert.Equal("CUSTOM", text.Convert("CUSTOM", typeof(string), null, culture));
        Assert.Equal("", text.Convert(null, typeof(string), null, culture));
        Assert.IsType<SolidColorBrush>(bg.Convert("UNKNOWN", typeof(Brush), null, culture));
        Assert.IsType<SolidColorBrush>(fg.Convert("UNKNOWN", typeof(Brush), null, culture));

        Assert.Equal("Recolección en tienda", delivery.Convert(OrderDeliveryMode.Pickup, typeof(string), null, culture));
        Assert.Equal("Envío a domicilio", delivery.Convert(OrderDeliveryMode.Shipping, typeof(string), null, culture));
        Assert.Equal("OTRO", delivery.Convert("OTRO", typeof(string), null, culture));
        Assert.Equal("", delivery.Convert(null, typeof(string), null, culture));

        Assert.Equal("Pendiente de envío", shipment.Convert(OrderShipmentState.Pending, typeof(string), null, culture));
        Assert.Equal("Enviado con paquetería", shipment.Convert(OrderShipmentState.Dispatched, typeof(string), null, culture));
        Assert.Equal("Entregado", shipment.Convert(OrderShipmentState.Delivered, typeof(string), null, culture));
        Assert.Equal("OTRO", shipment.Convert("OTRO", typeof(string), null, culture));
        Assert.Equal("", shipment.Convert(null, typeof(string), null, culture));

        Assert.Equal(System.Windows.Data.Binding.DoNothing, text.ConvertBack("x", typeof(string), null, culture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, bg.ConvertBack(null, typeof(string), null, culture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, fg.ConvertBack(null, typeof(string), null, culture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, delivery.ConvertBack("x", typeof(string), null, culture));
        Assert.Equal(System.Windows.Data.Binding.DoNothing, shipment.ConvertBack("x", typeof(string), null, culture));

        Assert.Contains("sesión terminó", OrdersErrorMessages.For(new ApiException("SESSION_EXPIRED", 401)));
        Assert.Contains("sesión terminó", OrdersErrorMessages.For(new ApiException("SESSION_EXPIRED", 401)));
        Assert.Contains("administrador", OrdersErrorMessages.For(new ApiException("FORBIDDEN", 403)));
        Assert.Contains("no existe", OrdersErrorMessages.For(new ApiException("NOT_FOUND", 404), OrdersOperation.ReadDetail));
        Assert.Contains("recurso solicitado", OrdersErrorMessages.For(new ApiException("NOT_FOUND", 404), OrdersOperation.List));
        Assert.Contains("parámetros", OrdersErrorMessages.For(new ApiException("BAD_REQUEST", 400)));
        Assert.Contains("tardó demasiado", OrdersErrorMessages.For(new ApiException("REQUEST_TIMEOUT")));
        Assert.Contains("conectar", OrdersErrorMessages.For(new ApiException("CONNECTION_FAILED")));
        Assert.Contains("inesperada", OrdersErrorMessages.For(new ApiException("INVALID_RESPONSE")));
        Assert.Contains("no está disponible", OrdersErrorMessages.For(new ApiException("SERVICE_UNAVAILABLE", 503)));
        Assert.Contains("Espera al menos 5 segundos",
            OrdersErrorMessages.For(new ApiException("RATE_LIMITED", 429, retryAfter: TimeSpan.FromSeconds(5))));

        Assert.Contains("parámetros", OrdersErrorMessages.For(new ApiException("HTTP_400", 400)));
        Assert.Contains("no es válida", OrdersErrorMessages.For(new ApiException("HTTP_401", 401)));
        Assert.Contains("administrador", OrdersErrorMessages.For(new ApiException("HTTP_403", 403)));
        Assert.Contains("no existe", OrdersErrorMessages.For(new ApiException("HTTP_404", 404), OrdersOperation.ReadDetail));
        Assert.Contains("recurso solicitado", OrdersErrorMessages.For(new ApiException("HTTP_404", 404), OrdersOperation.List));
        Assert.Contains("Demasiadas solicitudes", OrdersErrorMessages.For(new ApiException("HTTP_429", 429)));
        Assert.Contains("no está disponible", OrdersErrorMessages.For(new ApiException("HTTP_502", 502)));
        Assert.Contains("No se pudo completar", OrdersErrorMessages.For(new ApiException("UNKNOWN_CODE", 418)));
    }

    [Fact]
    public async Task OrdersListGroupsCancelledOrdersSeparatingOutOfStockAndShowsReasonInListAndDetail()
    {
        var outOfStockId = Guid.NewGuid();
        var customerCancelledId = Guid.NewGuid();
        var unknownReasonId = Guid.NewGuid();
        var activeId = FakeOrdersClient.OrderId;

        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (_, page, size, _) => Task.FromResult(new IndexedPage<OrderSummary>(
                [
                    FakeOrdersClient.CreateSampleSummary(customerCancelledId, "JAM-000401", OrderStatus.Cancelled,
                        20000, cancellationReason: OrderCancellationReason.CustomerCancelled),
                    FakeOrdersClient.CreateSampleSummary(outOfStockId, "JAM-000402", OrderStatus.Cancelled,
                        25000, cancellationReason: OrderCancellationReason.OutOfStock),
                    FakeOrdersClient.CreateSampleSummary(activeId, "JAM-000403", OrderStatus.Confirmed,
                        58000),
                    FakeOrdersClient.CreateSampleSummary(unknownReasonId, "JAM-000404", OrderStatus.Cancelled,
                        18000, cancellationReason: null)
                ],
                page,
                size,
                4)),
            GetOrderAsyncHandler = (orderId, _) => Task.FromResult(new VersionedResource<OrderDetail>(
                FakeOrdersClient.CreateSamplePickupDetail(orderId) with
                {
                    Folio = "JAM-000402",
                    Status = OrderStatus.Cancelled,
                    CancellationReason = OrderCancellationReason.OutOfStock
                },
                "\"order-v2\""))
        };

        var service = new OrdersService(fake);
        using var listVm = new OrdersListViewModel(service);
        await listVm.EnsureLoadedAsync();

        // All 4 orders are visible and split into 2 sections: active/completed vs cancelled (with Razón).
        Assert.Equal(4, listVm.Orders.Count);
        Assert.True(listVm.HasActiveOrders);
        Assert.True(listVm.HasCancelledOrders);
        Assert.Equal("Pedidos activos y completados (1)", listVm.ActiveOrdersHeader);
        Assert.Equal("Cancelados (3)", listVm.CancelledOrdersHeader);
        var activeRow = Assert.Single(listVm.ActiveOrders);
        Assert.Equal("JAM-000403", activeRow.Folio);
        Assert.Equal(OrderSummaryRowViewModel.ActiveGroupLabel, activeRow.GroupName);
        Assert.Equal("—", activeRow.CancellationReasonText);
        Assert.False(activeRow.IsCancelled);

        Assert.Equal(3, listVm.CancelledOrders.Count);
        Assert.Equal(["JAM-000401", "JAM-000402", "JAM-000404"],
            listVm.CancelledOrders.Select(item => item.Folio));
        Assert.All(listVm.CancelledOrders, row =>
        {
            Assert.True(row.IsCancelled);
            Assert.Equal(OrderSummaryRowViewModel.CancelledGroupLabel, row.GroupName);
        });
        Assert.Equal("Cancelado por el cliente", listVm.CancelledOrders[0].CancellationReasonText);
        Assert.Equal("Falta de stock", listVm.CancelledOrders[1].CancellationReasonText);
        Assert.True(listVm.CancelledOrders[1].IsCancelledOutOfStock);
        Assert.Equal("Sin motivo reportado", listVm.CancelledOrders[2].CancellationReasonText);

        // Selecting across the two sections keeps a single unified SelectedOrder.
        listVm.SelectedCancelledOrder = listVm.CancelledOrders[1];
        Assert.Same(listVm.CancelledOrders[1], listVm.SelectedOrder);
        Assert.Null(listVm.SelectedActiveOrder);
        listVm.SelectedActiveOrder = activeRow;
        Assert.Same(activeRow, listVm.SelectedOrder);
        Assert.Null(listVm.SelectedCancelledOrder);

        // Verify all known reason codes map cleanly.
        Assert.Equal("Variante no disponible",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.VariantUnavailable));
        Assert.Equal("Cambio de precio",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.PriceChanged));
        Assert.Equal("Cotización vencida",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.QuoteExpired));
        Assert.Equal("Reserva de stock vencida",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.ReservationExpired));
        Assert.Equal("Pago no completado",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.PaymentNotCompleted));
        Assert.Equal("Reembolso confirmado",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.RefundConfirmed));
        Assert.Equal("Compensación del sistema",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, OrderCancellationReason.PurchaseCompensation));
        Assert.Equal("CUSTOM_REASON",
            OrderSummaryRowViewModel.FormatCancellationReason(OrderStatus.Cancelled, "CUSTOM_REASON"));

        // Verify detail view surfaces cancellation reason and guidance.
        using var detailVm = new OrderDetailViewModel(service, outOfStockId, "JAM-000402");
        await detailVm.LoadAsync();
        Assert.True(detailVm.ShowCancellationReason);
        Assert.Equal("Falta de stock", detailVm.CancellationReasonText);
        Assert.Contains("Falta de stock", detailVm.FulfillmentGuidanceText);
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
