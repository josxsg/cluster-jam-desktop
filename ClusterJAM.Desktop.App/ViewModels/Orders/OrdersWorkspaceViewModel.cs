using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrdersWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly OrdersService _ordersService;
    private readonly IOrderArtifactInteractionService? _artifactInteractions;
    private readonly IOrderFulfillmentInteractionService? _fulfillmentInteractions;
    private object _activeView;
    private OrderDetailViewModel? _activeDetail;
    private OrderLineManufacturingViewModel? _activeManufacturing;
    private bool _disposed;

    public OrdersWorkspaceViewModel(
        OrdersService ordersService,
        IOrderArtifactInteractionService? artifactInteractions = null,
        IOrderFulfillmentInteractionService? fulfillmentInteractions = null)
    {
        _ordersService = ordersService;
        _artifactInteractions = artifactInteractions;
        _fulfillmentInteractions = fulfillmentInteractions;
        List = new OrdersListViewModel(ordersService);
        List.OrderDetailRequested += OnOrderDetailRequested;
        _activeView = List;
    }

    public string SectionTitle => "Pedidos";

    public OrdersListViewModel List
    {
        get;
    }

    public object ActiveView
    {
        get => _activeView;
        private set => SetProperty(ref _activeView, value);
    }

    public Task OnActivatedAsync() => List.EnsureLoadedAsync();

    public async Task OpenOrderDetailAsync(OrderSummary order)
    {
        if (_disposed)
        {
            return;
        }

        DisposeActiveManufacturing();
        DisposeActiveDetail();
        var detail = new OrderDetailViewModel(_ordersService, order.OrderId, order.Folio, _fulfillmentInteractions);
        detail.BackRequested += OnBackToListRequested;
        detail.LineManufacturingRequested += OnLineManufacturingRequested;
        detail.OrderUpdated += OnOrderUpdated;
        _activeDetail = detail;
        ActiveView = detail;
        await detail.LoadAsync();
    }

    public async Task OpenLineManufacturingAsync(OrderDetail order, OrderLineItem line)
    {
        if (_disposed)
        {
            return;
        }

        DisposeActiveManufacturing();
        var manufacturing = new OrderLineManufacturingViewModel(
            _ordersService,
            order.OrderId,
            order.Folio,
            line,
            _artifactInteractions);
        manufacturing.BackRequested += OnBackToDetailRequested;
        _activeManufacturing = manufacturing;
        ActiveView = manufacturing;
        await manufacturing.LoadAsync();
    }

    public void ReturnToDetail()
    {
        DisposeActiveManufacturing();
        ActiveView = _activeDetail is not null ? _activeDetail : List;
    }

    public void ReturnToList()
    {
        DisposeActiveManufacturing();
        DisposeActiveDetail();
        ActiveView = List;
    }

    public void OnSessionEnded()
    {
        ReturnToList();
        List.Reset();
    }

    private async void OnOrderDetailRequested(object? sender, OrderSummary order) =>
        await OpenOrderDetailAsync(order);

    private async void OnLineManufacturingRequested(object? sender, (OrderDetail Order, OrderLineItem Line) request) =>
        await OpenLineManufacturingAsync(request.Order, request.Line);

    private void OnBackToDetailRequested(object? sender, EventArgs args) => ReturnToDetail();

    private void OnBackToListRequested(object? sender, EventArgs args) => ReturnToList();

    private void OnOrderUpdated(object? sender, OrderDetail updated) => List.ApplyUpdatedOrder(updated);

    private void DisposeActiveManufacturing()
    {
        if (_activeManufacturing is not null)
        {
            _activeManufacturing.BackRequested -= OnBackToDetailRequested;
            _activeManufacturing.Dispose();
            _activeManufacturing = null;
        }
    }

    private void DisposeActiveDetail()
    {
        if (_activeDetail is not null)
        {
            _activeDetail.BackRequested -= OnBackToListRequested;
            _activeDetail.LineManufacturingRequested -= OnLineManufacturingRequested;
            _activeDetail.OrderUpdated -= OnOrderUpdated;
            _activeDetail.Dispose();
            _activeDetail = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeActiveManufacturing();
        DisposeActiveDetail();
        List.OrderDetailRequested -= OnOrderDetailRequested;
        List.Dispose();
    }
}
