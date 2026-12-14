using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class ProductDetailViewModel : ObservableObject, IDisposable
{
    private readonly CatalogReferences _references;
    private CatalogProduct _product;
    private int _selectedTabIndex;
    private bool _disposed;

    public ProductDetailViewModel(
        CatalogService catalog,
        CatalogReferences references,
        CatalogProduct initialProduct,
        string? initialETag = null,
        IPhotoInteractionService? photoInteractions = null)
    {
        _references = references;
        _product = initialProduct;
        Editor = new ProductEditorViewModel(catalog, references, initialProduct, initialETag);
        Variants = new ProductVariantsViewModel(catalog, initialProduct.Id, references, initialProduct.Name);
        Inventory = new VariantInventoryViewModel(catalog, Variants);
        Photos = new ProductPhotosViewModel(catalog, initialProduct.Id, references, Variants, photoInteractions);

        Editor.ProductSaved += OnProductSaved;
        Variants.InventoryRequested += OnInventoryRequested;
        Inventory.GoToVariantsRequested += OnGoToVariantsRequested;
        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty));
    }

    public event EventHandler? BackRequested;
    public event EventHandler<CatalogProduct>? ProductUpdated;

    public RelayCommand BackCommand
    {
        get;
    }

    public ProductEditorViewModel Editor
    {
        get;
    }

    public ProductVariantsViewModel Variants
    {
        get;
    }

    public VariantInventoryViewModel Inventory
    {
        get;
    }

    public ProductPhotosViewModel Photos
    {
        get;
    }

    public CatalogProduct Product => _product;

    public Guid ProductId => _product.Id;

    public string Name => _product.Name;

    public string TypeName =>
        _references.Types.FirstOrDefault(type => type.Id == _product.TypeId)?.Name ?? "Tipo sin nombre";

    public CatalogStatus Status => _product.Status;

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, value))
            {
                if (value == 1)
                {
                    _ = Variants.EnsureLoadedAsync();
                }
                else if (value == 2)
                {
                    _ = Inventory.EnsureInitializedAsync();
                }
                else if (value == 3)
                {
                    _ = Photos.EnsureInitializedAsync();
                }
            }
        }
    }

    public async Task InitializeAsync()
    {
        if (!Editor.HasETag)
        {
            await Editor.LoadCurrentAsync();
        }
        await Variants.EnsureLoadedAsync();
    }

    public async Task OpenVariantInventoryAsync(CatalogVariantRowViewModel variant)
    {
        _selectedTabIndex = 2;
        OnPropertyChanged(nameof(SelectedTabIndex));
        await Inventory.SelectVariantAsync(variant);
    }

    public async Task OpenPhotosTabAsync()
    {
        _selectedTabIndex = 3;
        OnPropertyChanged(nameof(SelectedTabIndex));
        await Photos.EnsureInitializedAsync();
    }

    private void OnProductSaved(object? sender, VersionedResource<CatalogProduct> saved)
    {
        _product = saved.Value;
        Variants.UpdateProductName(_product.Name);
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(TypeName));
        OnPropertyChanged(nameof(Status));
        ProductUpdated?.Invoke(this, saved.Value);
    }

    private async void OnInventoryRequested(object? sender, CatalogVariantRowViewModel variant) =>
        await OpenVariantInventoryAsync(variant);

    private void OnGoToVariantsRequested(object? sender, EventArgs args) => SelectedTabIndex = 1;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        Editor.ProductSaved -= OnProductSaved;
        Variants.InventoryRequested -= OnInventoryRequested;
        Inventory.GoToVariantsRequested -= OnGoToVariantsRequested;
        Photos.Dispose();
        Inventory.Dispose();
        Editor.Dispose();
        Variants.Dispose();
    }
}
