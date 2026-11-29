using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class CatalogWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly CatalogService _catalog;
    private object _activeView;
    private ProductOverviewViewModel? _activeDetail;
    private bool _disposed;

    public CatalogWorkspaceViewModel(CatalogService catalog)
    {
        _catalog = catalog;
        Products = new CatalogProductsViewModel(catalog);
        Products.ProductDetailRequested += OnProductDetailRequested;
        Products.CreateProductRequested += OnCreateProductRequested;
        _activeView = Products;
    }

    public string SectionTitle => "Catálogo";

    public CatalogProductsViewModel Products
    {
        get;
    }

    public object ActiveView
    {
        get => _activeView;
        private set => SetProperty(ref _activeView, value);
    }

    public Task OnActivatedAsync() => Products.EnsureLoadedAsync();

    public async Task OpenProductDetailAsync(CatalogProduct product)
    {
        DisposeActiveDetail();
        var detail = new ProductOverviewViewModel(_catalog, product, Products.ResolveTypeName);
        detail.BackRequested += OnBackToListRequested;
        _activeDetail = detail;
        ActiveView = detail;
        await detail.LoadAsync();
    }

    public void ReturnToList()
    {
        DisposeActiveDetail();
        ActiveView = Products;
    }

    public void OnSessionEnded()
    {
        ReturnToList();
        Products.Reset();
        _catalog.InvalidateReferencesCache();
    }

    private async void OnProductDetailRequested(object? sender, CatalogProduct product) =>
        await OpenProductDetailAsync(product);

    private void OnCreateProductRequested(object? sender, EventArgs args) =>
        Products.ShowInfo("El formulario de creación de productos se habilitará en la siguiente etapa.");

    private void OnBackToListRequested(object? sender, EventArgs args) => ReturnToList();

    private void DisposeActiveDetail()
    {
        if (_activeDetail is null)
        {
            return;
        }
        _activeDetail.BackRequested -= OnBackToListRequested;
        _activeDetail.Dispose();
        _activeDetail = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeActiveDetail();
        Products.ProductDetailRequested -= OnProductDetailRequested;
        Products.CreateProductRequested -= OnCreateProductRequested;
        Products.Dispose();
    }
}
