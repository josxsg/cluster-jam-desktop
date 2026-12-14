using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class VariantEditorViewModel : CatalogEditorViewModel, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> ServerFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["sku"] = nameof(Sku),
            ["sizeId"] = nameof(SelectedSize),
            ["colorId"] = nameof(SelectedColor),
            ["basePriceCents"] = nameof(PriceText),
            ["status"] = nameof(SelectedStatus)
        };

    private readonly CatalogService _catalog;
    private readonly Guid _productId;
    private readonly Guid? _variantId;
    private readonly CancellationTokenSource _lifetime = new();
    private CatalogStatus _currentStatus = CatalogStatus.Draft;
    private string _sku = "";
    private string _productName;
    private bool _skuManuallyEdited;
    private string _priceText = "";
    private CatalogSizeRef? _selectedSize;
    private CatalogColorRef? _selectedColor;
    private CatalogStatusOption? _selectedStatus;
    private string _readOnlySizeLabel = "";
    private string _readOnlyColorLabel = "";
    private string _readOnlyColorHex = "#CBD5E1";
    private bool _disposed;

    public VariantEditorViewModel(
        CatalogService catalog,
        Guid productId,
        CatalogReferences references,
        CatalogVariant? existingVariant = null,
        string? initialETag = null,
        string productName = "")
    {
        _catalog = catalog;
        _productId = productId;
        _productName = productName;
        _variantId = existingVariant?.Id;
        Sizes = references.Sizes.OrderBy(item => item.Order).ThenBy(item => item.Id).ToArray();
        Colors = references.Colors.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        AvailableStatuses = [];

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && CanSave, HandleUnexpectedError);
        ReloadCurrentCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy && IsEditMode, HandleUnexpectedError);
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);

        if (existingVariant is not null)
        {
            ApplyLoadedVariant(existingVariant, initialETag ?? "");
        }
        else
        {
            _selectedSize = Sizes.Count > 0 ? Sizes[0] : null;
            _selectedColor = Colors.Count > 0 ? Colors[0] : null;
            RebuildStatusOptions(CatalogStatus.Draft);
            UpdateSkuSuggestion();
        }
    }

    public event EventHandler<VersionedResource<CatalogVariant>>? VariantSaved;
    public event EventHandler? CloseRequested;

    public IReadOnlyList<CatalogSizeRef> Sizes
    {
        get;
    }

    public IReadOnlyList<CatalogColorRef> Colors
    {
        get;
    }

    public ObservableCollection<CatalogStatusOption> AvailableStatuses
    {
        get;
    }

    public AsyncRelayCommand SaveCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCurrentCommand
    {
        get;
    }

    public RelayCommand CloseCommand
    {
        get;
    }

    public bool IsEditMode => _variantId is not null;

    public bool IsCreateMode => _variantId is null;

    public string FormTitle => IsEditMode ? $"Editar variante · {Sku}" : "Nueva variante";

    public string SubmitLabel => IsEditMode ? "Guardar variante" : "Crear variante borrador";

    public CatalogStatus CurrentStatus => _currentStatus;



    public string Sku
    {
        get => _sku;
        set
        {
            if (SetProperty(ref _sku, value))
            {
                _skuManuallyEdited = true;
                ClearErrors(nameof(Sku));
                SuccessMessage = "";
            }
        }
    }

    internal void UpdateProductName(string productName)
    {
        _productName = productName;
        UpdateSkuSuggestion();
    }

    private void UpdateSkuSuggestion()
    {
        if (_disposed || IsEditMode || _skuManuallyEdited)
        {
            return;
        }
        var words = _productName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(NormalizeSkuPart).Where(word => word.Length > 0).ToArray();
        var productPrefix = words.Length switch
        {
            0 => "",
            1 => words[0][..Math.Min(3, words[0].Length)],
            _ => string.Concat(words.Take(20).Select(word => word[0]))
        };
        var color = NormalizeSkuPart(SelectedColor?.Name ?? "");
        var size = NormalizeSkuPart(SelectedSize?.Code ?? "");
        if (productPrefix.Length == 0 || color.Length == 0 || size.Length == 0)
        {
            SetSku("");
            return;
        }
        var suffix = _productId.ToString("N")[^3..].ToUpperInvariant();
        var suggestion = $"{productPrefix}-{color[..Math.Min(3, color.Length)]}-{size}-{suffix}";
        // Never truncate the selected size or propose a SKU that the client cannot submit.
        SetSku(suggestion.Length <= 60 ? suggestion : "");
    }

    private static string NormalizeSkuPart(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD).ToUpperInvariant();
        return string.Concat(normalized.Where(character =>
            CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark
            && character is >= 'A' and <= 'Z' or >= '0' and <= '9'));
    }

    private void SetSku(string value)
    {
        if (SetProperty(ref _sku, value, nameof(Sku)))
        {
            ClearErrors(nameof(Sku));
            SuccessMessage = "";
        }
    }

    public string PriceText
    {
        get => _priceText;
        set
        {
            if (SetProperty(ref _priceText, value))
            {
                ClearErrors(nameof(PriceText));
                SuccessMessage = "";
            }
        }
    }

    public CatalogSizeRef? SelectedSize
    {
        get => _selectedSize;
        set
        {
            if (SetProperty(ref _selectedSize, value))
            {
                ClearErrors(nameof(SelectedSize));
                SuccessMessage = "";
                UpdateSkuSuggestion();
            }
        }
    }

    public CatalogColorRef? SelectedColor
    {
        get => _selectedColor;
        set
        {
            if (SetProperty(ref _selectedColor, value))
            {
                ClearErrors(nameof(SelectedColor));
                SuccessMessage = "";
                UpdateSkuSuggestion();
            }
        }
    }

    public CatalogStatusOption? SelectedStatus
    {
        get => _selectedStatus;
        set
        {
            if (SetProperty(ref _selectedStatus, value))
            {
                ClearErrors(nameof(SelectedStatus));
                SuccessMessage = "";
            }
        }
    }

    public string ReadOnlySizeLabel => _readOnlySizeLabel;

    public string ReadOnlyColorLabel => _readOnlyColorLabel;

    public string ReadOnlyColorHex => _readOnlyColorHex;



    private bool CanSave => !IsEditMode || HasETag;


    public async Task LoadCurrentAsync()
    {
        if (!IsEditMode || _disposed)
        {
            return;
        }
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        if (_variantId is not { } id || _disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        ClearErrors();
        try
        {
            var latest = await _catalog.GetVariantAsync(_productId, id, _lifetime.Token);
            ApplyLoadedVariant(latest.Value, latest.ETag);
            IsStaleConflict = false;
            VariantSaved?.Invoke(this, latest);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ApiException api)
        {
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.EditVariant);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SaveAsync()
    {
        if (_disposed)
        {
            return;
        }
        ErrorMessage = "";
        SuccessMessage = "";
        IsStaleConflict = false;
        ClearErrors();

        if (!ValidateClientFields(out var sku, out var sizeId, out var colorId, out var cents, out var status))
        {
            ErrorMessage = "Revisa los campos marcados antes de guardar.";
            return;
        }

        IsBusy = true;
        try
        {
            VersionedResource<CatalogVariant> saved;
            if (_variantId is { } id)
            {
                saved = await _catalog.EditVariantAsync(
                    _productId,
                    id,
                    ETag,
                    _currentStatus,
                    cents,
                    status,
                    _lifetime.Token);
                ApplyLoadedVariant(saved.Value, saved.ETag);
                SuccessMessage = "Variante actualizada correctamente.";
            }
            else
            {
                saved = await _catalog.CreateVariantAsync(
                    _productId,
                    sizeId,
                    colorId,
                    sku,
                    cents,
                    _lifetime.Token);
                ApplyLoadedVariant(saved.Value, saved.ETag);
                SuccessMessage = "Variante creada en borrador con stock inicial en 0.";
            }

            VariantSaved?.Invoke(this, saved);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ArgumentException validation)
        {
            ErrorMessage = validation.Message;
        }
        catch (ApiException api)
        {
            HandleApiError(api);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool ValidateClientFields(
        out string sku,
        out int sizeId,
        out int colorId,
        out long cents,
        out CatalogStatus status)
    {
        sku = _sku;
        sizeId = 0;
        colorId = 0;
        status = _currentStatus;
        var valid = true;

        if (IsCreateMode)
        {
            try
            {
                sku = CatalogValidation.VariantSku(Sku);
            }
            catch (ArgumentException error)
            {
                SetError(nameof(Sku), error.Message);
                valid = false;
            }

            if (SelectedSize is null)
            {
                SetError(nameof(SelectedSize), "Selecciona una talla.");
                valid = false;
            }
            else
            {
                sizeId = SelectedSize.Id;
            }

            if (SelectedColor is null)
            {
                SetError(nameof(SelectedColor), "Selecciona un color.");
                valid = false;
            }
            else
            {
                colorId = SelectedColor.Id;
            }
        }

        if (!CatalogValidation.TryParseMxnToCents(PriceText, out cents, out var priceError))
        {
            SetError(nameof(PriceText), priceError);
            valid = false;
        }

        if (IsEditMode)
        {
            if (SelectedStatus is null)
            {
                SetError(nameof(SelectedStatus), "Selecciona un estado válido.");
                valid = false;
            }
            else if (!CatalogValidation.IsValidStatusTransition(_currentStatus, SelectedStatus.Status))
            {
                SetError(nameof(SelectedStatus), "Una variante publicada o retirada no puede regresar a borrador.");
                valid = false;
            }
            else
            {
                status = SelectedStatus.Status;
            }
        }

        return valid;
    }

    private void HandleApiError(ApiException api)
    {
        var operation = IsEditMode ? CatalogOperation.EditVariant : CatalogOperation.CreateVariant;
        if (api.Status is 412 or 428)
        {
            IsStaleConflict = true;
            ErrorMessage = CatalogErrorMessages.For(api, operation);
            return;
        }

        if (api.Status == 422 && api.ValidationErrors.Count > 0)
        {
            var unmatched = ApplyServerValidationErrors(
                api.ValidationErrors,
                ServerFieldMap,
                CatalogErrorMessages.FormatFieldError);
            ErrorMessage = unmatched.Count > 0
                ? CatalogErrorMessages.For(api, operation)
                : "Revisa los campos marcados en el formulario.";
            return;
        }

        ErrorMessage = CatalogErrorMessages.For(api, operation);
    }

    private void ApplyLoadedVariant(CatalogVariant variant, string etag)
    {
        _currentStatus = variant.Status;
        _sku = variant.Sku;
        _skuManuallyEdited = true;
        _priceText = CatalogValidation.FormatCentsAsMxnInput(variant.BasePriceCents);
        var size = Sizes.FirstOrDefault(item => item.Id == variant.SizeId);
        var color = Colors.FirstOrDefault(item => item.Id == variant.ColorId);
        _selectedSize = size;
        _selectedColor = color;
        _readOnlySizeLabel = size?.Code ?? "Talla sin nombre";
        _readOnlyColorLabel = color?.Name ?? "Color sin nombre";
        _readOnlyColorHex = color?.Hex ?? "#CBD5E1";

        OnPropertyChanged(nameof(CurrentStatus));
        OnPropertyChanged(nameof(Sku));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(PriceText));
        OnPropertyChanged(nameof(SelectedSize));
        OnPropertyChanged(nameof(SelectedColor));
        OnPropertyChanged(nameof(ReadOnlySizeLabel));
        OnPropertyChanged(nameof(ReadOnlyColorLabel));
        OnPropertyChanged(nameof(ReadOnlyColorHex));
        RebuildStatusOptions(variant.Status);
        ETag = etag;
    }

    private void RebuildStatusOptions(CatalogStatus status)
    {
        _selectedStatus = CatalogStatusOption.Reload(AvailableStatuses, status);
        OnPropertyChanged(nameof(SelectedStatus));
    }

    private void HandleUnexpectedError(Exception error)
    {
        if (error is OperationCanceledException && _lifetime.IsCancellationRequested)
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => CatalogErrorMessages.For(api,
                IsEditMode ? CatalogOperation.EditVariant : CatalogOperation.CreateVariant),
            _ => "Ocurrió un error inesperado al guardar la variante."
        };
    }

    protected override void NotifyRevisionChanged() => SaveCommand.NotifyCanExecuteChanged();

    protected override void NotifyCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        ReloadCurrentCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged();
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
