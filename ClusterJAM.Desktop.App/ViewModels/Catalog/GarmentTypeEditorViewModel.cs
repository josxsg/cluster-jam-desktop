using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class GarmentTypeEditorViewModel : CatalogEditorViewModel, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> ServerFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = nameof(Name)
        };

    private readonly CatalogService _catalog;
    private readonly int? _typeId;
    private readonly CancellationTokenSource _lifetime = new();
    private string _name = "";
    private bool _disposed;

    public GarmentTypeEditorViewModel(
        CatalogService catalog,
        CatalogTypeRef? existingType = null,
        string? initialETag = null)
    {
        _catalog = catalog;
        _typeId = existingType?.Id;

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && CanSave, HandleUnexpectedError);
        ReloadCurrentCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy && IsEditMode, HandleUnexpectedError);
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);

        if (existingType is not null)
        {
            ApplyLoadedType(existingType, initialETag ?? "");
        }
    }

    public event EventHandler<VersionedResource<CatalogTypeRef>>? TypeSaved;
    public event EventHandler? CloseRequested;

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

    public int? TypeId => _typeId;

    public bool IsEditMode => _typeId is not null;

    public bool IsCreateMode => _typeId is null;

    public string FormTitle => IsEditMode ? $"Editar tipo · #{_typeId}" : "Nuevo tipo de prenda";

    public string SubmitLabel => IsEditMode ? "Guardar tipo" : "Crear tipo";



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
        if (_typeId is not { } id || _disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        ClearErrors();
        try
        {
            var latest = await _catalog.GetTypeAsync(id, _lifetime.Token);
            if (_disposed)
            {
                return;
            }
            ApplyLoadedType(latest.Value, latest.ETag);
            IsStaleConflict = false;
            TypeSaved?.Invoke(this, latest);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ApiException api)
        {
            if (!_disposed)
            {
                ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.EditType);
            }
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

        if (!ValidateClientFields(out var normalizedName))
        {
            ErrorMessage = "Revisa los campos marcados antes de guardar.";
            return;
        }

        IsBusy = true;
        try
        {
            VersionedResource<CatalogTypeRef> saved;
            if (_typeId is { } id)
            {
                saved = await _catalog.EditTypeAsync(id, ETag, normalizedName, _lifetime.Token);
                if (_disposed)
                {
                    return;
                }
                ApplyLoadedType(saved.Value, saved.ETag);
                SuccessMessage = "Tipo de prenda actualizado correctamente.";
            }
            else
            {
                saved = await _catalog.CreateTypeAsync(normalizedName, _lifetime.Token);
                if (_disposed)
                {
                    return;
                }
                ApplyLoadedType(saved.Value, saved.ETag);
                SuccessMessage = "Tipo de prenda creado correctamente.";
            }

            TypeSaved?.Invoke(this, saved);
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
            if (!_disposed)
            {
                HandleApiError(api);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool ValidateClientFields(out string normalizedName)
    {
        normalizedName = "";
        try
        {
            normalizedName = CatalogValidation.ReferenceName(Name, "tipo de prenda");
            return true;
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Name), error.Message);
            return false;
        }
    }

    private void HandleApiError(ApiException api)
    {
        var operation = IsEditMode ? CatalogOperation.EditType : CatalogOperation.CreateType;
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
                CatalogErrorMessages.FormatReferenceFieldError);
            ErrorMessage = unmatched.Count > 0
                ? CatalogErrorMessages.For(api, operation)
                : "Revisa los campos marcados en el formulario.";
            return;
        }

        ErrorMessage = CatalogErrorMessages.For(api, operation);
    }

    private void ApplyLoadedType(CatalogTypeRef type, string etag)
    {
        _name = type.Name;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(FormTitle));
        ETag = etag;
    }

    private void HandleUnexpectedError(Exception error)
    {
        if (_disposed || error is OperationCanceledException && _lifetime.IsCancellationRequested)
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => CatalogErrorMessages.For(api,
                IsEditMode ? CatalogOperation.EditType : CatalogOperation.CreateType),
            _ => "Ocurrió un error inesperado al guardar el tipo de prenda."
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
