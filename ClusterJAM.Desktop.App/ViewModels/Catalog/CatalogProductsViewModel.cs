using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class CatalogProductsViewModel : ObservableObject, IDisposable
{
    public const int DefaultPageSize = 20;

    private readonly CatalogService _catalog;
    private readonly List<CatalogProduct> _loadedProducts = [];
    private readonly HashSet<Guid> _loadedProductIds = [];
    private CancellationTokenSource _sessionCts = new();
    private CatalogReferences? _references;
    private Guid? _nextCursor;
    private string _searchText = "";
    private CatalogTypeFilterOption _selectedTypeFilter;
    private CatalogStatusFilterOption _selectedStatusFilter;
    private CatalogProductRowViewModel? _selectedProduct;
    private string _errorMessage = "";
    private string _infoMessage = "";
    private bool _isBusy;
    private bool _isLoadingMore;
    private bool _hasLoadedOnce;
    private bool _disposed;

    public CatalogProductsViewModel(CatalogService catalog)
    {
        _catalog = catalog;
        _selectedTypeFilter = new CatalogTypeFilterOption(null, "Todos los tipos");
        TypeFilterOptions = [_selectedTypeFilter];
        StatusFilterOptions =
        [
            new CatalogStatusFilterOption(null, "Todos los estados"),
            new CatalogStatusFilterOption(CatalogStatus.Draft, "Borrador"),
            new CatalogStatusFilterOption(CatalogStatus.Published, "Publicado"),
            new CatalogStatusFilterOption(CatalogStatus.Retired, "Retirado")
        ];
        _selectedStatusFilter = StatusFilterOptions[0];

        ReloadCommand = new AsyncRelayCommand(() => LoadInitialAsync(forceRefreshReferences: true),
            () => !IsBusy && !IsLoadingMore, HandleError);
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync,
            () => !IsBusy && !IsLoadingMore && HasMorePages, HandleError);
        ClearFiltersCommand = new RelayCommand(_ => ClearFilters(), () => HasActiveFilters);
        OpenDetailCommand = new RelayCommand(_ => RequestOpenDetail(), () => SelectedProduct is not null && !IsBusy);
        NewProductCommand = new RelayCommand(_ => RequestNewProduct(), () => !IsBusy);
        ManageReferencesCommand = new RelayCommand(_ => RequestManageReferences(), () => !IsBusy);
    }

    public event EventHandler<CatalogProduct>? ProductDetailRequested;
    public event EventHandler? CreateProductRequested;
    public event EventHandler? ManageReferencesRequested;

    public ObservableCollection<CatalogProductRowViewModel> FilteredProducts { get; } = [];

    public ObservableCollection<CatalogTypeFilterOption> TypeFilterOptions
    {
        get;
    }

    public IReadOnlyList<CatalogStatusFilterOption> StatusFilterOptions
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public AsyncRelayCommand LoadMoreCommand
    {
        get;
    }

    public RelayCommand ClearFiltersCommand
    {
        get;
    }

    public RelayCommand OpenDetailCommand
    {
        get;
    }

    public RelayCommand NewProductCommand
    {
        get;
    }

    public RelayCommand ManageReferencesCommand
    {
        get;
    }

    public CatalogReferences? References => _references;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilters();
            }
        }
    }

    public CatalogTypeFilterOption SelectedTypeFilter
    {
        get => _selectedTypeFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedTypeFilter, value))
            {
                ApplyFilters();
            }
        }
    }

    public CatalogStatusFilterOption SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedStatusFilter, value))
            {
                ApplyFilters();
            }
        }
    }

    public CatalogProductRowViewModel? SelectedProduct
    {
        get => _selectedProduct;
        set
        {
            if (SetProperty(ref _selectedProduct, value))
            {
                OpenDetailCommand.NotifyCanExecuteChanged();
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

    public string InfoMessage
    {
        get => _infoMessage;
        private set => SetProperty(ref _infoMessage, value);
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

    public bool IsLoadingMore
    {
        get => _isLoadingMore;
        private set
        {
            if (SetProperty(ref _isLoadingMore, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy && !IsLoadingMore;

    public bool HasMorePages => _nextCursor is not null;

    public int LoadedCount => _loadedProducts.Count;

    public int FilteredCount => FilteredProducts.Count;

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(SearchText)
        || SelectedTypeFilter.TypeId is not null
        || SelectedStatusFilter.Status is not null;

    public string ReferencesSummary => _references is null
        ? "Referencias sin cargar."
        : $"Referencias: {_references.Types.Count} tipos · {_references.Sizes.Count} tallas · {_references.Colors.Count} colores";

    public string SummaryText
    {
        get
        {
            if (LoadedCount == 0)
            {
                return "0 productos cargados.";
            }
            if (HasActiveFilters)
            {
                return $"Mostrando {FilteredCount} de {LoadedCount} productos cargados.";
            }
            return LoadedCount == 1
                ? "Mostrando 1 producto cargado."
                : $"Mostrando {LoadedCount} productos cargados.";
        }
    }

    public string PendingPagesNotice
    {
        get
        {
            if (!HasMorePages)
            {
                return "";
            }
            return HasActiveFilters
                ? $"Hay más páginas pendientes en el servidor. Los filtros actuales se aplican solo a los {LoadedCount} productos cargados; pulsa «Cargar más» para buscar en más registros."
                : "Hay más productos disponibles en el servidor. Pulsa «Cargar más» para traer la siguiente página.";
        }
    }

    public bool ShowEmptyState =>
        !IsBusy && _hasLoadedOnce && string.IsNullOrEmpty(ErrorMessage) && FilteredProducts.Count == 0;

    public string EmptyStateTitle => HasActiveFilters
        ? "Sin coincidencias en los productos cargados"
        : "Aún no hay productos en el catálogo";

    public string EmptyStateDescription => HasActiveFilters
        ? (HasMorePages
            ? "Ajusta o limpia los filtros, o pulsa «Cargar más» para traer la siguiente página."
            : "Ajusta o limpia los filtros para ver los productos cargados.")
        : "Crea el primer producto en borrador o recarga para consultar nuevamente el servidor.";

    public async Task EnsureLoadedAsync()
    {
        if (_hasLoadedOnce || IsBusy)
        {
            return;
        }
        await LoadInitialAsync(forceRefreshReferences: false);
    }

    public async Task LoadInitialAsync(bool forceRefreshReferences)
    {
        if (_disposed)
        {
            return;
        }
        var token = _sessionCts.Token;
        IsBusy = true;
        ErrorMessage = "";
        InfoMessage = "";
        try
        {
            var references = await _catalog.GetReferencesAsync(forceRefreshReferences, token);
            var page = await _catalog.ListProductsAsync(DefaultPageSize, null, token);

            _references = references;
            RebuildTypeFilterOptions(references);
            _loadedProducts.Clear();
            _loadedProductIds.Clear();
            AppendProducts(page.Items);
            _nextCursor = page.NextCursor;
            _hasLoadedOnce = true;

            OnPropertyChanged(nameof(References));
            OnPropertyChanged(nameof(ReferencesSummary));
            OnPropertyChanged(nameof(HasMorePages));
            ApplyFilters();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Session ended or view disposed.
        }
        catch (Exception error)
        {
            HandleError(error);
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    public async Task LoadMoreAsync()
    {
        if (_disposed || _nextCursor is null)
        {
            return;
        }
        var token = _sessionCts.Token;
        IsLoadingMore = true;
        ErrorMessage = "";
        InfoMessage = "";
        try
        {
            var page = await _catalog.ListProductsAsync(DefaultPageSize, _nextCursor, token);
            AppendProducts(page.Items);
            _nextCursor = page.NextCursor;
            OnPropertyChanged(nameof(HasMorePages));
            ApplyFilters();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Session ended or view disposed.
        }
        catch (Exception error)
        {
            HandleError(error);
        }
        finally
        {
            IsLoadingMore = false;
            NotifyCommands();
        }
    }

    public string ResolveTypeName(int typeId)
    {
        if (_references is not null)
        {
            foreach (var type in _references.Types)
            {
                if (type.Id == typeId)
                {
                    return type.Name;
                }
            }
        }
        return $"Tipo #{typeId}";
    }

    public void ShowInfo(string message) => InfoMessage = message;

    public void ApplyUpdatedReferences(CatalogReferences references)
    {
        _references = references;
        RebuildTypeFilterOptions(references);
        ApplyFilters();
    }

    public void UpsertProduct(CatalogProduct product)
    {
        var updated = false;
        for (var index = 0; index < _loadedProducts.Count; index++)
        {
            if (_loadedProducts[index].Id == product.Id)
            {
                _loadedProducts[index] = product;
                updated = true;
                break;
            }
        }
        if (!updated && _loadedProductIds.Add(product.Id))
        {
            _loadedProducts.Insert(0, product);
        }
        _hasLoadedOnce = true;
        ApplyFilters();
    }

    public void Reset()
    {
        _sessionCts.Cancel();
        _sessionCts.Dispose();
        _sessionCts = new CancellationTokenSource();

        _references = null;
        _nextCursor = null;
        _hasLoadedOnce = false;
        _loadedProducts.Clear();
        _loadedProductIds.Clear();
        FilteredProducts.Clear();
        SelectedProduct = null;
        _searchText = "";
        OnPropertyChanged(nameof(SearchText));

        var allTypes = new CatalogTypeFilterOption(null, "Todos los tipos");
        TypeFilterOptions.Clear();
        TypeFilterOptions.Add(allTypes);
        _selectedTypeFilter = allTypes;
        OnPropertyChanged(nameof(SelectedTypeFilter));

        _selectedStatusFilter = StatusFilterOptions[0];
        OnPropertyChanged(nameof(SelectedStatusFilter));

        ErrorMessage = "";
        InfoMessage = "";
        IsBusy = false;
        IsLoadingMore = false;
        RaiseListStateProperties();
        NotifyCommands();
    }

    private void ClearFilters()
    {
        _searchText = "";
        OnPropertyChanged(nameof(SearchText));
        _selectedTypeFilter = TypeFilterOptions[0];
        OnPropertyChanged(nameof(SelectedTypeFilter));
        _selectedStatusFilter = StatusFilterOptions[0];
        OnPropertyChanged(nameof(SelectedStatusFilter));
        ApplyFilters();
    }

    private void RebuildTypeFilterOptions(CatalogReferences references)
    {
        var previousTypeId = _selectedTypeFilter.TypeId;
        var allOption = new CatalogTypeFilterOption(null, "Todos los tipos");
        TypeFilterOptions.Clear();
        TypeFilterOptions.Add(allOption);
        foreach (var type in references.Types.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            TypeFilterOptions.Add(new CatalogTypeFilterOption(type.Id, type.Name));
        }

        _selectedTypeFilter = TypeFilterOptions.FirstOrDefault(option => option.TypeId == previousTypeId) ?? allOption;
        OnPropertyChanged(nameof(SelectedTypeFilter));
    }

    private void AppendProducts(IReadOnlyList<CatalogProduct> items)
    {
        foreach (var product in items)
        {
            if (_loadedProductIds.Add(product.Id))
            {
                _loadedProducts.Add(product);
            }
        }
    }

    private void ApplyFilters()
    {
        var selectedId = SelectedProduct?.Id;
        var search = SearchText.Trim();
        var typeId = SelectedTypeFilter.TypeId;
        var status = SelectedStatusFilter.Status;

        FilteredProducts.Clear();
        CatalogProductRowViewModel? restoredSelection = null;
        foreach (var product in _loadedProducts)
        {
            if (typeId is not null && product.TypeId != typeId.Value)
            {
                continue;
            }
            if (status is not null && product.Status != status.Value)
            {
                continue;
            }
            if (search.Length > 0 && !MatchesSearch(product, search))
            {
                continue;
            }

            var row = new CatalogProductRowViewModel(product, ResolveTypeName(product.TypeId));
            FilteredProducts.Add(row);
            if (selectedId is not null && product.Id == selectedId.Value)
            {
                restoredSelection = row;
            }
        }

        SelectedProduct = restoredSelection;
        RaiseListStateProperties();
        ClearFiltersCommand.NotifyCanExecuteChanged();
    }

    private static bool MatchesSearch(CatalogProduct product, string search) =>
        product.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (product.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);

    private void RaiseListStateProperties()
    {
        OnPropertyChanged(nameof(References));
        OnPropertyChanged(nameof(ReferencesSummary));
        OnPropertyChanged(nameof(HasMorePages));
        OnPropertyChanged(nameof(LoadedCount));
        OnPropertyChanged(nameof(FilteredCount));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(PendingPagesNotice));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateDescription));
    }

    private void RequestOpenDetail()
    {
        if (SelectedProduct is { } selected)
        {
            ProductDetailRequested?.Invoke(this, selected.Product);
        }
    }

    private void RequestNewProduct() => CreateProductRequested?.Invoke(this, EventArgs.Empty);

    private void RequestManageReferences() => ManageReferencesRequested?.Invoke(this, EventArgs.Empty);

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && _sessionCts.IsCancellationRequested)
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.General),
            _ => "Ocurrió un error inesperado al consultar el catálogo."
        };
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        LoadMoreCommand.NotifyCanExecuteChanged();
        ClearFiltersCommand.NotifyCanExecuteChanged();
        OpenDetailCommand.NotifyCanExecuteChanged();
        NewProductCommand.NotifyCanExecuteChanged();
        ManageReferencesCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _sessionCts.Cancel();
        _sessionCts.Dispose();
    }
}
