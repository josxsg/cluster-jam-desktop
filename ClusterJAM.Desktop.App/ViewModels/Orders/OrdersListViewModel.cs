using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrdersListViewModel : ObservableObject, IDisposable
{
    private readonly OrdersService _ordersService;
    private CancellationTokenSource _sessionCts = new();
    private CancellationTokenSource? _loadCts;
    private long _requestVersion;
    private OrderStatusFilterOption _selectedStatusFilter;
    private int _selectedPageSize = OrdersValidation.DefaultPageSize;
    private int _currentPage;
    private int _totalPages;
    private long _totalOrders;
    private OrderSummaryRowViewModel? _selectedOrder;
    private string _errorMessage = "";
    private bool _isBusy;
    private bool _hasLoadedOnce;
    private bool _disposed;

    public OrdersListViewModel(OrdersService ordersService)
    {
        _ordersService = ordersService;
        StatusFilterOptions =
        [
            new OrderStatusFilterOption(null, "Todos los estados"),
            new OrderStatusFilterOption(OrderStatus.PendingPayment, "Pendiente de pago"),
            new OrderStatusFilterOption(OrderStatus.Confirmed, "Confirmado"),
            new OrderStatusFilterOption(OrderStatus.Production, "Producción"),
            new OrderStatusFilterOption(OrderStatus.Ready, "Listo"),
            new OrderStatusFilterOption(OrderStatus.Delivered, "Entregado"),
            new OrderStatusFilterOption(OrderStatus.Cancelled, "Cancelado")
        ];
        _selectedStatusFilter = StatusFilterOptions[0];
        PageSizeOptions = [10, 20, 50];

        ReloadCommand = new AsyncRelayCommand(() => LoadPageAsync(_currentPage), () => !IsBusy, HandleError);
        PreviousPageCommand = new AsyncRelayCommand(() => LoadPageAsync(_currentPage - 1),
            () => !IsBusy && HasPreviousPage, HandleError);
        NextPageCommand = new AsyncRelayCommand(() => LoadPageAsync(_currentPage + 1),
            () => !IsBusy && HasNextPage, HandleError);
        ClearFiltersCommand = new AsyncRelayCommand(ClearFiltersAsync, () => !IsBusy && HasActiveFilter, HandleError);
        OpenDetailCommand = new RelayCommand(_ => RequestOpenDetail(), () => SelectedOrder is not null && !IsBusy);
    }

    public event EventHandler<OrderSummary>? OrderDetailRequested;

    public ObservableCollection<OrderSummaryRowViewModel> Orders { get; } = [];

    public ObservableCollection<OrderSummaryRowViewModel> ActiveOrders { get; } = [];

    public ObservableCollection<OrderSummaryRowViewModel> CancelledOrders { get; } = [];

    public bool HasActiveOrders => ActiveOrders.Count > 0;

    public bool HasCancelledOrders => CancelledOrders.Count > 0;

    public string ActiveOrdersHeader => $"{OrderSummaryRowViewModel.ActiveGroupLabel} ({ActiveOrders.Count})";

    public string CancelledOrdersHeader => $"{OrderSummaryRowViewModel.CancelledGroupLabel} ({CancelledOrders.Count})";

    public IReadOnlyList<OrderStatusFilterOption> StatusFilterOptions
    {
        get;
    }

    public IReadOnlyList<int> PageSizeOptions
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public AsyncRelayCommand PreviousPageCommand
    {
        get;
    }

    public AsyncRelayCommand NextPageCommand
    {
        get;
    }

    public AsyncRelayCommand ClearFiltersCommand
    {
        get;
    }

    public RelayCommand OpenDetailCommand
    {
        get;
    }

    public OrderStatusFilterOption SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedStatusFilter, value))
            {
                OnPropertyChanged(nameof(HasActiveFilter));
                OnPropertyChanged(nameof(EmptyStateMessage));
                ClearFiltersCommand.NotifyCanExecuteChanged();
                if (_hasLoadedOnce && !_disposed)
                {
                    _ = LoadPageSafelyAsync(0);
                }
            }
        }
    }

    public int SelectedPageSize
    {
        get => _selectedPageSize;
        set
        {
            if (value is >= OrdersValidation.MinPageSize and <= OrdersValidation.MaxPageSize
                && SetProperty(ref _selectedPageSize, value))
            {
                if (_hasLoadedOnce && !_disposed)
                {
                    _ = LoadPageSafelyAsync(0);
                }
            }
        }
    }

    public OrderSummaryRowViewModel? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (SetProperty(ref _selectedOrder, value))
            {
                OnPropertyChanged(nameof(SelectedActiveOrder));
                OnPropertyChanged(nameof(SelectedCancelledOrder));
                OpenDetailCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public OrderSummaryRowViewModel? SelectedActiveOrder
    {
        get => SelectedOrder is { IsCancelled: false } active ? active : null;
        set
        {
            if (value is not null)
            {
                SelectedOrder = value;
            }
            else if (SelectedOrder is { IsCancelled: false })
            {
                SelectedOrder = null;
            }
        }
    }

    public OrderSummaryRowViewModel? SelectedCancelledOrder
    {
        get => SelectedOrder is { IsCancelled: true } cancelled ? cancelled : null;
        set
        {
            if (value is not null)
            {
                SelectedOrder = value;
            }
            else if (SelectedOrder is { IsCancelled: true })
            {
                SelectedOrder = null;
            }
        }
    }

    public int CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                NotifyPaginationChanged();
            }
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        private set
        {
            if (SetProperty(ref _totalPages, value))
            {
                NotifyPaginationChanged();
            }
        }
    }

    public long TotalOrders
    {
        get => _totalOrders;
        private set
        {
            if (SetProperty(ref _totalOrders, value))
            {
                OnPropertyChanged(nameof(PageSummary));
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(ShowEmptyState));
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public bool HasActiveFilter => SelectedStatusFilter.ApiStatus is not null;

    public bool HasPreviousPage => CurrentPage > 0;

    public bool HasNextPage => TotalPages > 0 && CurrentPage + 1 < TotalPages;

    public bool ShowEmptyState => _hasLoadedOnce && !IsBusy && string.IsNullOrEmpty(ErrorMessage) && Orders.Count == 0;

    public string EmptyStateTitle => HasActiveFilter
        ? "No hay pedidos con el estado seleccionado"
        : "Todavía no hay pedidos registrados";

    public string EmptyStateMessage => HasActiveFilter
        ? "Cambia el filtro de estado o recarga el listado para consultar otros pedidos."
        : "Cuando existan pedidos confirmados o pendientes en el sistema aparecerán aquí.";

    public string PageSummary => TotalOrders == 0
        ? "0 pedidos encontrados"
        : $"Página {CurrentPage + 1} de {Math.Max(1, TotalPages)} · {TotalOrders} pedido(s) en total";

    public Task EnsureLoadedAsync() =>
        _hasLoadedOnce ? Task.CompletedTask : LoadPageAsync(0);

    public async Task LoadPageAsync(int page)
    {
        if (_disposed)
        {
            return;
        }

        var targetPage = Math.Max(OrdersValidation.MinPage, page);
        var requestVersion = ++_requestVersion;
        var sessionToken = _sessionCts.Token;

        CancelInFlightLoad();
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
        _loadCts = loadCts;

        var statusFilter = SelectedStatusFilter.ApiStatus;
        var pageSize = SelectedPageSize;

        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var result = await _ordersService.ListOrdersAsync(statusFilter, targetPage, pageSize, loadCts.Token);
            if (!IsCurrentRequest(requestVersion, sessionToken))
            {
                return;
            }

            ApplyPage(result);
            _hasLoadedOnce = true;
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || sessionToken.IsCancellationRequested)
        {
            // Cancelled by newer filter/page navigation, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentRequest(requestVersion, sessionToken))
            {
                ErrorMessage = OrdersErrorMessages.For(error, OrdersOperation.List);
            }
        }
        catch (ArgumentException error)
        {
            if (IsCurrentRequest(requestVersion, sessionToken))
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

            if (IsCurrentRequest(requestVersion, sessionToken))
            {
                IsBusy = false;
                OnPropertyChanged(nameof(EmptyStateTitle));
                OnPropertyChanged(nameof(EmptyStateMessage));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    public void Reset()
    {
        _requestVersion++;
        CancelInFlightLoad();
        _sessionCts.Cancel();
        _sessionCts.Dispose();
        _sessionCts = new CancellationTokenSource();

        _hasLoadedOnce = false;
        Orders.Clear();
        ActiveOrders.Clear();
        CancelledOrders.Clear();
        NotifySectionsChanged();
        SelectedOrder = null;
        _selectedStatusFilter = StatusFilterOptions[0];
        OnPropertyChanged(nameof(SelectedStatusFilter));
        OnPropertyChanged(nameof(HasActiveFilter));
        _selectedPageSize = OrdersValidation.DefaultPageSize;
        OnPropertyChanged(nameof(SelectedPageSize));
        CurrentPage = 0;
        TotalPages = 0;
        TotalOrders = 0;
        ErrorMessage = "";
        IsBusy = false;
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateMessage));
        OnPropertyChanged(nameof(ShowEmptyState));
        NotifyCommands();
    }

    public void ApplyUpdatedOrder(OrderDetail updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        var summary = new OrderSummary(
            updated.OrderId,
            updated.Folio,
            updated.Status,
            updated.TotalCents,
            updated.Currency,
            updated.CreatedAt,
            updated.Version,
            updated.ProductionPending,
            updated.CancellationReason);

        var matchesFilter = SelectedStatusFilter.ApiStatus is null
            || string.Equals(SelectedStatusFilter.ApiStatus, updated.Status, StringComparison.Ordinal);

        for (var index = 0; index < Orders.Count; index++)
        {
            if (Orders[index].OrderId != updated.OrderId)
            {
                continue;
            }

            if (matchesFilter)
            {
                var updatedRow = new OrderSummaryRowViewModel(summary);
                var wasSelected = SelectedOrder?.OrderId == updated.OrderId;
                Orders[index] = updatedRow;
                RebuildSections();
                if (wasSelected)
                {
                    SelectedOrder = updatedRow;
                }
            }
            else
            {
                if (SelectedOrder?.OrderId == updated.OrderId)
                {
                    SelectedOrder = null;
                }
                Orders.RemoveAt(index);
                RebuildSections();
                if (TotalOrders > 0)
                {
                    TotalOrders--;
                }
                OnPropertyChanged(nameof(ShowEmptyState));
            }
            return;
        }
    }

    private async Task LoadPageSafelyAsync(int page)
    {
        try
        {
            await LoadPageAsync(page);
        }
        catch (Exception error)
        {
            HandleError(error);
        }
    }

    private Task ClearFiltersAsync()
    {
        if (_selectedStatusFilter.ApiStatus is null)
        {
            return Task.CompletedTask;
        }
        _selectedStatusFilter = StatusFilterOptions[0];
        OnPropertyChanged(nameof(SelectedStatusFilter));
        OnPropertyChanged(nameof(HasActiveFilter));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateMessage));
        ClearFiltersCommand.NotifyCanExecuteChanged();
        return LoadPageAsync(0);
    }

    private void ApplyPage(IndexedPage<OrderSummary> page)
    {
        var previousSelectedId = SelectedOrder?.OrderId;
        Orders.Clear();
        foreach (var row in page.Items
            .Select(item => new OrderSummaryRowViewModel(item))
            .OrderBy(item => item.GroupOrder))
        {
            Orders.Add(row);
        }
        RebuildSections();

        CurrentPage = page.Page;
        TotalPages = page.TotalPages;
        TotalOrders = page.Total;

        SelectedOrder = previousSelectedId is { } selectedId
            ? Orders.FirstOrDefault(row => row.OrderId == selectedId)
            : null;

        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateMessage));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(PageSummary));
    }

    private void RebuildSections()
    {
        ActiveOrders.Clear();
        CancelledOrders.Clear();
        foreach (var row in Orders)
        {
            if (row.IsCancelled)
            {
                CancelledOrders.Add(row);
            }
            else
            {
                ActiveOrders.Add(row);
            }
        }
        NotifySectionsChanged();
    }

    private void NotifySectionsChanged()
    {
        OnPropertyChanged(nameof(HasActiveOrders));
        OnPropertyChanged(nameof(HasCancelledOrders));
        OnPropertyChanged(nameof(ActiveOrdersHeader));
        OnPropertyChanged(nameof(CancelledOrdersHeader));
    }

    private void RequestOpenDetail()
    {
        if (SelectedOrder is { } row)
        {
            OrderDetailRequested?.Invoke(this, row.Order);
        }
    }

    private bool IsCurrentRequest(long requestVersion, CancellationToken sessionToken) =>
        !_disposed && requestVersion == _requestVersion && !sessionToken.IsCancellationRequested;

    private void CancelInFlightLoad()
    {
        if (_loadCts is not null)
        {
            _loadCts.Cancel();
            _loadCts = null;
        }
    }

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && (_disposed || _sessionCts.IsCancellationRequested))
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => OrdersErrorMessages.For(api, OrdersOperation.List),
            _ => "Ocurrió un error inesperado al consultar los pedidos."
        };
    }

    private void NotifyPaginationChanged()
    {
        OnPropertyChanged(nameof(HasPreviousPage));
        OnPropertyChanged(nameof(HasNextPage));
        OnPropertyChanged(nameof(PageSummary));
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        ClearFiltersCommand.NotifyCanExecuteChanged();
        OpenDetailCommand.NotifyCanExecuteChanged();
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
        _sessionCts.Cancel();
        _sessionCts.Dispose();
    }
}
