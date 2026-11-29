using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class ProductOverviewViewModel : ObservableObject, IDisposable
{
    private readonly CatalogService _catalog;
    private readonly Func<int, string> _resolveTypeName;
    private readonly CancellationTokenSource _lifetime = new();
    private CatalogProduct _product;
    private string _etag = "";
    private string _errorMessage = "";
    private bool _isBusy;
    private bool _disposed;

    public ProductOverviewViewModel(
        CatalogService catalog,
        CatalogProduct initialProduct,
        Func<int, string> resolveTypeName)
    {
        _catalog = catalog;
        _product = initialProduct;
        _resolveTypeName = resolveTypeName;
        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy, HandleError);
    }

    public event EventHandler? BackRequested;

    public RelayCommand BackCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public CatalogProduct Product => _product;

    public Guid ProductId => _product.Id;

    public string Name => _product.Name;

    public string TypeName => _resolveTypeName(_product.TypeId);

    public string Description => string.IsNullOrWhiteSpace(_product.Description)
        ? "Este producto no tiene descripción registrada."
        : _product.Description;

    public CatalogStatus Status => _product.Status;

    public string ETag
    {
        get => _etag;
        private set
        {
            if (SetProperty(ref _etag, value))
            {
                OnPropertyChanged(nameof(RevisionLabel));
            }
        }
    }

    public string RevisionLabel => string.IsNullOrWhiteSpace(ETag)
        ? "Cargando revisión..."
        : $"Revisión vigente (ETag): {ETag}";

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
                BackCommand.NotifyCanExecuteChanged();
                ReloadCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var latest = await _catalog.GetProductAsync(_product.Id, _lifetime.Token);
            _product = latest.Value;
            ETag = latest.ETag;
            RaiseProductProperties();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View closed.
        }
        catch (Exception error)
        {
            HandleError(error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RaiseProductProperties()
    {
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(TypeName));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Status));
    }

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && _lifetime.IsCancellationRequested)
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.EditProduct),
            _ => "No se pudo consultar el detalle actual del producto."
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
