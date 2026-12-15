using System.Collections.ObjectModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrderDetailViewModel : ValidatableObservableObject, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> DispatchFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["carrier"] = nameof(Carrier),
            ["trackingNumber"] = nameof(TrackingNumber)
        };

    private readonly OrdersService _ordersService;
    private readonly IOrderFulfillmentInteractionService _interactions;
    private readonly Guid _orderId;
    private CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _loadCts;
    private long _requestVersion;
    private OrderDetail? _order;
    private OrderLineRowViewModel? _selectedLine;
    private string? _etag;
    private string _carrier = "";
    private string _trackingNumber = "";
    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _showStaleBanner;
    private bool _isBusy;
    private bool _isMutating;
    private bool _disposed;

    public OrderDetailViewModel(
        OrdersService ordersService,
        Guid orderId,
        string? initialFolio = null,
        IOrderFulfillmentInteractionService? interactions = null)
    {
        _ordersService = ordersService;
        _orderId = orderId;
        _interactions = interactions ?? new WpfOrderFulfillmentInteractionService();
        InitialFolio = string.IsNullOrWhiteSpace(initialFolio) ? orderId.ToString("D") : initialFolio.Trim();

        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty));
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy && !IsMutating, HandleError);
        OpenManufacturingCommand = new RelayCommand(
            _ => RequestOpenManufacturing(),
            () => !IsBusy && !IsMutating && Order is not null && SelectedLine is not null);
        AdvanceStatusCommand = new AsyncRelayCommand(
            AdvanceStatusAsync,
            () => !IsBusy && !IsMutating && ShowStatusTransitionButton && !string.IsNullOrWhiteSpace(ETag),
            HandleError);
        DispatchShipmentCommand = new AsyncRelayCommand(
            DispatchShipmentAsync,
            () => !IsBusy && !IsMutating && ShowShipmentDispatchForm && !string.IsNullOrWhiteSpace(ETag),
            HandleError);
        ConfirmDeliveryCommand = new AsyncRelayCommand(
            ConfirmDeliveryAsync,
            () => !IsBusy && !IsMutating && ShowShipmentDeliveryButton && !string.IsNullOrWhiteSpace(ETag),
            HandleError);
    }

    public event EventHandler? BackRequested;
    public event EventHandler<(OrderDetail Order, OrderLineItem Line)>? LineManufacturingRequested;
    public event EventHandler<OrderDetail>? OrderUpdated;

    public Guid OrderId => _orderId;

    public string InitialFolio
    {
        get;
    }

    public ObservableCollection<OrderLineRowViewModel> Lines { get; } = [];

    public RelayCommand BackCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public RelayCommand OpenManufacturingCommand
    {
        get;
    }

    public AsyncRelayCommand AdvanceStatusCommand
    {
        get;
    }

    public AsyncRelayCommand DispatchShipmentCommand
    {
        get;
    }

    public AsyncRelayCommand ConfirmDeliveryCommand
    {
        get;
    }

    public OrderLineRowViewModel? SelectedLine
    {
        get => _selectedLine;
        set
        {
            if (SetProperty(ref _selectedLine, value))
            {
                OpenManufacturingCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public OrderDetail? Order
    {
        get => _order;
        private set
        {
            if (SetProperty(ref _order, value))
            {
                NotifyOrderChanged();
            }
        }
    }

    public string? ETag
    {
        get => _etag;
        private set
        {
            if (SetProperty(ref _etag, value))
            {
                NotifyCommands();
            }
        }
    }

    public string Carrier
    {
        get => _carrier;
        set
        {
            if (SetProperty(ref _carrier, value))
            {
                ClearErrors(nameof(Carrier));
            }
        }
    }

    public string TrackingNumber
    {
        get => _trackingNumber;
        set
        {
            if (SetProperty(ref _trackingNumber, value))
            {
                ClearErrors(nameof(TrackingNumber));
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string SuccessMessage
    {
        get => _successMessage;
        private set => SetProperty(ref _successMessage, value);
    }

    public bool ShowStaleBanner
    {
        get => _showStaleBanner;
        private set => SetProperty(ref _showStaleBanner, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        }
    }

    public bool IsMutating
    {
        get => _isMutating;
        private set
        {
            if (SetProperty(ref _isMutating, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy && !IsMutating;

    public bool HasOrder => Order is not null;

    public string HeaderTitle => Order is not null ? $"Pedido {Order.Folio}" : $"Pedido {InitialFolio}";

    public string CreatedAtText => Order is not null
        ? FormatDateTime(Order.CreatedAt)
        : "";

    public string PaymentStatusText => FormatPaymentStatus(Order?.PaymentStatus);

    public bool ShowCancellationReason => Order is not null
        && (string.Equals(Order.Status, OrderStatus.Cancelled, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(Order.CancellationReason));

    public string CancellationReasonText => Order is not null
        ? OrderSummaryRowViewModel.FormatCancellationReason(Order.Status, Order.CancellationReason)
        : "";

    public string PaymentReadOnlyNotice
    {
        get;
    } =
        "La confirmación del pago es automática y corresponde al sistema.";

    public OrderFulfillmentAction AvailableAction =>
        Order is not null ? OrderFulfillmentPolicy.GetAvailableAction(Order) : OrderFulfillmentAction.None;

    public bool ShowStatusTransitionButton => AvailableAction is
        OrderFulfillmentAction.StartProduction
        or OrderFulfillmentAction.MarkReady
        or OrderFulfillmentAction.MarkPickupDelivered;

    public string StatusTransitionButtonLabel => AvailableAction switch
    {
        OrderFulfillmentAction.StartProduction => "Iniciar producción",
        OrderFulfillmentAction.MarkReady => "Marcar como listo",
        OrderFulfillmentAction.MarkPickupDelivered => "Confirmar entrega en tienda",
        _ => ""
    };

    public bool ShowShipmentDispatchForm => AvailableAction == OrderFulfillmentAction.DispatchShipment;

    public bool ShowShipmentDeliveryButton => AvailableAction == OrderFulfillmentAction.ConfirmShipmentDelivery;

    public string FulfillmentGuidanceText
    {
        get
        {
            if (Order is null)
            {
                return "";
            }
            if (Order.CancellationPending)
            {
                return "La cancelación está en proceso. No se permiten cambios operativos mientras se resuelve.";
            }
            if (Order.ProductionPending)
            {
                return "Producción solicitada: esperando confirmación de consumo de stock en Catálogo. Recarga el pedido para ver el avance.";
            }

            return AvailableAction switch
            {
                OrderFulfillmentAction.StartProduction =>
                    "Pago confirmado. Al iniciar producción se solicitará el consumo definitivo del inventario y dejará de permitirse la cancelación.",
                OrderFulfillmentAction.MarkReady =>
                    "El pedido está en producción. Márcalo como Listo al concluir su preparación para habilitar recolección o envío.",
                OrderFulfillmentAction.MarkPickupDelivered =>
                    "Pedido listo para recolección en tienda. Confirma la entrega cuando el cliente recoja sus prendas.",
                OrderFulfillmentAction.DispatchShipment =>
                    "Pedido listo para envío. Registra la paquetería y el número de guía (una vez guardados son inmutables).",
                OrderFulfillmentAction.ConfirmShipmentDelivery =>
                    "Pedido despachado con paquetería. Confirma la entrega manual una vez completada la recepción.",
                _ => Order.Status switch
                {
                    OrderStatus.PendingPayment =>
                        "Pago pendiente de confirmación automática por el sistema. No existen acciones manuales de cobro.",
                    OrderStatus.Delivered =>
                        "Pedido entregado. No hay acciones operativas pendientes.",
                    OrderStatus.Cancelled =>
                        !string.IsNullOrWhiteSpace(Order.CancellationReason)
                            ? $"Pedido cancelado ({CancellationReasonText}). Se conserva como registro histórico de solo lectura."
                            : "Pedido cancelado. Se conserva como registro histórico de solo lectura.",
                    _ => "Sin acciones operativas disponibles para el estado actual del pedido."
                }
            };
        }
    }

    public string PendingFlagsNotice
    {
        get
        {
            if (Order is null)
            {
                return "";
            }
            if (Order.ProductionPending && Order.CancellationPending)
            {
                return "Producción y cancelación pendientes de confirmación del sistema.";
            }
            if (Order.ProductionPending)
            {
                return "Producción solicitada: esperando confirmación de consumo de inventario.";
            }
            if (Order.CancellationPending)
            {
                return "Cancelación en proceso: esperando confirmación de compensación.";
            }
            return "";
        }
    }

    public bool HasShippingAddress => Order?.Delivery.Address is not null;

    public string ShippingAddressSummary
    {
        get
        {
            var address = Order?.Delivery.Address;
            if (address is null)
            {
                return "";
            }

            var streetLine = string.IsNullOrWhiteSpace(address.InteriorNumber)
                ? $"{address.Street} {address.ExteriorNumber}"
                : $"{address.Street} {address.ExteriorNumber}, Int. {address.InteriorNumber}";
            var recipientPrefix = string.IsNullOrWhiteSpace(address.Recipient)
                ? ""
                : $"{address.Recipient} · ";
            return $"{recipientPrefix}{streetLine}, Col. {address.Neighborhood}, "
                + $"{address.Municipality}, {address.State} C.P. {address.PostalCode}, {address.Country}";
        }
    }

    public bool HasShipment => Order?.Shipment is not null;

    public string ShipmentDetailsSummary
    {
        get
        {
            var shipment = Order?.Shipment;
            if (shipment is null)
            {
                return "";
            }

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(shipment.Carrier))
            {
                parts.Add($"Paquetería: {shipment.Carrier}");
            }
            if (!string.IsNullOrWhiteSpace(shipment.TrackingNumber))
            {
                parts.Add($"Guía: {shipment.TrackingNumber}");
            }
            if (shipment.DispatchedAt is { } dispatchedAt)
            {
                parts.Add($"Enviado: {FormatDateTime(dispatchedAt)}");
            }
            if (shipment.DeliveredAt is { } deliveredAt)
            {
                parts.Add($"Entregado: {FormatDateTime(deliveredAt)}");
            }

            return parts.Count > 0 ? string.Join(" · ", parts) : "Sin datos de despacho registrados.";
        }
    }

    public string ProductionTimelineSummary
    {
        get
        {
            var production = Order?.Production;
            if (production is null)
            {
                return "";
            }

            var parts = new List<string>();
            if (production.RequestedAt is { } requested)
            {
                parts.Add($"Solicitada: {FormatDateTime(requested)}");
            }
            if (production.StartedAt is { } started)
            {
                parts.Add($"Iniciada: {FormatDateTime(started)}");
            }
            if (production.ReadyAt is { } ready)
            {
                parts.Add($"Lista: {FormatDateTime(ready)}");
            }
            if (production.DeliveredAt is { } delivered)
            {
                parts.Add($"Entregada: {FormatDateTime(delivered)}");
            }

            return parts.Count > 0 ? string.Join(" · ", parts) : "Sin eventos de producción registrados todavía.";
        }
    }

    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }

        var requestVersion = ++_requestVersion;
        var lifetimeToken = _lifetime.Token;

        CancelInFlightLoad();
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        _loadCts = loadCts;

        IsBusy = true;
        ErrorMessage = "";
        ShowStaleBanner = false;
        ClearErrors();
        try
        {
            var resource = await _ordersService.GetOrderAsync(_orderId, loadCts.Token);
            if (!IsCurrentRequest(requestVersion, lifetimeToken))
            {
                return;
            }

            ApplyOrder(resource.Value, resource.ETag);
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || lifetimeToken.IsCancellationRequested)
        {
            // Cancelled by reload, navigation back, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                ErrorMessage = OrdersErrorMessages.For(error, OrdersOperation.ReadDetail);
            }
        }
        catch (ArgumentException error)
        {
            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                ErrorMessage = error.Message;
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCts, loadCts))
            {
                _loadCts = null;
            }
            loadCts.Dispose();

            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                IsBusy = false;
            }
        }
    }

    private async Task AdvanceStatusAsync()
    {
        if (_disposed || Order is null || string.IsNullOrWhiteSpace(ETag))
        {
            return;
        }

        var action = AvailableAction;
        var targetStatus = OrderFulfillmentPolicy.TargetStatusFor(action);
        if (targetStatus is null)
        {
            return;
        }

        var (title, confirmation) = action switch
        {
            OrderFulfillmentAction.StartProduction => (
                "Iniciar producción",
                $"¿Confirmas iniciar la producción del pedido {Order.Folio}? Se solicitará el consumo del inventario reservado y el cliente ya no podrá cancelarlo."),
            OrderFulfillmentAction.MarkReady => (
                "Marcar pedido como listo",
                $"¿Confirmas marcar el pedido {Order.Folio} como Listo?"),
            _ => (
                "Confirmar entrega en tienda",
                $"¿Confirmas que el pedido {Order.Folio} fue entregado al cliente en tienda?")
        };

        if (!_interactions.ConfirmAction(title, confirmation))
        {
            return;
        }

        await ExecuteMutationAsync(
            OrdersOperation.ChangeStatus,
            async token =>
            {
                var result = await _ordersService.ChangeOrderStatusAsync(_orderId, ETag, targetStatus, token);
                ApplyOrder(result.Order, result.ETag);
                SuccessMessage = result.AcceptedPending
                    ? "Producción solicitada (202). Esperando confirmación de inventario; recarga para ver el avance."
                    : targetStatus switch
                    {
                        OrderStatus.Production => "Pedido en producción.",
                        OrderStatus.Ready => "Pedido marcado como Listo.",
                        _ => "Pedido marcado como Entregado."
                    };
                OrderUpdated?.Invoke(this, result.Order);
            });
    }

    private async Task DispatchShipmentAsync()
    {
        if (_disposed || Order is null || string.IsNullOrWhiteSpace(ETag) || !ShowShipmentDispatchForm)
        {
            return;
        }

        ClearErrors();
        ErrorMessage = "";
        SuccessMessage = "";
        if (!ValidateShipmentInputs(out var validCarrier, out var validTracking))
        {
            return;
        }

        if (!_interactions.ConfirmAction(
            "Registrar despacho de envío",
            $"¿Confirmas registrar el envío del pedido {Order.Folio} con «{validCarrier}» y guía «{validTracking}»? Estos datos serán inmutables."))
        {
            return;
        }

        await ExecuteMutationAsync(
            OrdersOperation.DispatchShipment,
            async token =>
            {
                var result = await _ordersService.DispatchShipmentAsync(
                    _orderId, ETag, validCarrier, validTracking, token);
                Carrier = "";
                TrackingNumber = "";
                ApplyOrder(result.Value, result.ETag);
                SuccessMessage = "Despacho registrado correctamente. El pedido permanece en Listo hasta confirmar entrega.";
                OrderUpdated?.Invoke(this, result.Value);
            });
    }

    private async Task ConfirmDeliveryAsync()
    {
        if (_disposed || Order is null || string.IsNullOrWhiteSpace(ETag) || !ShowShipmentDeliveryButton)
        {
            return;
        }

        if (!_interactions.ConfirmAction(
            "Confirmar entrega de envío",
            $"¿Confirmas que el envío del pedido {Order.Folio} ya fue entregado al destinatario? Esta acción marcará el pedido como Entregado."))
        {
            return;
        }

        await ExecuteMutationAsync(
            OrdersOperation.ConfirmDelivery,
            async token =>
            {
                var result = await _ordersService.ConfirmShipmentDeliveryAsync(_orderId, ETag, token);
                ApplyOrder(result.Value, result.ETag);
                SuccessMessage = "Entrega de envío confirmada. El pedido quedó como Entregado.";
                OrderUpdated?.Invoke(this, result.Value);
            });
    }

    private async Task ExecuteMutationAsync(OrdersOperation operation, Func<CancellationToken, Task> action)
    {
        var lifetimeToken = _lifetime.Token;
        IsMutating = true;
        ErrorMessage = "";
        SuccessMessage = "";
        ShowStaleBanner = false;
        try
        {
            await action(lifetimeToken);
        }
        catch (OperationCanceledException) when (_disposed || lifetimeToken.IsCancellationRequested)
        {
            // Cancelled by navigation back, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                HandleMutationApiError(error, operation);
            }
        }
        catch (ArgumentException error)
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                ErrorMessage = error.Message;
            }
        }
        finally
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                IsMutating = false;
            }
        }
    }

    private void HandleMutationApiError(ApiException error, OrdersOperation operation)
    {
        if (error.Status is 412 or 428
            || error.Code is "PRECONDITION_FAILED" or "PRECONDITION_REQUIRED")
        {
            ShowStaleBanner = true;
        }

        if ((error.Status == 422 || error.Code is "UNPROCESSABLE_ENTITY" or "VALIDATION_ERROR")
            && error.ValidationErrors.Count > 0)
        {
            ApplyServerValidationErrors(
                error.ValidationErrors,
                DispatchFieldMap,
                (field, _) => OrdersErrorMessages.FormatFieldError(field));
        }

        ErrorMessage = OrdersErrorMessages.For(error, operation);
    }

    private bool ValidateShipmentInputs(out string carrier, out string trackingNumber)
    {
        carrier = "";
        trackingNumber = "";
        var valid = true;

        try
        {
            carrier = OrdersValidation.ValidateCarrier(Carrier);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Carrier), error.Message);
            valid = false;
        }

        try
        {
            trackingNumber = OrdersValidation.ValidateTrackingNumber(TrackingNumber);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(TrackingNumber), error.Message);
            valid = false;
        }

        return valid;
    }

    private void ApplyOrder(OrderDetail detail, string etag)
    {
        ETag = etag;
        var previousLineId = SelectedLine?.LineId;
        Lines.Clear();
        foreach (var line in detail.Lines)
        {
            Lines.Add(new OrderLineRowViewModel(line));
        }
        Order = detail;
        SelectedLine = previousLineId is { } lineId
            ? Lines.FirstOrDefault(row => row.LineId == lineId) ?? Lines.FirstOrDefault()
            : Lines.FirstOrDefault();
    }

    public void Reset()
    {
        _requestVersion++;
        CancelInFlightLoad();
        if (!_disposed)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
            _lifetime = new CancellationTokenSource();
        }
        Lines.Clear();
        SelectedLine = null;
        ETag = null;
        Order = null;
        Carrier = "";
        TrackingNumber = "";
        ErrorMessage = "";
        SuccessMessage = "";
        ShowStaleBanner = false;
        ClearErrors();
        IsBusy = false;
        IsMutating = false;
    }

    private bool IsCurrentRequest(long requestVersion, CancellationToken lifetimeToken) =>
        !_disposed && requestVersion == _requestVersion && !lifetimeToken.IsCancellationRequested;

    private void CancelInFlightLoad()
    {
        if (_loadCts is not null)
        {
            _loadCts.Cancel();
            _loadCts = null;
        }
    }

    private void NotifyOrderChanged()
    {
        OnPropertyChanged(nameof(HasOrder));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(CreatedAtText));
        OnPropertyChanged(nameof(PaymentStatusText));
        OnPropertyChanged(nameof(ShowCancellationReason));
        OnPropertyChanged(nameof(CancellationReasonText));
        OnPropertyChanged(nameof(AvailableAction));
        OnPropertyChanged(nameof(ShowStatusTransitionButton));
        OnPropertyChanged(nameof(StatusTransitionButtonLabel));
        OnPropertyChanged(nameof(ShowShipmentDispatchForm));
        OnPropertyChanged(nameof(ShowShipmentDeliveryButton));
        OnPropertyChanged(nameof(FulfillmentGuidanceText));
        OnPropertyChanged(nameof(PendingFlagsNotice));
        OnPropertyChanged(nameof(HasShippingAddress));
        OnPropertyChanged(nameof(ShippingAddressSummary));
        OnPropertyChanged(nameof(HasShipment));
        OnPropertyChanged(nameof(ShipmentDetailsSummary));
        OnPropertyChanged(nameof(ProductionTimelineSummary));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        OpenManufacturingCommand.NotifyCanExecuteChanged();
        AdvanceStatusCommand.NotifyCanExecuteChanged();
        DispatchShipmentCommand.NotifyCanExecuteChanged();
        ConfirmDeliveryCommand.NotifyCanExecuteChanged();
    }

    private void RequestOpenManufacturing()
    {
        if (Order is { } order && SelectedLine is { } row)
        {
            LineManufacturingRequested?.Invoke(this, (order, row.Line));
        }
    }

    private static string FormatDateTime(DateTimeOffset value) =>
        value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private static string FormatPaymentStatus(string? paymentStatus) =>
        paymentStatus?.Trim().ToUpperInvariant() switch
        {
            null or "" => "Sin registro de pago",
            "PENDING" or "PENDIENTE" => "Pendiente",
            "PAID" or "CONFIRMADO" or "PAGADO" or "COMPLETADO" => "Confirmado",
            "FAILED" or "FALLIDO" or "RECHAZADO" => "Rechazado / fallido",
            "CANCELLED" or "CANCELADO" => "Cancelado",
            "REFUNDED" or "REEMBOLSADO" => "Reembolsado",
            "REEMBOLSO_PENDIENTE" => "Reembolso pendiente",
            _ => paymentStatus.Trim()
        };

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && (_disposed || _lifetime.IsCancellationRequested))
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => OrdersErrorMessages.For(api, OrdersOperation.ReadDetail),
            _ => "Ocurrió un error inesperado al procesar el pedido."
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _requestVersion++;
        CancelInFlightLoad();
        _lifetime.Cancel();
        _lifetime.Dispose();
        Lines.Clear();
        _etag = null;
        _order = null;
    }
}
