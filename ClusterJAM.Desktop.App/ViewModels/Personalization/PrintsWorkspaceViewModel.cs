using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed class PrintsWorkspaceViewModel : ValidatableObservableObject, IAdminWorkspace, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> CreateFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = nameof(CreateName),
            ["description"] = nameof(CreateDescription),
            ["surchargeCents"] = nameof(CreateSurchargeText)
        };

    private static readonly IReadOnlyDictionary<string, string> EditFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = nameof(EditName),
            ["description"] = nameof(EditDescription)
        };

    private static readonly IReadOnlyDictionary<string, string> VersionFieldMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["surchargeCents"] = nameof(NewVersionSurchargeText)
        };

    private readonly PersonalizationPrintsService _service;
    private readonly IPhotoInteractionService _interactions;
    private readonly Stack<string?> _previousCursors = new();
    private CancellationTokenSource _sessionCts = new();
    private CancellationTokenSource? _listCts;
    private CancellationTokenSource? _detailCts;
    private CancellationTokenSource? _thumbnailCts;
    private long _listRequestVersion;
    private long _detailRequestVersion;
    private long _thumbnailRequestVersion;

    private string? _currentCursor;
    private string? _nextCursor;
    private int _pageNumber = 1;
    private int _selectedPageSize = PersonalizationValidation.DefaultPageLimit;
    private PrintRowViewModel? _selectedPrint;
    private AdminPrint? _selectedPrintDetail;
    private string? _selectedPrintETag;
    private PrintVersionRowViewModel? _selectedVersion;
    private BitmapSource? _thumbnailImage;
    private string _thumbnailStatusText = "";
    private bool _isLoadingThumbnail;

    private string _editName = "";
    private string _editDescription = "";
    private bool _editActive;

    private bool _isCreatePanelOpen;
    private string _createName = "";
    private string _createDescription = "";
    private string _createSurchargeText = "0.00";
    private string _createImageFileName = "";
    private byte[]? _createImageBytes;

    private string _newVersionSurchargeText = "0.00";
    private string _newVersionImageFileName = "";
    private byte[]? _newVersionImageBytes;

    private string _errorMessage = "";
    private string _successMessage = "";
    private bool _showStaleBanner;
    private bool _isBusy;
    private bool _isDetailBusy;
    private bool _isMutating;
    private bool _hasLoadedOnce;
    private bool _disposed;

    public PrintsWorkspaceViewModel(
        PersonalizationPrintsService service,
        IPhotoInteractionService? interactions = null)
    {
        _service = service;
        _interactions = interactions ?? new WpfPhotoInteractionService();
        PageSizeOptions = [10, 20, 50];

        ReloadCommand = new AsyncRelayCommand(() => LoadPageAsync(_currentCursor, resetHistory: false),
            () => !IsBusy && !IsMutating, HandleError);
        PreviousPageCommand = new AsyncRelayCommand(LoadPreviousPageAsync,
            () => !IsBusy && !IsMutating && HasPreviousPage, HandleError);
        NextPageCommand = new AsyncRelayCommand(LoadNextPageAsync,
            () => !IsBusy && !IsMutating && HasNextPage, HandleError);
        ReloadDetailCommand = new AsyncRelayCommand(ReloadSelectedPrintAsync,
            () => !IsDetailBusy && !IsMutating && SelectedPrint is not null, HandleError);
        ReloadThumbnailCommand = new AsyncRelayCommand(LoadSelectedThumbnailAsync,
            () => !IsLoadingThumbnail && SelectedPrintDetail is not null && SelectedVersion is not null, HandleError);

        OpenCreateCommand = new RelayCommand(_ => OpenCreatePanel(), () => !IsMutating);
        CancelCreateCommand = new RelayCommand(_ => CloseCreatePanel(), () => !IsMutating);
        PickCreateImageCommand = new RelayCommand(_ => PickCreateImage(), () => !IsMutating);
        CreatePrintCommand = new AsyncRelayCommand(CreatePrintAsync, () => !IsMutating, HandleError);

        SavePrintCommand = new AsyncRelayCommand(
            SavePrintAsync,
            () => !IsDetailBusy && !IsMutating && SelectedPrintDetail is not null
                && !string.IsNullOrWhiteSpace(SelectedPrintETag),
            HandleError);
        PickNewVersionImageCommand = new RelayCommand(_ => PickNewVersionImage(),
            () => !IsMutating && SelectedPrintDetail is not null);
        PublishVersionCommand = new AsyncRelayCommand(
            PublishVersionAsync,
            () => !IsDetailBusy && !IsMutating && SelectedPrintDetail is not null,
            HandleError);
    }

    public string SectionTitle => "Estampados";

    public ObservableCollection<PrintRowViewModel> Prints { get; } = [];

    public ObservableCollection<PrintVersionRowViewModel> Versions { get; } = [];

    public IReadOnlyList<int> PageSizeOptions
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public AsyncRelayCommand PreviousPageCommand
    {
        get;
    }

    public AsyncRelayCommand NextPageCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadDetailCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadThumbnailCommand
    {
        get;
    }

    public RelayCommand OpenCreateCommand
    {
        get;
    }

    public RelayCommand CancelCreateCommand
    {
        get;
    }

    public RelayCommand PickCreateImageCommand
    {
        get;
    }

    public AsyncRelayCommand CreatePrintCommand
    {
        get;
    }

    public AsyncRelayCommand SavePrintCommand
    {
        get;
    }

    public RelayCommand PickNewVersionImageCommand
    {
        get;
    }

    public AsyncRelayCommand PublishVersionCommand
    {
        get;
    }

    public int SelectedPageSize
    {
        get => _selectedPageSize;
        set
        {
            if (value is >= PersonalizationValidation.MinPageLimit and <= PersonalizationValidation.MaxPageLimit
                && SetProperty(ref _selectedPageSize, value))
            {
                if (_hasLoadedOnce && !_disposed)
                {
                    _ = LoadPageSafelyAsync(null, resetHistory: true);
                }
            }
        }
    }

    public PrintRowViewModel? SelectedPrint
    {
        get => _selectedPrint;
        set
        {
            if (SetProperty(ref _selectedPrint, value))
            {
                NotifyCommands();
                if (value is null)
                {
                    ClearDetailState();
                }
                else if (!_disposed)
                {
                    _ = LoadPrintDetailSafelyAsync(value.Id);
                }
            }
        }
    }

    public AdminPrint? SelectedPrintDetail
    {
        get => _selectedPrintDetail;
        private set
        {
            if (SetProperty(ref _selectedPrintDetail, value))
            {
                OnPropertyChanged(nameof(HasSelectedDetail));
                OnPropertyChanged(nameof(SelectedDetailHeader));
                OnPropertyChanged(nameof(SelectedLatestVersionSummary));
                NotifyCommands();
            }
        }
    }

    public string? SelectedPrintETag
    {
        get => _selectedPrintETag;
        private set
        {
            if (SetProperty(ref _selectedPrintETag, value))
            {
                NotifyCommands();
            }
        }
    }

    public PrintVersionRowViewModel? SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (SetProperty(ref _selectedVersion, value))
            {
                NotifyCommands();
                if (value is not null && SelectedPrintDetail is not null && !_disposed)
                {
                    _ = LoadThumbnailSafelyAsync(SelectedPrintDetail.Id, value.Id);
                }
                else
                {
                    ThumbnailImage = null;
                    ThumbnailStatusText = "";
                }
            }
        }
    }

    public BitmapSource? ThumbnailImage
    {
        get => _thumbnailImage;
        private set
        {
            if (SetProperty(ref _thumbnailImage, value))
            {
                OnPropertyChanged(nameof(HasThumbnailImage));
            }
        }
    }

    public bool HasThumbnailImage => ThumbnailImage is not null;

    public string ThumbnailStatusText
    {
        get => _thumbnailStatusText;
        private set => SetProperty(ref _thumbnailStatusText, value);
    }

    public bool IsLoadingThumbnail
    {
        get => _isLoadingThumbnail;
        private set
        {
            if (SetProperty(ref _isLoadingThumbnail, value))
            {
                NotifyCommands();
            }
        }
    }

    public string EditName
    {
        get => _editName;
        set
        {
            if (SetProperty(ref _editName, value))
            {
                ClearErrors(nameof(EditName));
            }
        }
    }

    public string EditDescription
    {
        get => _editDescription;
        set
        {
            if (SetProperty(ref _editDescription, value))
            {
                ClearErrors(nameof(EditDescription));
            }
        }
    }

    public bool EditActive
    {
        get => _editActive;
        set => SetProperty(ref _editActive, value);
    }

    public bool IsCreatePanelOpen
    {
        get => _isCreatePanelOpen;
        private set => SetProperty(ref _isCreatePanelOpen, value);
    }

    public string CreateName
    {
        get => _createName;
        set
        {
            if (SetProperty(ref _createName, value))
            {
                ClearErrors(nameof(CreateName));
            }
        }
    }

    public string CreateDescription
    {
        get => _createDescription;
        set
        {
            if (SetProperty(ref _createDescription, value))
            {
                ClearErrors(nameof(CreateDescription));
            }
        }
    }

    public string CreateSurchargeText
    {
        get => _createSurchargeText;
        set
        {
            if (SetProperty(ref _createSurchargeText, value))
            {
                ClearErrors(nameof(CreateSurchargeText));
            }
        }
    }

    public string CreateImageFileName
    {
        get => _createImageFileName;
        private set
        {
            if (SetProperty(ref _createImageFileName, value))
            {
                ClearErrors(nameof(CreateImageFileName));
            }
        }
    }

    public string NewVersionSurchargeText
    {
        get => _newVersionSurchargeText;
        set
        {
            if (SetProperty(ref _newVersionSurchargeText, value))
            {
                ClearErrors(nameof(NewVersionSurchargeText));
            }
        }
    }

    public string NewVersionImageFileName
    {
        get => _newVersionImageFileName;
        private set
        {
            if (SetProperty(ref _newVersionImageFileName, value))
            {
                ClearErrors(nameof(NewVersionImageFileName));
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
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }

    public string SuccessMessage
    {
        get => _successMessage;
        private set => SetProperty(ref _successMessage, value);
    }

    public bool ShowStaleBanner
    {
        get => _showStaleBanner;
        private set => SetProperty(ref _showStaleBanner, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(ShowEmptyState));
                NotifyCommands();
            }
        }
    }

    public bool IsDetailBusy
    {
        get => _isDetailBusy;
        private set
        {
            if (SetProperty(ref _isDetailBusy, value))
            {
                NotifyCommands();
            }
        }
    }

    public bool IsMutating
    {
        get => _isMutating;
        private set
        {
            if (SetProperty(ref _isMutating, value))
            {
                NotifyCommands();
            }
        }
    }

    public bool HasPreviousPage => _previousCursors.Count > 0;

    public bool HasNextPage => !string.IsNullOrEmpty(_nextCursor);

    public bool HasSelectedDetail => SelectedPrintDetail is not null;

    public bool ShowEmptyState => _hasLoadedOnce && !IsBusy && string.IsNullOrEmpty(ErrorMessage) && Prints.Count == 0;

    public string PageSummary => Prints.Count == 0
        ? "0 estampados en esta página"
        : $"Página {_pageNumber} · {Prints.Count} estampado(s)";

    public string SelectedDetailHeader => SelectedPrintDetail is { } print
        ? $"{print.Name} · v{print.LatestVersion.Number}"
        : "Selecciona un estampado";

    public string SelectedLatestVersionSummary => SelectedPrintDetail is { } print
        ? $"Versión vigente v{print.LatestVersion.Number} · Recargo {PrintRowViewModel.FormatMxn(print.LatestVersion.SurchargeCents, print.LatestVersion.Currency)} · {(print.Active ? "Activo" : "Inactivo")}"
        : "";

    public Task OnActivatedAsync() =>
        _hasLoadedOnce ? Task.CompletedTask : LoadPageAsync(null, resetHistory: true);

    public void OnSessionEnded()
    {
        _listRequestVersion++;
        _detailRequestVersion++;
        _thumbnailRequestVersion++;
        CancelInFlightOperations();
        if (!_disposed)
        {
            _sessionCts.Cancel();
            _sessionCts.Dispose();
            _sessionCts = new CancellationTokenSource();
        }

        _hasLoadedOnce = false;
        _previousCursors.Clear();
        _currentCursor = null;
        _nextCursor = null;
        _pageNumber = 1;
        Prints.Clear();
        _selectedPrint = null;
        OnPropertyChanged(nameof(SelectedPrint));
        ClearDetailState();
        CloseCreatePanel();
        ErrorMessage = "";
        SuccessMessage = "";
        ShowStaleBanner = false;
        IsBusy = false;
        IsDetailBusy = false;
        IsMutating = false;
        ClearErrors();
        NotifyPaginationChanged();
        NotifyCommands();
    }

    public async Task LoadPageAsync(string? cursor, bool resetHistory)
    {
        if (_disposed)
        {
            return;
        }

        var requestVersion = ++_listRequestVersion;
        var sessionToken = _sessionCts.Token;
        CancelCts(ref _listCts);
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
        _listCts = loadCts;

        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var page = await _service.ListPrintsAsync(SelectedPageSize, cursor, loadCts.Token);
            if (!IsCurrentListRequest(requestVersion, sessionToken))
            {
                return;
            }

            if (resetHistory)
            {
                _previousCursors.Clear();
                _pageNumber = 1;
            }
            _currentCursor = cursor;
            _nextCursor = page.NextCursor;
            ApplyPrintsPage(page.Items);
            _hasLoadedOnce = true;
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || sessionToken.IsCancellationRequested)
        {
            // Cancelled by newer page navigation, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentListRequest(requestVersion, sessionToken))
            {
                ErrorMessage = PersonalizationErrorMessages.For(error, PrintsOperation.List);
            }
        }
        finally
        {
            if (ReferenceEquals(_listCts, loadCts))
            {
                _listCts = null;
            }
            loadCts.Dispose();
            if (IsCurrentListRequest(requestVersion, sessionToken))
            {
                IsBusy = false;
                NotifyPaginationChanged();
            }
        }
    }

    private Task LoadNextPageAsync()
    {
        if (string.IsNullOrEmpty(_nextCursor))
        {
            return Task.CompletedTask;
        }
        _previousCursors.Push(_currentCursor);
        _pageNumber++;
        return LoadPageAsync(_nextCursor, resetHistory: false);
    }

    private Task LoadPreviousPageAsync()
    {
        if (_previousCursors.Count == 0)
        {
            return Task.CompletedTask;
        }
        var previous = _previousCursors.Pop();
        _pageNumber = Math.Max(1, _pageNumber - 1);
        return LoadPageAsync(previous, resetHistory: false);
    }

    private Task ReloadSelectedPrintAsync() =>
        SelectedPrint is { } row ? LoadPrintDetailAsync(row.Id) : Task.CompletedTask;

    public async Task LoadPrintDetailAsync(Guid printId)
    {
        if (_disposed)
        {
            return;
        }

        var requestVersion = ++_detailRequestVersion;
        var sessionToken = _sessionCts.Token;
        CancelCts(ref _detailCts);
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
        _detailCts = loadCts;

        IsDetailBusy = true;
        ErrorMessage = "";
        ShowStaleBanner = false;
        ClearErrors();
        try
        {
            var resource = await _service.GetPrintAsync(printId, loadCts.Token);
            var versionsPage = await _service.ListPrintVersionsAsync(
                printId,
                PersonalizationValidation.MaxPageLimit,
                null,
                loadCts.Token);

            if (!IsCurrentDetailRequest(requestVersion, sessionToken))
            {
                return;
            }

            ApplyDetail(resource.Value, resource.ETag, versionsPage.Items);
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || sessionToken.IsCancellationRequested)
        {
            // Cancelled by selection change, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentDetailRequest(requestVersion, sessionToken))
            {
                ErrorMessage = PersonalizationErrorMessages.For(error, PrintsOperation.ReadDetail);
            }
        }
        finally
        {
            if (ReferenceEquals(_detailCts, loadCts))
            {
                _detailCts = null;
            }
            loadCts.Dispose();
            if (IsCurrentDetailRequest(requestVersion, sessionToken))
            {
                IsDetailBusy = false;
            }
        }
    }

    private Task LoadSelectedThumbnailAsync() =>
        SelectedPrintDetail is { } print && SelectedVersion is { } version
            ? LoadThumbnailAsync(print.Id, version.Id)
            : Task.CompletedTask;

    public async Task LoadThumbnailAsync(Guid printId, Guid versionId)
    {
        if (_disposed)
        {
            return;
        }

        var requestVersion = ++_thumbnailRequestVersion;
        var sessionToken = _sessionCts.Token;
        CancelCts(ref _thumbnailCts);
        var loadCts = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
        _thumbnailCts = loadCts;

        IsLoadingThumbnail = true;
        ThumbnailImage = null;
        ThumbnailStatusText = "Cargando miniatura...";
        try
        {
            var bytes = await _service.TryDownloadThumbnailAsync(printId, versionId, loadCts.Token);
            if (!IsCurrentThumbnailRequest(requestVersion, sessionToken))
            {
                return;
            }

            if (bytes is null)
            {
                ThumbnailStatusText = "Miniatura en generación por el servidor. Usa «Recargar miniatura» en unos segundos.";
                return;
            }

            var decoded = BitmapImageDecoder.Decode(bytes);
            if (decoded is null)
            {
                ThumbnailStatusText = "No se pudo decodificar la miniatura recibida.";
                return;
            }

            ThumbnailImage = decoded;
            ThumbnailStatusText = "";
        }
        catch (OperationCanceledException) when (loadCts.IsCancellationRequested || sessionToken.IsCancellationRequested)
        {
            // Cancelled by version change, logout, or disposal.
        }
        catch (ApiException error)
        {
            if (IsCurrentThumbnailRequest(requestVersion, sessionToken))
            {
                ThumbnailStatusText = PersonalizationErrorMessages.For(error, PrintsOperation.LoadThumbnail);
            }
        }
        finally
        {
            if (ReferenceEquals(_thumbnailCts, loadCts))
            {
                _thumbnailCts = null;
            }
            loadCts.Dispose();
            if (IsCurrentThumbnailRequest(requestVersion, sessionToken))
            {
                IsLoadingThumbnail = false;
            }
        }
    }

    private void OpenCreatePanel()
    {
        ClearErrors();
        ErrorMessage = "";
        SuccessMessage = "";
        IsCreatePanelOpen = true;
    }

    private void CloseCreatePanel()
    {
        IsCreatePanelOpen = false;
        CreateName = "";
        CreateDescription = "";
        CreateSurchargeText = "0.00";
        CreateImageFileName = "";
        _createImageBytes = null;
        ClearErrors();
    }

    private void PickCreateImage()
    {
        ErrorMessage = "";
        ClearErrors(nameof(CreateImageFileName));
        try
        {
            var selection = _interactions.PickImageFile();
            if (selection is null)
            {
                return;
            }
            var validated = PersonalizationValidation.ValidateImageUpload(selection.FileName, selection.Content);
            _createImageBytes = validated.Content;
            CreateImageFileName = validated.FileName;
        }
        catch (ArgumentException error)
        {
            SetError(nameof(CreateImageFileName), error.Message);
        }
    }

    private void PickNewVersionImage()
    {
        ErrorMessage = "";
        ClearErrors(nameof(NewVersionImageFileName));
        try
        {
            var selection = _interactions.PickImageFile();
            if (selection is null)
            {
                return;
            }
            var validated = PersonalizationValidation.ValidateImageUpload(selection.FileName, selection.Content);
            _newVersionImageBytes = validated.Content;
            NewVersionImageFileName = validated.FileName;
        }
        catch (ArgumentException error)
        {
            SetError(nameof(NewVersionImageFileName), error.Message);
        }
    }

    private async Task CreatePrintAsync()
    {
        if (_disposed)
        {
            return;
        }

        ClearErrors();
        ErrorMessage = "";
        SuccessMessage = "";
        if (!ValidateCreateInputs(out var validName, out var validDescription, out var surchargeCents))
        {
            return;
        }

        await ExecuteMutationAsync(
            PrintsOperation.CreatePrint,
            CreateFieldMap,
            async token =>
            {
                var created = await _service.CreatePrintAsync(
                    validName,
                    validDescription,
                    surchargeCents,
                    CreateImageFileName,
                    _createImageBytes!,
                    token);
                CloseCreatePanel();
                SuccessMessage = $"Estampado «{created.Value.Name}» creado correctamente (v{created.Value.LatestVersion.Number}).";
                await LoadPageAsync(null, resetHistory: true);
                SelectPrintById(created.Value.Id);
            });
    }

    private async Task SavePrintAsync()
    {
        if (_disposed || SelectedPrintDetail is null || string.IsNullOrWhiteSpace(SelectedPrintETag))
        {
            return;
        }

        ClearErrors();
        ErrorMessage = "";
        SuccessMessage = "";
        if (!ValidateEditInputs(out var validName, out var validDescription))
        {
            return;
        }

        var printId = SelectedPrintDetail.Id;
        var etag = SelectedPrintETag;
        var active = EditActive;

        await ExecuteMutationAsync(
            PrintsOperation.UpdatePrint,
            EditFieldMap,
            async token =>
            {
                var updated = await _service.UpdatePrintAsync(
                    printId,
                    etag,
                    name: validName,
                    hasDescription: true,
                    description: validDescription,
                    active: active,
                    cancellationToken: token);

                SelectedPrintETag = updated.ETag;
                SelectedPrintDetail = updated.Value;
                EditName = updated.Value.Name;
                EditDescription = updated.Value.Description ?? "";
                EditActive = updated.Value.Active;
                UpdateRowInList(updated.Value);
                SuccessMessage = "Cambios del estampado guardados correctamente.";
            });
    }

    private async Task PublishVersionAsync()
    {
        if (_disposed || SelectedPrintDetail is null)
        {
            return;
        }

        ClearErrors();
        ErrorMessage = "";
        SuccessMessage = "";
        if (!ValidateNewVersionInputs(out var surchargeCents))
        {
            return;
        }

        var printId = SelectedPrintDetail.Id;
        var expectedVersion = SelectedPrintDetail.LatestVersion.Number;

        await ExecuteMutationAsync(
            PrintsOperation.CreateVersion,
            VersionFieldMap,
            async token =>
            {
                var createdVersion = await _service.CreatePrintVersionAsync(
                    printId,
                    expectedVersion,
                    surchargeCents,
                    NewVersionImageFileName,
                    _newVersionImageBytes!,
                    token);
                NewVersionImageFileName = "";
                _newVersionImageBytes = null;
                SuccessMessage = $"Nueva versión v{createdVersion.Number} publicada correctamente.";
                await LoadPrintDetailAsync(printId);
                if (SelectedPrintDetail is not null)
                {
                    UpdateRowInList(SelectedPrintDetail);
                }
            });
    }

    private async Task ExecuteMutationAsync(
        PrintsOperation operation,
        IReadOnlyDictionary<string, string> fieldMap,
        Func<CancellationToken, Task> action)
    {
        var sessionToken = _sessionCts.Token;
        IsMutating = true;
        ShowStaleBanner = false;
        try
        {
            await action(sessionToken);
        }
        catch (OperationCanceledException) when (_disposed || sessionToken.IsCancellationRequested)
        {
            // Cancelled by logout or disposal.
        }
        catch (ApiException error)
        {
            if (!_disposed && !sessionToken.IsCancellationRequested)
            {
                HandleMutationApiError(error, operation, fieldMap);
            }
        }
        catch (ArgumentException error)
        {
            if (!_disposed && !sessionToken.IsCancellationRequested)
            {
                ErrorMessage = error.Message;
            }
        }
        finally
        {
            if (!_disposed && !sessionToken.IsCancellationRequested)
            {
                IsMutating = false;
            }
        }
    }

    private void HandleMutationApiError(
        ApiException error,
        PrintsOperation operation,
        IReadOnlyDictionary<string, string> fieldMap)
    {
        if (error.Status is 412 or 428
            || error.Code is "PRINT_PRECONDITION_FAILED" or "PRINT_PRECONDITION_REQUIRED"
                or "INVALID_PRINT_PRECONDITION" or "PRINT_VERSION_CONFLICT")
        {
            ShowStaleBanner = true;
        }

        if (error.ValidationErrors.Count > 0)
        {
            ApplyServerValidationErrors(
                error.ValidationErrors,
                fieldMap,
                (field, _) => PersonalizationErrorMessages.FormatFieldError(field));
        }

        ErrorMessage = PersonalizationErrorMessages.For(error, operation);
    }

    private bool ValidateCreateInputs(out string validName, out string? validDescription, out long surchargeCents)
    {
        validName = "";
        validDescription = null;
        surchargeCents = 0;
        var ok = true;

        try
        {
            validName = PersonalizationValidation.ValidateName(CreateName);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(CreateName), error.Message);
            ok = false;
        }

        try
        {
            validDescription = PersonalizationValidation.NormalizeDescription(CreateDescription);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(CreateDescription), error.Message);
            ok = false;
        }

        if (!PersonalizationValidation.TryParseSurchargeCents(CreateSurchargeText, out surchargeCents, out var priceError))
        {
            SetError(nameof(CreateSurchargeText), priceError);
            ok = false;
        }

        if (_createImageBytes is null || _createImageBytes.Length == 0)
        {
            SetError(nameof(CreateImageFileName), "Selecciona una imagen PNG o JPEG para el estampado.");
            ok = false;
        }

        return ok;
    }

    private bool ValidateEditInputs(out string validName, out string? validDescription)
    {
        validName = "";
        validDescription = null;
        var ok = true;

        try
        {
            validName = PersonalizationValidation.ValidateName(EditName);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(EditName), error.Message);
            ok = false;
        }

        try
        {
            validDescription = PersonalizationValidation.NormalizeDescription(EditDescription);
        }
        catch (ArgumentException error)
        {
            SetError(nameof(EditDescription), error.Message);
            ok = false;
        }

        return ok;
    }

    private bool ValidateNewVersionInputs(out long surchargeCents)
    {
        surchargeCents = 0;
        var ok = true;

        if (!PersonalizationValidation.TryParseSurchargeCents(
            NewVersionSurchargeText,
            out surchargeCents,
            out var priceError))
        {
            SetError(nameof(NewVersionSurchargeText), priceError);
            ok = false;
        }

        if (_newVersionImageBytes is null || _newVersionImageBytes.Length == 0)
        {
            SetError(nameof(NewVersionImageFileName), "Selecciona la imagen PNG o JPEG de la nueva versión.");
            ok = false;
        }

        return ok;
    }

    private void ApplyPrintsPage(IReadOnlyList<AdminPrint> items)
    {
        var previousSelectedId = SelectedPrint?.Id;
        Prints.Clear();
        foreach (var item in items)
        {
            Prints.Add(new PrintRowViewModel(item));
        }

        var nextSelection = previousSelectedId is { } id
            ? Prints.FirstOrDefault(row => row.Id == id) ?? Prints.FirstOrDefault()
            : Prints.FirstOrDefault();

        SelectedPrint = nextSelection;
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(PageSummary));
    }

    private void ApplyDetail(AdminPrint detail, string etag, IReadOnlyList<PrintVersion> versions)
    {
        SelectedPrintETag = etag;
        SelectedPrintDetail = detail;
        EditName = detail.Name;
        EditDescription = detail.Description ?? "";
        EditActive = detail.Active;
        NewVersionSurchargeText = PrintRowViewModel.FormatInputPesos(detail.LatestVersion.SurchargeCents);

        Versions.Clear();
        foreach (var version in versions.OrderByDescending(item => item.Number))
        {
            Versions.Add(new PrintVersionRowViewModel(version, version.Id == detail.LatestVersion.Id));
        }
        if (Versions.Count == 0)
        {
            Versions.Add(new PrintVersionRowViewModel(detail.LatestVersion, isCurrent: true));
        }

        SelectedVersion = Versions.FirstOrDefault(row => row.Id == detail.LatestVersion.Id) ?? Versions[0];
    }

    private void UpdateRowInList(AdminPrint updated)
    {
        for (var index = 0; index < Prints.Count; index++)
        {
            if (Prints[index].Id == updated.Id)
            {
                var updatedRow = new PrintRowViewModel(updated);
                var wasSelected = SelectedPrint?.Id == updated.Id;
                Prints[index] = updatedRow;
                if (wasSelected)
                {
                    _selectedPrint = updatedRow;
                    OnPropertyChanged(nameof(SelectedPrint));
                }
                return;
            }
        }
    }

    private void SelectPrintById(Guid printId)
    {
        var match = Prints.FirstOrDefault(row => row.Id == printId);
        if (match is not null)
        {
            SelectedPrint = match;
        }
    }

    private void ClearDetailState()
    {
        CancelCts(ref _detailCts);
        CancelCts(ref _thumbnailCts);
        SelectedPrintETag = null;
        SelectedPrintDetail = null;
        Versions.Clear();
        _selectedVersion = null;
        OnPropertyChanged(nameof(SelectedVersion));
        ThumbnailImage = null;
        ThumbnailStatusText = "";
        EditName = "";
        EditDescription = "";
        EditActive = false;
        NewVersionSurchargeText = "0.00";
        NewVersionImageFileName = "";
        _newVersionImageBytes = null;
    }

    private async Task LoadPageSafelyAsync(string? cursor, bool resetHistory)
    {
        try
        {
            await LoadPageAsync(cursor, resetHistory);
        }
        catch (Exception error)
        {
            HandleError(error);
        }
    }

    private async Task LoadPrintDetailSafelyAsync(Guid printId)
    {
        try
        {
            await LoadPrintDetailAsync(printId);
        }
        catch (Exception error)
        {
            HandleError(error);
        }
    }

    private async Task LoadThumbnailSafelyAsync(Guid printId, Guid versionId)
    {
        try
        {
            await LoadThumbnailAsync(printId, versionId);
        }
        catch (Exception error)
        {
            HandleError(error);
        }
    }

    private bool IsCurrentListRequest(long version, CancellationToken sessionToken) =>
        !_disposed && version == _listRequestVersion && !sessionToken.IsCancellationRequested;

    private bool IsCurrentDetailRequest(long version, CancellationToken sessionToken) =>
        !_disposed && version == _detailRequestVersion && !sessionToken.IsCancellationRequested;

    private bool IsCurrentThumbnailRequest(long version, CancellationToken sessionToken) =>
        !_disposed && version == _thumbnailRequestVersion && !sessionToken.IsCancellationRequested;

    private static void CancelCts(ref CancellationTokenSource? cts)
    {
        if (cts is not null)
        {
            cts.Cancel();
            cts = null;
        }
    }

    private void CancelInFlightOperations()
    {
        CancelCts(ref _listCts);
        CancelCts(ref _detailCts);
        CancelCts(ref _thumbnailCts);
    }

    private void NotifyPaginationChanged()
    {
        OnPropertyChanged(nameof(HasPreviousPage));
        OnPropertyChanged(nameof(HasNextPage));
        OnPropertyChanged(nameof(PageSummary));
        OnPropertyChanged(nameof(ShowEmptyState));
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        ReloadDetailCommand.NotifyCanExecuteChanged();
        ReloadThumbnailCommand.NotifyCanExecuteChanged();
        OpenCreateCommand.NotifyCanExecuteChanged();
        CancelCreateCommand.NotifyCanExecuteChanged();
        PickCreateImageCommand.NotifyCanExecuteChanged();
        CreatePrintCommand.NotifyCanExecuteChanged();
        SavePrintCommand.NotifyCanExecuteChanged();
        PickNewVersionImageCommand.NotifyCanExecuteChanged();
        PublishVersionCommand.NotifyCanExecuteChanged();
    }

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && (_disposed || _sessionCts.IsCancellationRequested))
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => PersonalizationErrorMessages.For(api),
            _ => "Ocurrió un error inesperado al administrar los estampados."
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _listRequestVersion++;
        _detailRequestVersion++;
        _thumbnailRequestVersion++;
        CancelInFlightOperations();
        _sessionCts.Cancel();
        _sessionCts.Dispose();
        Prints.Clear();
        Versions.Clear();
        _createImageBytes = null;
        _newVersionImageBytes = null;
        _selectedPrintETag = null;
        _selectedPrintDetail = null;
    }
}
