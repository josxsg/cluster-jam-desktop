using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class VariantInventoryViewModel : ValidatableObservableObject, IDisposable
{
    public const int DefaultMovementsPageSize = 20;

    private static readonly IReadOnlyDictionary<string, string> ServerFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["quantityDelta"] = nameof(DeltaText),
            ["reason"] = nameof(Reason)
        };

    private readonly CatalogService _catalog;
    private readonly ProductVariantsViewModel _variants;
    private readonly Func<Guid> _idempotencyKeyFactory;
    private readonly HashSet<Guid> _loadedMovementIds = [];
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource _selectionCts = new();
    private CatalogVariantRowViewModel? _selectedVariant;
    private InventoryBalance? _balance;
    private int? _nextAfterVersion;
    private string _deltaText = "";
    private string _reason = "";
    private Guid? _pendingIdempotencyKey;
    private string? _pendingPayloadSignature;
    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _isLoading;
    private bool _isSubmitting;
    private bool _isLoadingMoreMovements;
    private bool _hasLoadedMovements;
    private bool _suppressSelectionAutoLoad;
    private bool _disposed;

    public VariantInventoryViewModel(
        CatalogService catalog,
        ProductVariantsViewModel variants,
        Func<Guid>? idempotencyKeyFactory = null)
    {
        _catalog = catalog;
        _variants = variants;
        _idempotencyKeyFactory = idempotencyKeyFactory ?? Guid.NewGuid;

        ReloadCommand = new AsyncRelayCommand(ReloadCurrentVariantAsync,
            () => !IsBusy && SelectedVariant is not null, HandleUnexpectedError);
        SubmitAdjustmentCommand = new AsyncRelayCommand(SubmitAdjustmentAsync,
            () => !IsBusy && SelectedVariant is not null && Balance is not null, HandleUnexpectedError);
        LoadMoreMovementsCommand = new AsyncRelayCommand(LoadMoreMovementsAsync,
            () => !IsBusy && SelectedVariant is not null && HasMoreMovements, HandleUnexpectedError);
        GoToVariantsCommand = new RelayCommand(_ => GoToVariantsRequested?.Invoke(this, EventArgs.Empty));

        _variants.Variants.CollectionChanged += OnVariantsCollectionChanged;
    }

    public event EventHandler? GoToVariantsRequested;

    public ObservableCollection<CatalogVariantRowViewModel> Variants => _variants.Variants;

    public ObservableCollection<InventoryMovementRowViewModel> Movements { get; } = [];

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public AsyncRelayCommand SubmitAdjustmentCommand
    {
        get;
    }

    public AsyncRelayCommand LoadMoreMovementsCommand
    {
        get;
    }

    public RelayCommand GoToVariantsCommand
    {
        get;
    }

    public bool HasVariants => Variants.Count > 0;

    public bool HasMoreVariants => _variants.HasMorePages;

    public AsyncRelayCommand LoadMoreVariantsCommand => _variants.LoadMoreCommand;

    public CatalogVariantRowViewModel? SelectedVariant
    {
        get => _selectedVariant;
        set
        {
            if (SetProperty(ref _selectedVariant, value))
            {
                InvalidatePendingIdempotencyKey();
                ErrorMessage = "";
                SuccessMessage = "";
                ClearErrors();
                OnPropertyChanged(nameof(HasSelectedVariant));
                UpdatePreviewProperties();
                NotifyCommands();
                if (!_suppressSelectionAutoLoad && value is not null)
                {
                    _ = LoadVariantInventoryAsync(value.Id);
                }
            }
        }
    }

    public bool HasSelectedVariant => SelectedVariant is not null;

    public InventoryBalance? Balance
    {
        get => _balance;
        private set
        {
            if (SetProperty(ref _balance, value))
            {
                OnPropertyChanged(nameof(HasBalance));
                OnPropertyChanged(nameof(PhysicalQuantityText));
                OnPropertyChanged(nameof(ReservedQuantityText));
                OnPropertyChanged(nameof(AvailableQuantityText));
                OnPropertyChanged(nameof(VersionText));
                UpdatePreviewProperties();
                NotifyCommands();
            }
        }
    }

    public bool HasBalance => Balance is not null;

    public string PhysicalQuantityText => Balance?.PhysicalQuantity.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string ReservedQuantityText => Balance?.ReservedQuantity.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string AvailableQuantityText => Balance?.AvailableQuantity.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string VersionText => Balance is { } balance
        ? $"v{balance.Version.ToString(CultureInfo.InvariantCulture)}"
        : "—";

    public string DeltaText
    {
        get => _deltaText;
        set
        {
            if (SetProperty(ref _deltaText, value))
            {
                ClearErrors(nameof(DeltaText));
                InvalidatePendingIdempotencyKey();
                SuccessMessage = "";
                UpdatePreviewProperties();
            }
        }
    }

    public string Reason
    {
        get => _reason;
        set
        {
            if (SetProperty(ref _reason, value))
            {
                ClearErrors(nameof(Reason));
                InvalidatePendingIdempotencyKey();
                SuccessMessage = "";
            }
        }
    }

    public Guid? PendingIdempotencyKey => _pendingIdempotencyKey;

    public bool HasPendingRetryKey => _pendingIdempotencyKey is not null;

    public string SubmitLabel => HasPendingRetryKey ? "Reintentar ajuste" : "Aplicar ajuste";

    public string PendingRetryNotice => HasPendingRetryKey
        ? "Se conserva la misma clave de idempotencia para reintentar de forma segura sin duplicar el movimiento."
        : "";

    public string PreviewSummary
    {
        get
        {
            if (Balance is not { } balance || !TryParseSignedDelta(DeltaText, out var delta) || delta == 0)
            {
                return "";
            }
            var projectedPhysical = (long)balance.PhysicalQuantity + delta;
            var projectedAvailable = (long)balance.AvailableQuantity + delta;
            if (projectedPhysical < balance.ReservedQuantity)
            {
                return $"Stock insuficiente: el físico resultante ({projectedPhysical}) sería menor que el reservado ({balance.ReservedQuantity}).";
            }
            return $"Resultado estimado: Físico {projectedPhysical} · Disponible {projectedAvailable} (Reservado permanece en {balance.ReservedQuantity}).";
        }
    }

    public bool IsPreviewWarning
    {
        get
        {
            if (Balance is not { } balance || !TryParseSignedDelta(DeltaText, out var delta) || delta == 0)
            {
                return false;
            }
            return (long)balance.PhysicalQuantity + delta < balance.ReservedQuantity;
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string SuccessMessage
    {
        get => _successMessage;
        private set => SetProperty(ref _successMessage, value);
    }

    public bool IsBusy => _isLoading || _isSubmitting || _isLoadingMoreMovements;

    public bool IsIdle => !IsBusy;

    public bool HasMoreMovements => _nextAfterVersion is not null;

    public bool ShowEmptyMovements =>
        !_isLoading && _hasLoadedMovements && string.IsNullOrEmpty(ErrorMessage) && Movements.Count == 0;

    public string MovementsSummary => Movements.Count switch
    {
        0 => "0 movimientos registrados.",
        1 => "1 movimiento cargado.",
        _ => $"{Movements.Count} movimientos cargados."
    };

    public async Task EnsureInitializedAsync()
    {
        await _variants.EnsureLoadedAsync();
        OnPropertyChanged(nameof(HasVariants));
        OnPropertyChanged(nameof(HasMoreVariants));
        if (SelectedVariant is null && Variants.Count > 0)
        {
            await SelectVariantAsync(Variants[0]);
        }
    }

    public async Task SelectVariantAsync(CatalogVariantRowViewModel variant)
    {
        _suppressSelectionAutoLoad = true;
        try
        {
            SelectedVariant = variant;
        }
        finally
        {
            _suppressSelectionAutoLoad = false;
        }
        await LoadVariantInventoryAsync(variant.Id);
    }

    public async Task ReloadCurrentVariantAsync()
    {
        if (SelectedVariant is { } selected)
        {
            await LoadVariantInventoryAsync(selected.Id);
        }
    }

    private async Task LoadVariantInventoryAsync(Guid variantId)
    {
        if (_disposed)
        {
            return;
        }
        var token = ResetSelectionCancellation();
        SetLoading(true);
        ErrorMessage = "";
        try
        {
            var balance = await _catalog.GetInventoryBalanceAsync(variantId, token);
            var history = await _catalog.ListInventoryMovementsAsync(variantId, 0, DefaultMovementsPageSize, token);
            if (token.IsCancellationRequested || SelectedVariant?.Id != variantId)
            {
                return;
            }

            Balance = balance;
            Movements.Clear();
            _loadedMovementIds.Clear();
            AppendMovements(history.Items);
            _nextAfterVersion = history.NextAfterVersion;
            _hasLoadedMovements = true;
            RaiseMovementsState();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Variant switched or disposed.
        }
        catch (ApiException api)
        {
            Balance = null;
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.AdjustInventory);
        }
        finally
        {
            SetLoading(false);
        }
    }

    private async Task LoadMoreMovementsAsync()
    {
        if (_disposed || SelectedVariant is not { } selected || _nextAfterVersion is not { } cursor)
        {
            return;
        }
        var token = _selectionCts.Token;
        SetLoadingMoreMovements(true);
        ErrorMessage = "";
        try
        {
            var history = await _catalog.ListInventoryMovementsAsync(
                selected.Id, cursor, DefaultMovementsPageSize, token);
            if (token.IsCancellationRequested || SelectedVariant?.Id != selected.Id)
            {
                return;
            }
            AppendMovements(history.Items);
            _nextAfterVersion = history.NextAfterVersion;
            RaiseMovementsState();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Variant switched or disposed.
        }
        catch (ApiException api)
        {
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.General);
        }
        finally
        {
            SetLoadingMoreMovements(false);
        }
    }

    private async Task SubmitAdjustmentAsync()
    {
        if (_disposed || SelectedVariant is not { } selected || Balance is null)
        {
            return;
        }
        ErrorMessage = "";
        SuccessMessage = "";
        ClearErrors();

        if (!ValidateAdjustmentInputs(out var delta, out var normalizedReason))
        {
            ErrorMessage = "Revisa los campos marcados antes de aplicar el ajuste.";
            return;
        }

        var signature = BuildPayloadSignature(selected.Id, delta, normalizedReason);
        if (_pendingIdempotencyKey is null
            || !string.Equals(_pendingPayloadSignature, signature, StringComparison.Ordinal))
        {
            _pendingIdempotencyKey = _idempotencyKeyFactory();
            _pendingPayloadSignature = signature;
            RaiseIdempotencyState();
        }

        var idempotencyKey = _pendingIdempotencyKey.Value;
        SetSubmitting(true);
        try
        {
            var result = await _catalog.AdjustInventoryAsync(
                selected.Id,
                idempotencyKey,
                delta,
                normalizedReason,
                _lifetime.Token);

            InvalidatePendingIdempotencyKey();
            var movement = result.Movement;
            Balance = new InventoryBalance(
                movement.VariantId,
                movement.PhysicalAfter,
                movement.ReservedQuantity,
                movement.AvailableQuantity,
                movement.InventoryVersion);
            AppendMovements([movement]);
            RaiseMovementsState();

            _deltaText = "";
            _reason = "";
            OnPropertyChanged(nameof(DeltaText));
            OnPropertyChanged(nameof(Reason));
            UpdatePreviewProperties();

            SuccessMessage = result.IdempotencyReplayed
                ? $"El ajuste ya había sido registrado previamente (reproducción idempotente). Movimiento v{movement.InventoryVersion} sincronizado."
                : $"Ajuste aplicado correctamente (versión de inventario #{movement.InventoryVersion}).";

            await RefreshAuthoritativeBalanceSilentlyAsync(selected.Id);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // View disposed.
        }
        catch (ArgumentException validation)
        {
            InvalidatePendingIdempotencyKey();
            ErrorMessage = validation.Message;
        }
        catch (ApiException api)
        {
            HandleAdjustmentApiError(api);
        }
        finally
        {
            SetSubmitting(false);
        }
    }

    private async Task RefreshAuthoritativeBalanceSilentlyAsync(Guid variantId)
    {
        try
        {
            var latestBalance = await _catalog.GetInventoryBalanceAsync(variantId, _lifetime.Token);
            if (SelectedVariant?.Id == variantId)
            {
                Balance = latestBalance;
            }
        }
        catch (Exception error) when (error is ApiException or OperationCanceledException)
        {
            // Keep the movement-derived balance if the follow-up read fails transiently.
        }
    }

    private void HandleAdjustmentApiError(ApiException api)
    {
        var isTransient = api.Status is 429 or >= 500
            || api.Code is "SERVICE_UNAVAILABLE" or "REQUEST_TIMEOUT" or "CONNECTION_FAILED";
        if (!isTransient)
        {
            InvalidatePendingIdempotencyKey();
        }

        if (api.Status == 422 && api.ValidationErrors.Count > 0)
        {
            var unmatched = ApplyServerValidationErrors(
                api.ValidationErrors,
                ServerFieldMap,
                CatalogErrorMessages.FormatFieldError);
            ErrorMessage = unmatched.Count > 0
                ? CatalogErrorMessages.For(api, CatalogOperation.AdjustInventory)
                : "Revisa los campos marcados en el formulario.";
            return;
        }

        ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.AdjustInventory);
    }

    private bool ValidateAdjustmentInputs(out int delta, out string normalizedReason)
    {
        delta = 0;
        normalizedReason = "";
        var valid = true;

        if (!TryParseSignedDelta(DeltaText, out delta))
        {
            SetError(nameof(DeltaText), "Escribe un número entero positivo o negativo distinto de cero (ejemplo: +10 o -2).");
            valid = false;
        }
        else
        {
            try
            {
                delta = CatalogValidation.AdjustmentDelta(delta);
            }
            catch (ArgumentException error)
            {
                SetError(nameof(DeltaText), error.Message);
                valid = false;
            }
        }

        try
        {
            normalizedReason = CatalogValidation.AdjustmentReason(Reason);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(Reason), error.Message);
            valid = false;
        }

        return valid;
    }

    private static bool TryParseSignedDelta(string? text, out int delta) =>
        int.TryParse(text?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out delta);

    private static string BuildPayloadSignature(Guid variantId, int delta, string normalizedReason) =>
        string.Create(CultureInfo.InvariantCulture, $"{variantId:D}\n{delta}\n{normalizedReason}");

    private void AppendMovements(IReadOnlyList<InventoryMovement> items)
    {
        foreach (var item in items)
        {
            if (_loadedMovementIds.Add(item.Id))
            {
                Movements.Add(new InventoryMovementRowViewModel(item));
            }
        }
    }

    private void InvalidatePendingIdempotencyKey()
    {
        if (_pendingIdempotencyKey is null && _pendingPayloadSignature is null)
        {
            return;
        }
        _pendingIdempotencyKey = null;
        _pendingPayloadSignature = null;
        RaiseIdempotencyState();
    }

    private void RaiseIdempotencyState()
    {
        OnPropertyChanged(nameof(PendingIdempotencyKey));
        OnPropertyChanged(nameof(HasPendingRetryKey));
        OnPropertyChanged(nameof(SubmitLabel));
        OnPropertyChanged(nameof(PendingRetryNotice));
    }

    private void UpdatePreviewProperties()
    {
        OnPropertyChanged(nameof(PreviewSummary));
        OnPropertyChanged(nameof(IsPreviewWarning));
    }

    private void RaiseMovementsState()
    {
        OnPropertyChanged(nameof(HasMoreMovements));
        OnPropertyChanged(nameof(ShowEmptyMovements));
        OnPropertyChanged(nameof(MovementsSummary));
        NotifyCommands();
    }

    private void OnVariantsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        OnPropertyChanged(nameof(HasVariants));
        OnPropertyChanged(nameof(HasMoreVariants));
        if (SelectedVariant is not null)
        {
            var updated = Variants.FirstOrDefault(item => item.Id == SelectedVariant.Id);
            if (updated is not null && !ReferenceEquals(updated, SelectedVariant))
            {
                _suppressSelectionAutoLoad = true;
                try
                {
                    SelectedVariant = updated;
                }
                finally
                {
                    _suppressSelectionAutoLoad = false;
                }
            }
        }
    }

    private CancellationToken ResetSelectionCancellation()
    {
        _selectionCts.Cancel();
        _selectionCts.Dispose();
        _selectionCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        return _selectionCts.Token;
    }

    private void SetLoading(bool value)
    {
        _isLoading = value;
        RaiseBusyProperties();
    }

    private void SetSubmitting(bool value)
    {
        _isSubmitting = value;
        RaiseBusyProperties();
    }

    private void SetLoadingMoreMovements(bool value)
    {
        _isLoadingMoreMovements = value;
        RaiseBusyProperties();
    }

    private void RaiseBusyProperties()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(ShowEmptyMovements));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        SubmitAdjustmentCommand.NotifyCanExecuteChanged();
        LoadMoreMovementsCommand.NotifyCanExecuteChanged();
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
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.AdjustInventory),
            _ => "Ocurrió un error inesperado al consultar o ajustar el inventario."
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _variants.Variants.CollectionChanged -= OnVariantsCollectionChanged;
        _selectionCts.Cancel();
        _selectionCts.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
