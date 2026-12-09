using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrdersWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly OrdersService _ordersService;
    private object _activeView;
    private OrderDetailViewModel? _activeDetail;
    private bool _disposed;

    public OrdersWorkspaceViewModel(OrdersService ordersService)
    {
        _ordersService = ordersService;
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

        DisposeActiveDetail();
        var detail = new OrderDetailViewModel(_ordersService, order.OrderId, order.Folio);
        detail.BackRequested += OnBackToListRequested;
        _activeDetail = detail;
        ActiveView = detail;
        await detail.LoadAsync();
    }

    public void ReturnToList()
    {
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

    private void OnBackToListRequested(object? sender, EventArgs args) => ReturnToList();

    private void DisposeActiveDetail()
    {
        if (_activeDetail is not null)
        {
            _activeDetail.BackRequested -= OnBackToListRequested;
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
        DisposeActiveDetail();
        List.OrderDetailRequested -= OnOrderDetailRequested;
        List.Dispose();
    }
}
