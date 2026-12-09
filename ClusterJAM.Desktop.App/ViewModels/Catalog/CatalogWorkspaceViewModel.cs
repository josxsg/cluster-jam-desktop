using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class CatalogWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly CatalogService _catalog;
    private readonly IPhotoInteractionService? _photoInteractions;
    private object _activeView;
    private ProductDetailViewModel? _activeDetail;
    private ProductEditorViewModel? _activeCreator;
    private CatalogReferencesViewModel? _activeReferences;
    private bool _disposed;

    public CatalogWorkspaceViewModel(CatalogService catalog, IPhotoInteractionService? photoInteractions = null)
    {
        _catalog = catalog;
        _photoInteractions = photoInteractions;
        Products = new CatalogProductsViewModel(catalog);
        Products.ProductDetailRequested += OnProductDetailRequested;
        Products.CreateProductRequested += OnCreateProductRequested;
        Products.ManageReferencesRequested += OnManageReferencesRequested;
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

    public async Task OpenCreateProductAsync()
    {
        var references = await _catalog.GetReferencesAsync();
        Products.ApplyUpdatedReferences(references);
        DisposeSecondaryViews();
        var creator = new ProductEditorViewModel(_catalog, references);
        creator.ProductSaved += OnProductCreated;
        creator.CancelRequested += OnBackToListRequested;
        _activeCreator = creator;
        ActiveView = creator;
    }

    public async Task OpenProductDetailAsync(CatalogProduct product, string? initialETag = null,
        string? initialSuccessMessage = null)
    {
        var references = await _catalog.GetReferencesAsync();
        Products.ApplyUpdatedReferences(references);
        DisposeSecondaryViews();
        var detail = new ProductDetailViewModel(_catalog, references, product, initialETag, _photoInteractions);
        if (!string.IsNullOrWhiteSpace(initialSuccessMessage))
        {
            detail.Editor.ShowSuccess(initialSuccessMessage);
        }
        detail.BackRequested += OnBackToListRequested;
        detail.ProductUpdated += OnProductUpdated;
        _activeDetail = detail;
        ActiveView = detail;
        await detail.InitializeAsync();
    }

    public async Task OpenReferencesAsync()
    {
        DisposeSecondaryViews();
        var referencesViewModel = new CatalogReferencesViewModel(_catalog, Products.References);
        referencesViewModel.BackRequested += OnBackToListRequested;
        referencesViewModel.ReferencesChanged += OnReferencesChanged;
        _activeReferences = referencesViewModel;
        ActiveView = referencesViewModel;
        await referencesViewModel.LoadAsync();
    }

    public void ReturnToList()
    {
        DisposeSecondaryViews();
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

    private async void OnCreateProductRequested(object? sender, EventArgs args) =>
        await OpenCreateProductAsync();

    private async void OnManageReferencesRequested(object? sender, EventArgs args) =>
        await OpenReferencesAsync();

    private void OnReferencesChanged(object? sender, CatalogReferences updated) =>
        Products.ApplyUpdatedReferences(updated);

    private async void OnProductCreated(object? sender, VersionedResource<CatalogProduct> created)
    {
        Products.UpsertProduct(created.Value);
        await OpenProductDetailAsync(created.Value, created.ETag, "Producto creado en borrador.");
    }

    private void OnProductUpdated(object? sender, CatalogProduct updated) =>
        Products.UpsertProduct(updated);

    private void OnBackToListRequested(object? sender, EventArgs args) => ReturnToList();

    private void DisposeSecondaryViews()
    {
        if (_activeDetail is not null)
        {
            _activeDetail.BackRequested -= OnBackToListRequested;
            _activeDetail.ProductUpdated -= OnProductUpdated;
            _activeDetail.Dispose();
            _activeDetail = null;
        }
        if (_activeCreator is not null)
        {
            _activeCreator.ProductSaved -= OnProductCreated;
            _activeCreator.CancelRequested -= OnBackToListRequested;
            _activeCreator.Dispose();
            _activeCreator = null;
        }
        if (_activeReferences is not null)
        {
            _activeReferences.BackRequested -= OnBackToListRequested;
            _activeReferences.ReferencesChanged -= OnReferencesChanged;
            _activeReferences.Dispose();
            _activeReferences = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeSecondaryViews();
        Products.ProductDetailRequested -= OnProductDetailRequested;
        Products.CreateProductRequested -= OnCreateProductRequested;
        Products.ManageReferencesRequested -= OnManageReferencesRequested;
        Products.Dispose();
    }
}
