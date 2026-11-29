using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class ProductEditorViewModel : ValidatableObservableObject, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> ServerFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = nameof(Name),
            ["typeId"] = nameof(SelectedType),
            ["description"] = nameof(Description),
            ["status"] = nameof(SelectedStatus)
        };

    private readonly CatalogService _catalog;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Guid? _productId;
    private CatalogStatus _currentStatus = CatalogStatus.Draft;
    private string _etag = "";
    private string _name = "";
    private string _description = "";
    private CatalogTypeRef? _selectedType;
    private CatalogStatusOption? _selectedStatus;
    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _isStaleConflict;
    private bool _isBusy;
    private bool _disposed;

    public ProductEditorViewModel(
        CatalogService catalog,
        CatalogReferences references,
        CatalogProduct? existingProduct = null,
        string? initialETag = null)
    {
        _catalog = catalog;
        _productId = existingProduct?.Id;
        Types = references.Types.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        AvailableStatuses = [];

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && CanSave, HandleUnexpectedError);
        ReloadCurrentCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy && IsEditMode, HandleUnexpectedError);
        CancelCommand = new RelayCommand(_ => CancelRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);

        if (existingProduct is not null)
        {
            ApplyLoadedProduct(existingProduct, initialETag ?? "");
        }
        else
        {
            _selectedType = Types.FirstOrDefault();
            RebuildStatusOptions(CatalogStatus.Draft);
        }
    }

    public event EventHandler<VersionedResource<CatalogProduct>>? ProductSaved;
    public event EventHandler? CancelRequested;

    public IReadOnlyList<CatalogTypeRef> Types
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

    public RelayCommand CancelCommand
    {
        get;
    }

    public bool IsEditMode => _productId is not null;

    public bool IsCreateMode => _productId is null;

    public string FormTitle => IsEditMode ? "Editar producto" : "Nuevo producto";

    public string SubmitLabel => IsEditMode ? "Guardar cambios" : "Crear producto borrador";

    public CatalogStatus CurrentStatus => _currentStatus;

    public string ETag
    {
        get => _etag;
        private set
        {
            if (SetProperty(ref _etag, value))
            {
                OnPropertyChanged(nameof(HasETag));
                OnPropertyChanged(nameof(RevisionLabel));
                SaveCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool HasETag => !string.IsNullOrWhiteSpace(ETag);

    public string RevisionLabel => HasETag
        ? $"Revisión vigente (ETag): {ETag}"
        : "Cargando revisión vigente...";

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                ClearErrors(nameof(Name));
                SuccessMessage = "";
            }
        }
    }

    public string Description
    {
        get => _description;
        set
        {
            if (SetProperty(ref _description, value))
            {
                ClearErrors(nameof(Description));
                SuccessMessage = "";
            }
        }
    }

    public CatalogTypeRef? SelectedType
    {
        get => _selectedType;
        set
        {
            if (SetProperty(ref _selectedType, value))
            {
                ClearErrors(nameof(SelectedType));
                SuccessMessage = "";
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

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(ShowGeneralError));
            }
        }
    }

    public string SuccessMessage
    {
        get => _successMessage;
        private set => SetProperty(ref _successMessage, value);
    }

    public bool IsStaleConflict
    {
        get => _isStaleConflict;
        private set
        {
            if (SetProperty(ref _isStaleConflict, value))
            {
                OnPropertyChanged(nameof(ShowGeneralError));
            }
        }
    }

    public bool ShowGeneralError => !IsStaleConflict && !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    private bool CanSave => !IsEditMode || HasETag;

    public void ShowSuccess(string message) => SuccessMessage = message;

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
        if (_productId is not { } id || _disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        ClearErrors();
        try
        {
            var latest = await _catalog.GetProductAsync(id, _lifetime.Token);
            ApplyLoadedProduct(latest.Value, latest.ETag);
            IsStaleConflict = false;
            ProductSaved?.Invoke(this, latest);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ApiException api)
        {
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.EditProduct);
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

        if (!ValidateClientFields(out var typeId, out var normalizedName, out var normalizedDescription, out var status))
        {
            ErrorMessage = "Revisa los campos marcados antes de guardar.";
            return;
        }

        IsBusy = true;
        try
        {
            VersionedResource<CatalogProduct> saved;
            if (_productId is { } id)
            {
                saved = await _catalog.EditProductAsync(
                    id,
                    ETag,
                    _currentStatus,
                    typeId,
                    normalizedName,
                    normalizedDescription,
                    status,
                    _lifetime.Token);
                ApplyLoadedProduct(saved.Value, saved.ETag);
                SuccessMessage = "Producto actualizado correctamente.";
            }
            else
            {
                saved = await _catalog.CreateProductAsync(
                    typeId,
                    normalizedName,
                    normalizedDescription,
                    _lifetime.Token);
                ApplyLoadedProduct(saved.Value, saved.ETag);
                SuccessMessage = "Producto creado en borrador.";
            }

            ProductSaved?.Invoke(this, saved);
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
        out int typeId,
        out string normalizedName,
        out string? normalizedDescription,
        out CatalogStatus status)
    {
        typeId = 0;
        normalizedName = "";
        normalizedDescription = null;
        status = _currentStatus;
        var valid = true;

        if (SelectedType is null)
        {
            SetError(nameof(SelectedType), "Selecciona un tipo de producto.");
            valid = false;
        }
        else
        {
            typeId = SelectedType.Id;
        }

        try
        {
            normalizedName = CatalogValidation.ProductName(Name);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Name), error.Message);
            valid = false;
        }

        try
        {
            normalizedDescription = CatalogValidation.ProductDescription(Description);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Description), error.Message);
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
                SetError(nameof(SelectedStatus), "Un producto publicado o retirado no puede regresar a borrador.");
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
        var operation = IsEditMode ? CatalogOperation.EditProduct : CatalogOperation.CreateProduct;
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

    private void ApplyLoadedProduct(CatalogProduct product, string etag)
    {
        _currentStatus = product.Status;
        _name = product.Name;
        _description = product.Description ?? "";
        _selectedType = Types.FirstOrDefault(type => type.Id == product.TypeId) ?? Types.FirstOrDefault();
        OnPropertyChanged(nameof(CurrentStatus));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(SelectedType));
        RebuildStatusOptions(product.Status);
        ETag = etag;
    }

    private void RebuildStatusOptions(CatalogStatus status)
    {
        AvailableStatuses.Clear();
        foreach (var option in CatalogStatusOption.AllowedFrom(status))
        {
            AvailableStatuses.Add(option);
        }
        _selectedStatus = AvailableStatuses.FirstOrDefault(option => option.Status == status)
            ?? AvailableStatuses.FirstOrDefault();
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
                IsEditMode ? CatalogOperation.EditProduct : CatalogOperation.CreateProduct),
            _ => "Ocurrió un error inesperado al guardar el producto."
        };
    }

    private void NotifyCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        ReloadCurrentCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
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
