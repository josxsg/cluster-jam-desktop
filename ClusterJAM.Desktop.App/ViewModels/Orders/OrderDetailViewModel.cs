using System.Collections.ObjectModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrderDetailViewModel : ObservableObject, IDisposable
{
    private readonly OrdersService _ordersService;
    private readonly Guid _orderId;
    private CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _loadCts;
    private long _requestVersion;
    private OrderDetail? _order;
    private OrderLineRowViewModel? _selectedLine;
    private string? _etag;
    private string _errorMessage = "";
    private bool _isBusy;
    private bool _disposed;

    public OrderDetailViewModel(OrdersService ordersService, Guid orderId, string? initialFolio = null)
    {
        _ordersService = ordersService;
        _orderId = orderId;
        InitialFolio = string.IsNullOrWhiteSpace(initialFolio) ? orderId.ToString("D") : initialFolio.Trim();

        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty));
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy, HandleError);
        OpenManufacturingCommand = new RelayCommand(
            _ => RequestOpenManufacturing(),
            () => !IsBusy && Order is not null && SelectedLine is not null);
    }

    public event EventHandler? BackRequested;
    public event EventHandler<(OrderDetail Order, OrderLineItem Line)>? LineManufacturingRequested;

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
        private set => SetProperty(ref _etag, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                ReloadCommand.NotifyCanExecuteChanged();
                OpenManufacturingCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public bool HasOrder => Order is not null;

    public string HeaderTitle => Order is not null ? $"Pedido {Order.Folio}" : $"Pedido {InitialFolio}";

    public string CreatedAtText => Order is not null
        ? FormatDateTime(Order.CreatedAt)
        : "";

    public string PaymentStatusText => FormatPaymentStatus(Order?.PaymentStatus);

    public string PaymentReadOnlyNotice =>
        "La confirmación del pago es automática y corresponde al sistema.";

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
        try
        {
            var resource = await _ordersService.GetOrderAsync(_orderId, loadCts.Token);
            if (!IsCurrentRequest(requestVersion, lifetimeToken))
            {
                return;
            }

            ETag = resource.ETag;
            var previousLineId = SelectedLine?.LineId;
            Lines.Clear();
            foreach (var line in resource.Value.Lines)
            {
                Lines.Add(new OrderLineRowViewModel(line));
            }
            Order = resource.Value;
            SelectedLine = previousLineId is { } lineId
                ? Lines.FirstOrDefault(row => row.LineId == lineId) ?? Lines.FirstOrDefault()
                : Lines.FirstOrDefault();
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
        ErrorMessage = "";
        IsBusy = false;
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
        OnPropertyChanged(nameof(PendingFlagsNotice));
        OnPropertyChanged(nameof(HasShippingAddress));
        OnPropertyChanged(nameof(ShippingAddressSummary));
        OnPropertyChanged(nameof(HasShipment));
        OnPropertyChanged(nameof(ShipmentDetailsSummary));
        OnPropertyChanged(nameof(ProductionTimelineSummary));
        OpenManufacturingCommand.NotifyCanExecuteChanged();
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
            "PENDIENTE" => "Pendiente",
            "CONFIRMADO" or "PAGADO" or "COMPLETADO" => "Confirmado",
            "FALLIDO" or "RECHAZADO" => "Rechazado / fallido",
            "REEMBOLSADO" => "Reembolsado",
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
            _ => "Ocurrió un error inesperado al cargar el detalle del pedido."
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
