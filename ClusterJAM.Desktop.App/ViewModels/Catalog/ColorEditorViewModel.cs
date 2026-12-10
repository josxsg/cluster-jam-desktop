using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed record ColorPresetOption(string Label, string Hex);

public sealed class ColorEditorViewModel : ValidatableObservableObject, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> ServerFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = nameof(Name),
            ["hex"] = nameof(Hex)
        };

    private static readonly IReadOnlyList<ColorPresetOption> DefaultPresets =
    [
        new("Negro", "#000000"),
        new("Blanco", "#FFFFFF"),
        new("Gris", "#6B7280"),
        new("Rojo", "#DC2626"),
        new("Vino", "#7F1D1D"),
        new("Azul", "#2563EB"),
        new("Marino", "#1E3A8A"),
        new("Verde", "#16A34A"),
        new("Olivo", "#556B2F"),
        new("Beige", "#D6C7B2")
    ];

    private readonly CatalogService _catalog;
    private readonly int? _colorId;
    private readonly CancellationTokenSource _lifetime = new();
    private string _etag = "";
    private string _name = "";
    private string _hex = "";
    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _isStaleConflict;
    private bool _isBusy;
    private bool _disposed;

    public ColorEditorViewModel(
        CatalogService catalog,
        CatalogColorRef? existingColor = null,
        string? initialETag = null)
    {
        _catalog = catalog;
        _colorId = existingColor?.Id;

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && CanSave, HandleUnexpectedError);
        ReloadCurrentCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy && IsEditMode, HandleUnexpectedError);
        CloseCommand = new RelayCommand(_ => CloseRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);
        SelectPresetHexCommand = new RelayCommand(SelectPresetHex, () => !IsBusy);

        if (existingColor is not null)
        {
            ApplyLoadedColor(existingColor, initialETag ?? "");
        }
    }

    public event EventHandler<VersionedResource<CatalogColorRef>>? ColorSaved;
    public event EventHandler? CloseRequested;

    public IReadOnlyList<ColorPresetOption> PresetSwatches => DefaultPresets;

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

    public RelayCommand SelectPresetHexCommand
    {
        get;
    }

    public int? ColorId => _colorId;

    public bool IsEditMode => _colorId is not null;

    public bool IsCreateMode => _colorId is null;

    public string FormTitle => IsEditMode ? $"Editar color · #{_colorId}" : "Nuevo color";

    public string SubmitLabel => IsEditMode ? "Guardar color" : "Crear color";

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

    public string Hex
    {
        get => _hex;
        set
        {
            if (SetProperty(ref _hex, value))
            {
                ClearErrors(nameof(Hex));
                SuccessMessage = "";
                OnPropertyChanged(nameof(PreviewHex));
            }
        }
    }

    public string PreviewHex => Hex;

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
        if (_colorId is not { } id || _disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        ClearErrors();
        try
        {
            var latest = await _catalog.GetColorAsync(id, _lifetime.Token);
            if (_disposed)
            {
                return;
            }
            ApplyLoadedColor(latest.Value, latest.ETag);
            IsStaleConflict = false;
            ColorSaved?.Invoke(this, latest);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ApiException api)
        {
            if (!_disposed)
            {
                ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.EditColor);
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

        if (!ValidateClientFields(out var normalizedName, out var normalizedHex))
        {
            ErrorMessage = "Revisa los campos marcados antes de guardar.";
            return;
        }

        IsBusy = true;
        try
        {
            VersionedResource<CatalogColorRef> saved;
            if (_colorId is { } id)
            {
                saved = await _catalog.EditColorAsync(id, ETag, normalizedName, normalizedHex, _lifetime.Token);
                if (_disposed)
                {
                    return;
                }
                ApplyLoadedColor(saved.Value, saved.ETag);
                SuccessMessage = "Color actualizado correctamente.";
            }
            else
            {
                saved = await _catalog.CreateColorAsync(normalizedName, normalizedHex, _lifetime.Token);
                if (_disposed)
                {
                    return;
                }
                ApplyLoadedColor(saved.Value, saved.ETag);
                SuccessMessage = "Color creado correctamente.";
            }

            ColorSaved?.Invoke(this, saved);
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

    private bool ValidateClientFields(out string normalizedName, out string normalizedHex)
    {
        normalizedName = "";
        normalizedHex = "";
        var valid = true;

        try
        {
            normalizedName = CatalogValidation.ReferenceName(Name, "color");
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Name), error.Message);
            valid = false;
        }

        try
        {
            normalizedHex = CatalogValidation.ColorHex(Hex);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Hex), error.Message);
            valid = false;
        }

        return valid;
    }

    private void SelectPresetHex(object? parameter)
    {
        if (parameter is string hex && !string.IsNullOrWhiteSpace(hex))
        {
            Hex = hex;
        }
    }

    private void HandleApiError(ApiException api)
    {
        var operation = IsEditMode ? CatalogOperation.EditColor : CatalogOperation.CreateColor;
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

    private void ApplyLoadedColor(CatalogColorRef color, string etag)
    {
        _name = color.Name;
        _hex = color.Hex;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Hex));
        OnPropertyChanged(nameof(PreviewHex));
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
                IsEditMode ? CatalogOperation.EditColor : CatalogOperation.CreateColor),
            _ => "Ocurrió un error inesperado al guardar el color."
        };
    }

    private void NotifyCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        ReloadCurrentCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged();
        SelectPresetHexCommand.NotifyCanExecuteChanged();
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
