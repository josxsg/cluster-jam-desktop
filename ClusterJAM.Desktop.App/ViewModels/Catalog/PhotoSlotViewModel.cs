using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class PhotoSlotViewModel : ObservableObject, IDisposable
{
    private static readonly SolidColorBrush EmptyBg = CreateBrush(0xF1, 0xF5, 0xF9);
    private static readonly SolidColorBrush EmptyFg = CreateBrush(0x47, 0x55, 0x69);
    private static readonly SolidColorBrush ActiveBg = CreateBrush(0xDC, 0xFC, 0xE7);
    private static readonly SolidColorBrush ActiveFg = CreateBrush(0x16, 0x65, 0x34);
    private static readonly SolidColorBrush RetiredBg = CreateBrush(0xFE, 0xF3, 0xC7);
    private static readonly SolidColorBrush RetiredFg = CreateBrush(0x92, 0x40, 0x0E);

    private readonly CatalogService _catalog;
    private readonly Guid _productId;
    private readonly IPhotoInteractionService _interactions;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource _slotCts = new();
    private int _colorId;
    private string _colorName = "";
    private PhotoSlotStatus _slot = new(PhotoSlotState.Empty, null, null);
    private PhotoLinks? _cachedLinks;
    private BitmapSource? _thumbnailImage;
    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _isStaleConflict;
    private bool _isBusy;
    private bool _disposed;

    public PhotoSlotViewModel(
        CatalogService catalog,
        Guid productId,
        PhotoSide side,
        IPhotoInteractionService interactions)
    {
        _catalog = catalog;
        _productId = productId;
        Side = side;
        _interactions = interactions;

        UploadCommand = new AsyncRelayCommand(UploadAsync, () => !IsBusy && _colorId > 0, HandleUnexpectedError);
        RetireCommand = new AsyncRelayCommand(RetireAsync, () => CanRetire, HandleUnexpectedError);
        ViewFullImageCommand = new AsyncRelayCommand(ViewFullImageAsync, () => CanViewFull, HandleUnexpectedError);
        ReloadCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy && _colorId > 0, HandleUnexpectedError);
    }

    public PhotoSide Side
    {
        get;
    }

    public string SideTitle => Side == PhotoSide.Front ? "Frente (FRONT)" : "Reverso (BACK)";

    public string SideShortLabel => Side == PhotoSide.Front ? "frontal (FRONT)" : "trasera (BACK)";

    public AsyncRelayCommand UploadCommand
    {
        get;
    }

    public AsyncRelayCommand RetireCommand
    {
        get;
    }

    public AsyncRelayCommand ViewFullImageCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public PhotoSlotState State => _slot.State;

    public string ETag => _slot.ETag ?? "";

    public string RevisionLabel => string.IsNullOrWhiteSpace(ETag)
        ? "Slot sin inicializar (usará If-None-Match: *)"
        : $"Revisión vigente (ETag): {ETag}";

    public string StateBadgeText => State switch
    {
        PhotoSlotState.Active => "Activa",
        PhotoSlotState.Retired => "Retirada",
        _ => "Sin foto"
    };

    public Brush StateBadgeBackground => State switch
    {
        PhotoSlotState.Active => ActiveBg,
        PhotoSlotState.Retired => RetiredBg,
        _ => EmptyBg
    };

    public Brush StateBadgeForeground => State switch
    {
        PhotoSlotState.Active => ActiveFg,
        PhotoSlotState.Retired => RetiredFg,
        _ => EmptyFg
    };

    public string UploadButtonLabel => State == PhotoSlotState.Empty ? "Subir foto" : "Reemplazar foto";

    public string PlaceholderText => State switch
    {
        PhotoSlotState.Retired => "Fotografía retirada. Sube una nueva imagen para reactivar este slot.",
        PhotoSlotState.Active => "Miniatura no disponible en este momento.",
        _ => "Sin fotografía cargada para este color y lado."
    };

    public BitmapSource? ThumbnailImage
    {
        get => _thumbnailImage;
        private set
        {
            if (SetProperty(ref _thumbnailImage, value))
            {
                OnPropertyChanged(nameof(HasThumbnail));
            }
        }
    }

    public bool HasThumbnail => ThumbnailImage is not null;

    public bool CanRetire => !IsBusy && _colorId > 0 && State == PhotoSlotState.Active && !string.IsNullOrWhiteSpace(ETag);

    public bool CanViewFull => !IsBusy && _colorId > 0 && State == PhotoSlotState.Active;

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

    public async Task LoadForColorAsync(int colorId, string colorName)
    {
        if (_disposed)
        {
            return;
        }
        _colorId = colorId;
        _colorName = colorName;
        var token = ResetSlotCancellation();
        await LoadCoreAsync(colorId, token);
    }

    public Task ReloadAsync()
    {
        if (_disposed || _colorId <= 0)
        {
            return Task.CompletedTask;
        }
        var token = ResetSlotCancellation();
        return LoadCoreAsync(_colorId, token);
    }

    private async Task LoadCoreAsync(int colorId, CancellationToken token)
    {
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        IsStaleConflict = false;
        _cachedLinks = null;
        ThumbnailImage = null;
        try
        {
            var status = await _catalog.GetPhotoSlotAsync(_productId, colorId, Side, token);
            if (token.IsCancellationRequested || _colorId != colorId)
            {
                return;
            }
            ApplySlot(status);
            if (status.State == PhotoSlotState.Active)
            {
                await LoadThumbnailSilentlyAsync(colorId, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Color switched or view disposed.
        }
        catch (ApiException api)
        {
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.UploadPhoto);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UploadAsync()
    {
        if (_disposed || _colorId <= 0)
        {
            return;
        }
        ErrorMessage = "";
        SuccessMessage = "";
        IsStaleConflict = false;

        PhotoFileSelection? selection;
        try
        {
            selection = _interactions.PickImageFile();
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            ErrorMessage = error is ArgumentException
                ? error.Message
                : "No se pudo leer el archivo seleccionado.";
            return;
        }

        if (selection is null)
        {
            return;
        }

        try
        {
            // Immediate client-side validation before sending bytes over the network.
            _ = CatalogValidation.ValidatePhoto(selection.Content, selection.FileName);
        }
        catch (ArgumentException validation)
        {
            ErrorMessage = validation.Message;
            return;
        }

        var targetColorId = _colorId;
        var token = _slotCts.Token;
        IsBusy = true;
        try
        {
            var previousState = _slot.State;
            var updated = await _catalog.UploadPhotoAsync(
                _productId,
                targetColorId,
                Side,
                _slot,
                selection.Content,
                selection.FileName,
                token);
            if (token.IsCancellationRequested || _colorId != targetColorId)
            {
                return;
            }

            ApplySlot(updated);
            _cachedLinks = null;
            ThumbnailImage = null;
            await LoadThumbnailSilentlyAsync(targetColorId, token);
            SuccessMessage = previousState == PhotoSlotState.Empty
                ? "Fotografía cargada correctamente."
                : "Fotografía reemplazada correctamente.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Cancelled due to color switch or close.
        }
        catch (ArgumentException validation)
        {
            ErrorMessage = validation.Message;
        }
        catch (ApiException api)
        {
            HandleMutationError(api, CatalogOperation.UploadPhoto);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RetireAsync()
    {
        if (_disposed || !CanRetire)
        {
            return;
        }
        if (!_interactions.ConfirmRetirePhoto(SideShortLabel, _colorName))
        {
            return;
        }

        ErrorMessage = "";
        SuccessMessage = "";
        IsStaleConflict = false;
        var targetColorId = _colorId;
        var token = _slotCts.Token;
        IsBusy = true;
        try
        {
            var retired = await _catalog.RetirePhotoAsync(_productId, targetColorId, Side, ETag, token);
            if (token.IsCancellationRequested || _colorId != targetColorId)
            {
                return;
            }

            ApplySlot(retired);
            _cachedLinks = null;
            ThumbnailImage = null;
            SuccessMessage = "Fotografía retirada. Puedes subir una nueva imagen para reactivar el slot.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Cancelled.
        }
        catch (ApiException api)
        {
            HandleMutationError(api, CatalogOperation.RetirePhoto);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ViewFullImageAsync()
    {
        if (_disposed || !CanViewFull)
        {
            return;
        }
        ErrorMessage = "";
        var targetColorId = _colorId;
        var token = _slotCts.Token;
        IsBusy = true;
        try
        {
            var links = await EnsureFreshLinksAsync(targetColorId, forceRefresh: false, token);
            byte[] bytes;
            try
            {
                bytes = await _catalog.DownloadPhotoBytesAsync(links.ImageUrl, token);
            }
            catch (ApiException api) when (api.Status is 400 or 403 or 404)
            {
                // Signed link expired right before download: request fresh 60s links once.
                links = await EnsureFreshLinksAsync(targetColorId, forceRefresh: true, token);
                bytes = await _catalog.DownloadPhotoBytesAsync(links.ImageUrl, token);
            }

            var bitmap = BitmapImageDecoder.Decode(bytes);
            if (bitmap is null)
            {
                ErrorMessage = "No se pudo decodificar la imagen completa recibida del almacenamiento.";
                return;
            }

            _interactions.ShowFullImage($"{SideTitle} · {_colorName}", bitmap);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Cancelled.
        }
        catch (ApiException api)
        {
            ErrorMessage = CatalogErrorMessages.For(api, CatalogOperation.UploadPhoto);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadThumbnailSilentlyAsync(int colorId, CancellationToken token)
    {
        try
        {
            var links = await EnsureFreshLinksAsync(colorId, forceRefresh: true, token);
            var bytes = await _catalog.DownloadPhotoBytesAsync(links.ThumbnailUrl, token);
            if (!token.IsCancellationRequested && _colorId == colorId)
            {
                ThumbnailImage = BitmapImageDecoder.Decode(bytes);
            }
        }
        catch (Exception error) when (error is ApiException or OperationCanceledException)
        {
            // Keep slot metadata visible even if temporary storage preview download fails.
            ThumbnailImage = null;
        }
    }

    private async Task<PhotoLinks> EnsureFreshLinksAsync(int colorId, bool forceRefresh, CancellationToken token)
    {
        if (!forceRefresh && _cachedLinks is { } existing && !_catalog.AreLinksExpiringSoon(existing))
        {
            return existing;
        }
        var fresh = await _catalog.GetPhotoLinksAsync(_productId, colorId, Side, token);
        _cachedLinks = fresh;
        return fresh;
    }

    private void HandleMutationError(ApiException api, CatalogOperation operation)
    {
        if (api.Status is 412 or 428)
        {
            IsStaleConflict = true;
        }
        ErrorMessage = CatalogErrorMessages.For(api, operation);
    }

    private void ApplySlot(PhotoSlotStatus status)
    {
        _slot = status;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(ETag));
        OnPropertyChanged(nameof(RevisionLabel));
        OnPropertyChanged(nameof(StateBadgeText));
        OnPropertyChanged(nameof(StateBadgeBackground));
        OnPropertyChanged(nameof(StateBadgeForeground));
        OnPropertyChanged(nameof(UploadButtonLabel));
        OnPropertyChanged(nameof(PlaceholderText));
        NotifyCommands();
    }

    private CancellationToken ResetSlotCancellation()
    {
        _slotCts.Cancel();
        _slotCts.Dispose();
        _slotCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        return _slotCts.Token;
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
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.UploadPhoto),
            _ => "Ocurrió un error inesperado al gestionar la fotografía."
        };
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanRetire));
        OnPropertyChanged(nameof(CanViewFull));
        UploadCommand.NotifyCanExecuteChanged();
        RetireCommand.NotifyCanExecuteChanged();
        ViewFullImageCommand.NotifyCanExecuteChanged();
        ReloadCommand.NotifyCanExecuteChanged();
    }

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _slotCts.Cancel();
        _slotCts.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
