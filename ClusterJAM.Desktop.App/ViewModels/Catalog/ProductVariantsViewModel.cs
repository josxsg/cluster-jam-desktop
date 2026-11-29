using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class ProductVariantsViewModel : ObservableObject, IDisposable
{
    public const int DefaultPageSize = 20;

    private readonly CatalogService _catalog;
    private readonly Guid _productId;
    private readonly CatalogReferences _references;
    private readonly HashSet<Guid> _loadedVariantIds = [];
    private readonly CancellationTokenSource _lifetime = new();
    private Guid? _nextCursor;
    private CatalogVariantRowViewModel? _selectedVariant;
    private VariantEditorViewModel? _activeEditor;
    private string _errorMessage = "";
    private bool _isBusy;
    private bool _isLoadingMore;
    private bool _hasLoadedOnce;
    private bool _disposed;

    public ProductVariantsViewModel(CatalogService catalog, Guid productId, CatalogReferences references)
    {
        _catalog = catalog;
        _productId = productId;
        _references = references;

        ReloadCommand = new AsyncRelayCommand(LoadInitialAsync, () => !IsBusy && !IsLoadingMore, HandleError);
        LoadMoreCommand = new AsyncRelayCommand(LoadMoreAsync,
            () => !IsBusy && !IsLoadingMore && HasMorePages, HandleError);
        NewVariantCommand = new RelayCommand(_ => OpenCreateEditor(), () => !IsBusy);
        EditVariantCommand = new AsyncRelayCommand(OpenEditEditorAsync,
            () => !IsBusy && SelectedVariant is not null, HandleError);
        OpenInventoryCommand = new RelayCommand(_ => RequestOpenInventory(),
            () => !IsBusy && SelectedVariant is not null);
    }

    public event EventHandler<CatalogVariantRowViewModel>? InventoryRequested;

    public ObservableCollection<CatalogVariantRowViewModel> Variants { get; } = [];

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public AsyncRelayCommand LoadMoreCommand
    {
        get;
    }

    public RelayCommand NewVariantCommand
    {
        get;
    }

    public AsyncRelayCommand EditVariantCommand
    {
        get;
    }

    public RelayCommand OpenInventoryCommand
    {
        get;
    }

    public CatalogVariantRowViewModel? SelectedVariant
    {
        get => _selectedVariant;
        set
        {
            if (SetProperty(ref _selectedVariant, value))
            {
                EditVariantCommand.NotifyCanExecuteChanged();
                OpenInventoryCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public VariantEditorViewModel? ActiveEditor
    {
        get => _activeEditor;
        private set
        {
            if (SetProperty(ref _activeEditor, value))
            {
                OnPropertyChanged(nameof(HasActiveEditor));
            }
        }
    }

    public bool HasActiveEditor => ActiveEditor is not null;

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

    public bool ShowEmptyState =>
        !IsBusy && _hasLoadedOnce && string.IsNullOrEmpty(ErrorMessage) && Variants.Count == 0;

    public string SummaryText => Variants.Count switch
    {
        0 => "0 variantes cargadas.",
        1 => "1 variante cargada.",
        _ => $"{Variants.Count} variantes cargadas."
    };

    public async Task EnsureLoadedAsync()
    {
        if (_hasLoadedOnce || IsBusy)
        {
            return;
        }
        await LoadInitialAsync();
    }

    public async Task LoadInitialAsync()
    {
        if (_disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var page = await _catalog.ListVariantsAsync(_productId, DefaultPageSize, null, _lifetime.Token);
            Variants.Clear();
            _loadedVariantIds.Clear();
            AppendVariants(page.Items);
            _nextCursor = page.NextCursor;
            _hasLoadedOnce = true;
            RaiseStateProperties();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Disposed.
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
        IsLoadingMore = true;
        ErrorMessage = "";
        try
        {
            var page = await _catalog.ListVariantsAsync(_productId, DefaultPageSize, _nextCursor, _lifetime.Token);
            AppendVariants(page.Items);
            _nextCursor = page.NextCursor;
            RaiseStateProperties();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Disposed.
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

    public void OpenCreateEditor()
    {
        DisposeActiveEditor();
        var editor = new VariantEditorViewModel(_catalog, _productId, _references);
        editor.VariantSaved += OnVariantSaved;
        editor.CloseRequested += OnEditorCloseRequested;
        ActiveEditor = editor;
    }

    public async Task OpenEditEditorAsync()
    {
        if (SelectedVariant is not { } selected)
        {
            return;
        }
        DisposeActiveEditor();
        var editor = new VariantEditorViewModel(_catalog, _productId, _references, selected.Variant);
        editor.VariantSaved += OnVariantSaved;
        editor.CloseRequested += OnEditorCloseRequested;
        ActiveEditor = editor;
        await editor.LoadCurrentAsync();
    }

    public void CloseEditor() => DisposeActiveEditor();

    private void OnVariantSaved(object? sender, VersionedResource<CatalogVariant> saved)
    {
        UpsertVariant(saved.Value);
        if (sender is VariantEditorViewModel editor && editor.IsCreateMode)
        {
            // Switch smoothly into edit mode for the newly created variant with its returned ETag.
            DisposeActiveEditor();
            var editViewModel = new VariantEditorViewModel(
                _catalog, _productId, _references, saved.Value, saved.ETag);
            editViewModel.ShowSuccess("Variante creada en borrador con stock inicial en 0.");
            editViewModel.VariantSaved += OnVariantSaved;
            editViewModel.CloseRequested += OnEditorCloseRequested;
            ActiveEditor = editViewModel;
        }
    }

    private void OnEditorCloseRequested(object? sender, EventArgs args) => CloseEditor();

    private void UpsertVariant(CatalogVariant variant)
    {
        var row = BuildRow(variant);
        for (var index = 0; index < Variants.Count; index++)
        {
            if (Variants[index].Id == variant.Id)
            {
                Variants[index] = row;
                SelectedVariant = row;
                RaiseStateProperties();
                return;
            }
        }
        _loadedVariantIds.Add(variant.Id);
        Variants.Add(row);
        SelectedVariant = row;
        RaiseStateProperties();
    }

    private void AppendVariants(IReadOnlyList<CatalogVariant> items)
    {
        foreach (var variant in items)
        {
            if (_loadedVariantIds.Add(variant.Id))
            {
                Variants.Add(BuildRow(variant));
            }
        }
    }

    private CatalogVariantRowViewModel BuildRow(CatalogVariant variant)
    {
        var size = _references.Sizes.FirstOrDefault(item => item.Id == variant.SizeId);
        var color = _references.Colors.FirstOrDefault(item => item.Id == variant.ColorId);
        return new CatalogVariantRowViewModel(
            variant,
            size?.Code ?? $"Talla #{variant.SizeId}",
            color?.Name ?? $"Color #{variant.ColorId}",
            color?.Hex ?? "#CBD5E1");
    }

    private void RaiseStateProperties()
    {
        OnPropertyChanged(nameof(HasMorePages));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(SummaryText));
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
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.General),
            _ => "Ocurrió un error inesperado al consultar las variantes."
        };
    }

    private void RequestOpenInventory()
    {
        if (SelectedVariant is { } selected)
        {
            InventoryRequested?.Invoke(this, selected);
        }
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        LoadMoreCommand.NotifyCanExecuteChanged();
        NewVariantCommand.NotifyCanExecuteChanged();
        EditVariantCommand.NotifyCanExecuteChanged();
        OpenInventoryCommand.NotifyCanExecuteChanged();
    }

    private void DisposeActiveEditor()
    {
        if (_activeEditor is null)
        {
            return;
        }
        _activeEditor.VariantSaved -= OnVariantSaved;
        _activeEditor.CloseRequested -= OnEditorCloseRequested;
        _activeEditor.Dispose();
        ActiveEditor = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeActiveEditor();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
