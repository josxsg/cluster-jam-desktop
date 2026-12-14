using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed record PhotoColorOption(int ColorId, string Name, string Hex, bool UsedByVariants)
{
    public string DisplayLabel => Name;

    public override string ToString() => DisplayLabel;
}

public sealed class ProductPhotosViewModel : ObservableObject, IDisposable
{
    private readonly CatalogReferences _references;
    private readonly ProductVariantsViewModel _variants;
    private PhotoColorOption? _selectedColor;
    private bool _suppressSelectionAutoLoad;
    private bool _hasInitialized;
    private bool _disposed;

    public ProductPhotosViewModel(
        CatalogService catalog,
        Guid productId,
        CatalogReferences references,
        ProductVariantsViewModel variants,
        IPhotoInteractionService? interactions = null)
    {
        _references = references;
        _variants = variants;
        var interactionService = interactions ?? new WpfPhotoInteractionService();
        FrontSlot = new PhotoSlotViewModel(catalog, productId, PhotoSide.Front, interactionService);
        BackSlot = new PhotoSlotViewModel(catalog, productId, PhotoSide.Back, interactionService);

        ReloadAllCommand = new AsyncRelayCommand(ReloadSelectedColorAsync,
            () => SelectedColor is not null && !FrontSlot.IsBusy && !BackSlot.IsBusy, _ => { });

        FrontSlot.PropertyChanged += OnSlotPropertyChanged;
        BackSlot.PropertyChanged += OnSlotPropertyChanged;

        RebuildColorOptions(preferFirstVariantColor: true);
        _variants.Variants.CollectionChanged += OnVariantsCollectionChanged;
    }

    public ObservableCollection<PhotoColorOption> Colors { get; } = [];

    public bool HasColors => Colors.Count > 0;

    public bool HasNoColors => !HasColors;

    public PhotoSlotViewModel FrontSlot
    {
        get;
    }

    public PhotoSlotViewModel BackSlot
    {
        get;
    }

    public AsyncRelayCommand ReloadAllCommand
    {
        get;
    }

    public PhotoColorOption? SelectedColor
    {
        get => _selectedColor;
        set
        {
            if (SetProperty(ref _selectedColor, value))
            {
                ReloadAllCommand.NotifyCanExecuteChanged();
                if (!_suppressSelectionAutoLoad && value is not null)
                {
                    _ = LoadSlotsForColorAsync(value);
                }
            }
        }
    }

    public async Task EnsureInitializedAsync()
    {
        if (_hasInitialized)
        {
            return;
        }
        await _variants.EnsureLoadedAsync();
        while (_variants.HasMorePages && string.IsNullOrEmpty(_variants.ErrorMessage))
        {
            await _variants.LoadMoreAsync();
        }
        RebuildColorOptions(preferFirstVariantColor: true);
        _hasInitialized = true;
        if (SelectedColor is null && Colors.Count > 0)
        {
            await SelectColorAsync(Colors[0]);
        }
        else if (SelectedColor is { } current)
        {
            await LoadSlotsForColorAsync(current);
        }
    }

    public async Task SelectColorAsync(PhotoColorOption color)
    {
        _suppressSelectionAutoLoad = true;
        try
        {
            SelectedColor = color;
        }
        finally
        {
            _suppressSelectionAutoLoad = false;
        }
        await LoadSlotsForColorAsync(color);
    }

    public Task ReloadSelectedColorAsync() =>
        SelectedColor is { } color ? LoadSlotsForColorAsync(color) : Task.CompletedTask;

    private Task LoadSlotsForColorAsync(PhotoColorOption color) =>
        Task.WhenAll(
            FrontSlot.LoadForColorAsync(color.ColorId, color.Name),
            BackSlot.LoadForColorAsync(color.ColorId, color.Name));

    private void RebuildColorOptions(bool preferFirstVariantColor)
    {
        var variantColorIds = _variants.Variants.Select(row => row.Variant.ColorId).ToHashSet();
        var previousColorId = preferFirstVariantColor ? (int?)null : SelectedColor?.ColorId;

        var ordered = _references.Colors
            .Where(color => variantColorIds.Contains(color.Id))
            .Select(color => new PhotoColorOption(color.Id, color.Name, color.Hex, true))
            .OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var oldColorId = SelectedColor?.ColorId;
        _suppressSelectionAutoLoad = true;
        try
        {
            Colors.Clear();
            foreach (var option in ordered)
            {
                Colors.Add(option);
            }
            SelectedColor = previousColorId is { } id
                ? Colors.FirstOrDefault(option => option.ColorId == id) ?? Colors.FirstOrDefault()
                : Colors.FirstOrDefault();
        }
        finally
        {
            _suppressSelectionAutoLoad = false;
        }
        OnPropertyChanged(nameof(HasColors));
        OnPropertyChanged(nameof(HasNoColors));
        if (SelectedColor is null)
        {
            FrontSlot.ClearColor();
            BackSlot.ClearColor();
        }
        else if (_hasInitialized && oldColorId != SelectedColor.ColorId)
        {
            _ = LoadSlotsForColorAsync(SelectedColor);
        }
    }

    private void OnVariantsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) =>
        RebuildColorOptions(preferFirstVariantColor: !_hasInitialized);

    private void OnSlotPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(PhotoSlotViewModel.IsBusy))
        {
            ReloadAllCommand.NotifyCanExecuteChanged();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _variants.Variants.CollectionChanged -= OnVariantsCollectionChanged;
        FrontSlot.PropertyChanged -= OnSlotPropertyChanged;
        BackSlot.PropertyChanged -= OnSlotPropertyChanged;
        FrontSlot.Dispose();
        BackSlot.Dispose();
    }
}
