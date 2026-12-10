using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class OrderFulfillmentTests
{
    [Fact]
    public async Task PickupWorkflowAdvancesStatesUpdatesListAndRespectsConfirmationCancel()
    {
        var current = FakeOrdersClient.CreateSamplePickupDetail();
        var currentEtag = "\"order-v3\"";
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (status, page, size, _) => Task.FromResult(new IndexedPage<OrderSummary>(
                [
                    new OrderSummary(current.OrderId, current.Folio, current.Status, current.TotalCents,
                        current.Currency, current.CreatedAt, current.Version, current.ProductionPending)
                ],
                page,
                size,
                1)),
            GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(current, currentEtag)),
            ChangeOrderStatusAsyncHandler = (_, _, targetStatus, _) =>
            {
                if (targetStatus == OrderStatus.Production)
                {
                    current = current with
                    {
                        ProductionPending = true,
                        Version = 4
                    };
                    currentEtag = "\"order-v4\"";
                    return Task.FromResult(new OrderStatusChangeResult(current, currentEtag, AcceptedPending: true));
                }

                current = current with
                {
                    Status = targetStatus,
                    ProductionPending = false,
                    Version = current.Version + 1
                };
                currentEtag = $"\"order-v{current.Version}\"";
                return Task.FromResult(new OrderStatusChangeResult(current, currentEtag, AcceptedPending: false));
            }
        };

        var confirmations = new FakeFulfillmentInteractionService { ConfirmResult = false };
        using var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake), null, confirmations);
        await workspace.OnActivatedAsync();
        await workspace.OpenOrderDetailAsync(workspace.List.Orders[0].Order);
        var detail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);

        // Declined confirmation sends no HTTP mutation.
        Assert.Equal(OrderFulfillmentAction.StartProduction, detail.AvailableAction);
        Assert.Equal("Iniciar producción", detail.StatusTransitionButtonLabel);
        await detail.AdvanceStatusCommand.ExecuteAsync();
        Assert.Empty(fake.StatusChangeCalls);

        // 1. Confirmed -> 202 Production requested (pending).
        confirmations.ConfirmResult = true;
        await detail.AdvanceStatusCommand.ExecuteAsync();
        Assert.Single(fake.StatusChangeCalls);
        Assert.Equal("\"order-v3\"", fake.StatusChangeCalls[0].IfMatch);
        Assert.Contains("202", detail.SuccessMessage);
        Assert.Equal(OrderFulfillmentAction.None, detail.AvailableAction);
        Assert.True(workspace.List.Orders[0].ProductionPending);
        Assert.Equal(4, workspace.List.Orders[0].Version);

        // 2. Backend commits PRODUCCION -> reload -> MarkReady.
        current = current with
        {
            Status = OrderStatus.Production,
            ProductionPending = false,
            Version = 5
        };
        currentEtag = "\"order-v5\"";
        await detail.ReloadCommand.ExecuteAsync();
        Assert.Equal(OrderFulfillmentAction.MarkReady, detail.AvailableAction);
        Assert.Equal("Marcar como listo", detail.StatusTransitionButtonLabel);
        await detail.AdvanceStatusCommand.ExecuteAsync();
        Assert.Equal(OrderStatus.Ready, detail.Order?.Status);
        Assert.Equal(OrderStatus.Ready, workspace.List.Orders[0].Status);

        // 3. Ready (Pickup) -> MarkPickupDelivered.
        Assert.Equal(OrderFulfillmentAction.MarkPickupDelivered, detail.AvailableAction);
        Assert.Equal("Confirmar entrega en tienda", detail.StatusTransitionButtonLabel);
        await detail.AdvanceStatusCommand.ExecuteAsync();
        Assert.Equal(OrderStatus.Delivered, detail.Order?.Status);
        Assert.Equal(OrderFulfillmentAction.None, detail.AvailableAction);
        Assert.Equal(OrderStatus.Delivered, workspace.List.Orders[0].Status);
        Assert.Contains("entregado", detail.FulfillmentGuidanceText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ShippingWorkflowValidatesDispatchInputsDispatchesAndConfirmsDelivery()
    {
        var current = FakeOrdersClient.CreateSampleShippingDetail() with
        {
            Shipment = null,
            Version = 5
        };
        var currentEtag = "\"order-v5\"";
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (_, page, size, _) => Task.FromResult(new IndexedPage<OrderSummary>(
                [
                    new OrderSummary(current.OrderId, current.Folio, current.Status, current.TotalCents,
                        current.Currency, current.CreatedAt, current.Version, current.ProductionPending)
                ],
                page,
                size,
                1)),
            GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(current, currentEtag)),
            DispatchShipmentAsyncHandler = (_, _, input, _) =>
            {
                current = current with
                {
                    Version = 6,
                    Shipment = new OrderShipmentProgress(
                        OrderShipmentState.Dispatched, input.Carrier, input.TrackingNumber, DateTimeOffset.UtcNow, null)
                };
                currentEtag = "\"order-v6\"";
                return Task.FromResult(new VersionedResource<OrderDetail>(current, currentEtag));
            },
            ConfirmShipmentDeliveryAsyncHandler = (_, _, _) =>
            {
                current = current with
                {
                    Status = OrderStatus.Delivered,
                    Version = 7,
                    Shipment = current.Shipment! with
                    {
                        State = OrderShipmentState.Delivered,
                        DeliveredAt = DateTimeOffset.UtcNow
                    }
                };
                currentEtag = "\"order-v7\"";
                return Task.FromResult(new VersionedResource<OrderDetail>(current, currentEtag));
            }
        };

        var confirmations = new FakeFulfillmentInteractionService { ConfirmResult = true };
        using var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake), null, confirmations);
        await workspace.OnActivatedAsync();
        await workspace.OpenOrderDetailAsync(workspace.List.Orders[0].Order);
        var detail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);

        Assert.True(detail.ShowShipmentDispatchForm);
        Assert.False(detail.ShowStatusTransitionButton);

        // Local inline validation blocks invalid inputs without HTTP calls.
        detail.Carrier = "";
        detail.TrackingNumber = "invalid spaces";
        await detail.DispatchShipmentCommand.ExecuteAsync();
        Assert.True(detail.HasErrors);
        Assert.NotEmpty(detail.GetFirstError(nameof(OrderDetailViewModel.Carrier)));
        Assert.NotEmpty(detail.GetFirstError(nameof(OrderDetailViewModel.TrackingNumber)));
        Assert.Empty(fake.DispatchCalls);

        // Valid dispatch clears form and advances to ConfirmShipmentDelivery.
        detail.Carrier = "DHL Express";
        detail.TrackingNumber = "DHL-2026-001";
        await detail.DispatchShipmentCommand.ExecuteAsync();
        Assert.Single(fake.DispatchCalls);
        Assert.Equal("\"order-v5\"", fake.DispatchCalls[0].IfMatch);
        Assert.Equal("", detail.Carrier);
        Assert.Equal("", detail.TrackingNumber);
        Assert.Equal(OrderStatus.Ready, detail.Order?.Status);
        Assert.True(detail.ShowShipmentDeliveryButton);
        Assert.False(detail.ShowShipmentDispatchForm);

        // Confirm delivery marks order ENTREGADO and updates list row.
        await detail.ConfirmDeliveryCommand.ExecuteAsync();
        Assert.Single(fake.DeliveryCalls);
        Assert.Equal("\"order-v6\"", fake.DeliveryCalls[0].IfMatch);
        Assert.Equal(OrderStatus.Delivered, detail.Order?.Status);
        Assert.Equal(OrderFulfillmentAction.None, detail.AvailableAction);
        Assert.Equal(OrderStatus.Delivered, workspace.List.Orders[0].Status);
    }

    [Fact]
    public async Task MutationsHandle412StaleEtag409Conflict422InlineErrorsAndFilteredListRemoval()
    {
        var current = FakeOrdersClient.CreateSampleShippingDetail() with
        {
            Shipment = null,
            Version = 5
        };
        var fake = new FakeOrdersClient
        {
            ListOrdersAsyncHandler = (status, page, size, _) => Task.FromResult(new IndexedPage<OrderSummary>(
                [
                    new OrderSummary(current.OrderId, current.Folio, OrderStatus.Ready, current.TotalCents,
                        current.Currency, current.CreatedAt, current.Version, false)
                ],
                page,
                size,
                1)),
            GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(current, "\"order-v5\""))
        };

        var confirmations = new FakeFulfillmentInteractionService { ConfirmResult = true };
        using var workspace = new OrdersWorkspaceViewModel(new OrdersService(fake), null, confirmations);
        await workspace.OnActivatedAsync();
        workspace.List.SelectedStatusFilter = workspace.List.StatusFilterOptions.Single(
            option => option.ApiStatus == OrderStatus.Ready);
        await WaitUntilAsync(() => !workspace.List.IsBusy && workspace.List.Orders.Count == 1);

        await workspace.OpenOrderDetailAsync(workspace.List.Orders[0].Order);
        var detail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);

        // 412 Precondition Failed -> shows stale banner; Reload clears it.
        fake.DispatchShipmentAsyncHandler = (_, _, _, _) =>
            throw new ApiException("PRECONDITION_FAILED", 412);
        detail.Carrier = "Estafeta";
        detail.TrackingNumber = "EST-123";
        await detail.DispatchShipmentCommand.ExecuteAsync();
        Assert.True(detail.ShowStaleBanner);
        Assert.Contains("cambió", detail.ErrorMessage);

        await detail.ReloadCommand.ExecuteAsync();
        Assert.False(detail.ShowStaleBanner);

        // 422 with server field errors -> maps inline to Carrier & TrackingNumber.
        fake.DispatchShipmentAsyncHandler = (_, _, _, _) => throw new ApiException(
            "UNPROCESSABLE_ENTITY",
            422,
            validationErrors: ["carrier: invalid", "trackingNumber: invalid"]);
        await detail.DispatchShipmentCommand.ExecuteAsync();
        Assert.NotEmpty(detail.GetFirstError(nameof(OrderDetailViewModel.Carrier)));
        Assert.NotEmpty(detail.GetFirstError(nameof(OrderDetailViewModel.TrackingNumber)));

        // 409 Conflict -> clear message, no stale banner.
        fake.DispatchShipmentAsyncHandler = (_, _, _, _) => throw new ApiException("CONFLICT", 409);
        await detail.DispatchShipmentCommand.ExecuteAsync();
        Assert.False(detail.ShowStaleBanner);
        Assert.Contains("despacho", detail.ErrorMessage);

        // Applying an update that leaves the active status filter removes the row from list.
        workspace.List.SelectedOrder = workspace.List.Orders[0];
        workspace.List.ApplyUpdatedOrder(current with
        {
            Status = OrderStatus.Delivered,
            Version = 8
        });
        Assert.Empty(workspace.List.Orders);
        Assert.Null(workspace.List.SelectedOrder);
        Assert.Equal(0, workspace.List.TotalOrders);
    }

    [Fact]
    public async Task FulfillmentGuidanceAndErrorMessagesCoverAllStatesAndCodes()
    {
        var pickup = FakeOrdersClient.CreateSamplePickupDetail();
        var fake = new FakeOrdersClient();
        var service = new OrdersService(fake);

        using var detail = new OrderDetailViewModel(service, pickup.OrderId, pickup.Folio,
            new FakeFulfillmentInteractionService());

        fake.GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(
            pickup with
            {
                Status = OrderStatus.PendingPayment,
                PaymentStatus = OrderPaymentStatus.Pending
            }, "\"v1\""));
        await detail.LoadAsync();
        Assert.Contains("automática", detail.FulfillmentGuidanceText);

        fake.GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(
            pickup with
            {
                Status = OrderStatus.Cancelled,
                PaymentStatus = OrderPaymentStatus.Cancelled
            }, "\"v2\""));
        await detail.LoadAsync();
        Assert.Equal("Cancelado", detail.PaymentStatusText);
        Assert.Contains("cancelado", detail.FulfillmentGuidanceText, StringComparison.OrdinalIgnoreCase);

        fake.GetOrderAsyncHandler = (_, _) => Task.FromResult(new VersionedResource<OrderDetail>(
            pickup with
            {
                CancellationPending = true
            }, "\"v2\""));
        await detail.LoadAsync();
        Assert.Contains("cancelación está en proceso", detail.FulfillmentGuidanceText, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("transición", OrdersErrorMessages.For(new ApiException("CONFLICT", 409), OrdersOperation.ChangeStatus));
        Assert.Contains("Enviado con paquetería", OrdersErrorMessages.For(new ApiException("CONFLICT", 409), OrdersOperation.ConfirmDelivery));
        Assert.Contains("If-Match", OrdersErrorMessages.For(new ApiException("PRECONDITION_REQUIRED", 428), OrdersOperation.ChangeStatus));
        Assert.Contains("cambió", OrdersErrorMessages.For(new ApiException("HTTP_412", 412), OrdersOperation.ChangeStatus));
        Assert.Contains("If-Match", OrdersErrorMessages.For(new ApiException("HTTP_428", 428), OrdersOperation.ChangeStatus));
        Assert.Contains("datos ingresados", OrdersErrorMessages.For(new ApiException("HTTP_422", 422), OrdersOperation.DispatchShipment));
        Assert.Contains("conflicto", OrdersErrorMessages.For(new ApiException("HTTP_409", 409), OrdersOperation.List));

        Assert.Contains("Paquetería", OrdersErrorMessages.FormatFieldError("carrier", "bad"));
        Assert.Contains("guía", OrdersErrorMessages.FormatFieldError("trackingNumber", "bad"));
        Assert.Contains("estado destino", OrdersErrorMessages.FormatFieldError("status", "bad"));
        Assert.Equal("Valor no válido.", OrdersErrorMessages.FormatFieldError("other", ""));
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

    private sealed class FakeFulfillmentInteractionService : IOrderFulfillmentInteractionService
    {
        public bool ConfirmResult
        {
            get; set;
        }

        public bool ConfirmAction(string title, string message) => ConfirmResult;
    }
}
