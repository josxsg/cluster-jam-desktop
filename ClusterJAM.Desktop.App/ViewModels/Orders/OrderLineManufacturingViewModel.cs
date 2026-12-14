using System.Collections.ObjectModel;
using System.IO;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed class OrderLineManufacturingViewModel : ObservableObject, IDisposable
{
    private readonly OrdersService _ordersService;
    private readonly IOrderArtifactInteractionService _interactions;
    private readonly Guid _orderId;
    private readonly string _folio;
    private readonly OrderLineItem _line;
    private CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _downloadCts;
    private long _requestVersion;
    private OrderManufacturing? _manufacturing;
    private IReadOnlyList<OrderManufacturingApplication> _frontApplications = [];
    private IReadOnlyList<OrderManufacturingApplication> _backApplications = [];
    private string _errorMessage = "";
    private string _statusMessage = "";
    private bool _isBusy;
    private bool _isDownloading;
    private bool _disposed;

    public OrderLineManufacturingViewModel(
        OrdersService ordersService,
        Guid orderId,
        string folio,
        OrderLineItem line,
        IOrderArtifactInteractionService? interactions = null)
    {
        _ordersService = ordersService;
        _orderId = orderId;
        _folio = string.IsNullOrWhiteSpace(folio) ? orderId.ToString("D") : folio.Trim();
        _line = line;
        _interactions = interactions ?? new WpfOrderArtifactInteractionService();

        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty));
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy && !IsDownloading, HandleLoadError);
        DownloadArtifactCommand = new RelayCommand(
            parameter => _ = DownloadFromParameterAsync(parameter),
            () => !IsDownloading);
        CancelDownloadCommand = new RelayCommand(_ => CancelActiveDownload(), () => IsDownloading);
    }

    public event EventHandler? BackRequested;

    public Guid OrderId => _orderId;

    public Guid LineId => _line.LineId;

    public string HeaderTitle => $"Fabricación · Pedido {_folio}";

    public string LineSummary =>
        $"{_line.Quantity} × {_line.ProductName} · {_line.Type} · Talla {_line.Size} · {_line.Color}";

    public ObservableCollection<OrderManufacturingApplicationRowViewModel> Applications { get; } = [];

    public ObservableCollection<OrderArtifactRowViewModel> Originals { get; } = [];

    public ObservableCollection<OrderArtifactRowViewModel> Previews { get; } = [];

    public RelayCommand BackCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public RelayCommand DownloadArtifactCommand
    {
        get;
    }

    public RelayCommand CancelDownloadCommand
    {
        get;
    }

    public OrderManufacturing? Manufacturing
    {
        get => _manufacturing;
        private set
        {
            if (SetProperty(ref _manufacturing, value))
            {
                OnPropertyChanged(nameof(HasManufacturing));
                OnPropertyChanged(nameof(DesignSummary));
                OnPropertyChanged(nameof(HasApplications));
                OnPropertyChanged(nameof(HasOriginals));
                OnPropertyChanged(nameof(HasPreviews));
            }
        }
    }

    public bool HasManufacturing => Manufacturing is not null;

    public bool HasApplications => Applications.Count > 0;

    public bool HasOriginals => Originals.Count > 0;

    public bool HasPreviews => Previews.Count > 0;

    public IReadOnlyList<OrderManufacturingApplication> FrontApplications
    {
        get => _frontApplications;
        private set => SetProperty(ref _frontApplications, value);
    }

    public IReadOnlyList<OrderManufacturingApplication> BackApplications
    {
        get => _backApplications;
        private set => SetProperty(ref _backApplications, value);
    }

    public string SchematicDisclaimer =>
        "Representación esquemática de la evidencia congelada del pedido (escala uniforme y giro horario alrededor del centro; "
        + "no representa un fotomontaje calibrado sobre la fotografía de la prenda).";

    public string PreviewsSchematicNote =>
        "Las vistas previas generadas por el servidor son esquemáticas sobre el diseño aceptado; "
        + "no constituyen un fotomontaje calibrado sobre la fotografía de la prenda.";

    public string DesignSummary => Manufacturing is not null
        ? $"Diseño v{Manufacturing.DesignVersion} · "
            + $"{Applications.Count} aplicación(es) · {Originals.Count} original(es) · {Previews.Count} vista(s) previa(s)"
        : "";

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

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

    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            if (SetProperty(ref _isDownloading, value))
            {
                NotifyCommands();
            }
        }
    }

    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }

        var requestVersion = ++_requestVersion;
        var lifetimeToken = _lifetime.Token;

        CancelInFlightLoad();
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        _loadCts = loadCts;

        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var manifest = await _ordersService.GetLineManufacturingAsync(_orderId, _line.LineId, loadCts.Token);
            if (!IsCurrentRequest(requestVersion, lifetimeToken))
            {
                return;
            }

            ApplyManifest(manifest);
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || lifetimeToken.IsCancellationRequested)
        {
            // Cancelled by reload, navigation back, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                ErrorMessage = OrdersErrorMessages.For(error, OrdersOperation.ReadManufacturing);
            }
        }
        catch (ArgumentException error)
        {
            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                ErrorMessage = error.Message;
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCts, loadCts))
            {
                _loadCts = null;
            }
            loadCts.Dispose();

            if (IsCurrentRequest(requestVersion, lifetimeToken))
            {
                IsBusy = false;
            }
        }
    }

    public async Task DownloadArtifactAsync(OrderArtifactRowViewModel artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        if (_disposed || IsDownloading)
        {
            return;
        }

        ErrorMessage = "";
        StatusMessage = "";

        var suggestedName = ArtifactFileNameSanitizer.BuildSuggestedFileName(
            _folio,
            artifact.KindCode,
            artifact.Qualifier,
            artifact.ArtifactId,
            artifact.MimeType);

        ArtifactSaveSelection? selection;
        try
        {
            selection = _interactions.PickSaveDestination(suggestedName, artifact.MimeType);
        }
        catch (ArgumentException error)
        {
            ErrorMessage = error.Message;
            return;
        }

        if (selection is null)
        {
            return;
        }

        var lifetimeToken = _lifetime.Token;
        CancelActiveDownload();
        var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        _downloadCts = downloadCts;

        IsDownloading = true;
        StatusMessage = $"Descargando {suggestedName}...";
        try
        {
            var safePath = ArtifactFileNameSanitizer.ValidateDestinationPath(selection.DestinationPath);
            var bytes = await _ordersService.DownloadArtifactAsync(
                _orderId,
                _line.LineId,
                artifact.ArtifactId,
                OrdersValidation.MaxArtifactDownloadBytes,
                downloadCts.Token);

            downloadCts.Token.ThrowIfCancellationRequested();
            if (_disposed || lifetimeToken.IsCancellationRequested)
            {
                return;
            }

            await _interactions.SaveFileAsync(safePath, bytes, selection.AllowOverwrite, downloadCts.Token);
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                StatusMessage = $"Archivo guardado correctamente: {Path.GetFileName(safePath)}.";
            }
        }
        catch (OperationCanceledException)
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                StatusMessage = "Descarga cancelada.";
            }
        }
        catch (ApiException error)
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                StatusMessage = "";
                ErrorMessage = OrdersErrorMessages.For(error, OrdersOperation.DownloadArtifact);
            }
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                StatusMessage = "";
                ErrorMessage = error is ArgumentException
                    ? error.Message
                    : $"No se pudo guardar el archivo en la ubicación elegida: {error.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_downloadCts, downloadCts))
            {
                _downloadCts = null;
            }
            downloadCts.Dispose();

            if (!_disposed && !lifetimeToken.IsCancellationRequested)
            {
                IsDownloading = false;
            }
        }
    }

    public void CancelActiveDownload()
    {
        if (_downloadCts is not null)
        {
            _downloadCts.Cancel();
            _downloadCts = null;
        }
    }

    private Task DownloadFromParameterAsync(object? parameter) =>
        parameter switch
        {
            OrderArtifactRowViewModel artifact => DownloadArtifactAsync(artifact),
            OrderManufacturingApplicationRowViewModel app => DownloadArtifactAsync(app.ToArtifactRow()),
            _ => Task.CompletedTask
        };

    private void ApplyManifest(OrderManufacturing manifest)
    {
        var originalsById = manifest.Originals.ToDictionary(item => item.ArtifactId);

        Applications.Clear();
        foreach (var app in manifest.Applications)
        {
            originalsById.TryGetValue(app.OriginalArtifactId, out var original);
            Applications.Add(new OrderManufacturingApplicationRowViewModel(app, original));
        }

        FrontApplications = manifest.Applications
            .Where(app => string.Equals(app.Face.Trim(), ManufacturingFace.Front, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        BackApplications = manifest.Applications
            .Where(app => string.Equals(app.Face.Trim(), ManufacturingFace.Back, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Originals.Clear();
        foreach (var original in manifest.Originals)
        {
            Originals.Add(new OrderArtifactRowViewModel(
                original.ArtifactId,
                "original",
                "Original",
                "",
                original.MimeType,
                original.SizeBytes,
                original.WidthPx,
                original.HeightPx));
        }

        Previews.Clear();
        foreach (var preview in manifest.Previews)
        {
            Previews.Add(new OrderArtifactRowViewModel(
                preview.ArtifactId,
                "vista-previa",
                $"Vista previa ({OrderManufacturingApplicationRowViewModel.FormatFace(preview.Face)})",
                preview.Face,
                preview.MimeType,
                preview.SizeBytes,
                preview.WidthPx,
                preview.HeightPx));
        }

        Manufacturing = manifest;
    }

    private bool IsCurrentRequest(long requestVersion, CancellationToken lifetimeToken) =>
        !_disposed && requestVersion == _requestVersion && !lifetimeToken.IsCancellationRequested;

    private void CancelInFlightLoad()
    {
        if (_loadCts is not null)
        {
            _loadCts.Cancel();
            _loadCts = null;
        }
    }

    private void HandleLoadError(Exception error)
    {
        if (error is OperationCanceledException && (_disposed || _lifetime.IsCancellationRequested))
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => OrdersErrorMessages.For(api, OrdersOperation.ReadManufacturing),
            _ => "Ocurrió un error inesperado al cargar los archivos de fabricación."
        };
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        DownloadArtifactCommand.NotifyCanExecuteChanged();
        CancelDownloadCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _requestVersion++;
        CancelInFlightLoad();
        CancelActiveDownload();
        _lifetime.Cancel();
        _lifetime.Dispose();
        Applications.Clear();
        Originals.Clear();
        Previews.Clear();
        _frontApplications = [];
        _backApplications = [];
        _manufacturing = null;
    }
}
