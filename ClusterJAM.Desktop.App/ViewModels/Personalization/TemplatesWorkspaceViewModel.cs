using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed record TemplateZoneDisplay(string Code, string SideLabel, string Geometry, string AllowedSizes);

public sealed class TemplatesWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly PersonalizationTemplatesService _templates;
    private readonly CatalogService _catalog;
    private readonly List<string?> _cursors = [null];
    private CancellationTokenSource _session = new();
    private CancellationTokenSource? _request;
    private CatalogProduct? _selectedProduct;
    private CatalogSizeRef? _selectedSize;
    private TemplateHeader? _selectedTemplate;
    private TemplateVersion? _detail;
    private TemplateEditorViewModel? _editor;
    private Guid? _productCursor;
    private string? _nextCursor;
    private int _pageIndex;
    private bool _isBusy;
    private bool _active;
    private bool _disposed;
    private bool _requiresReload;
    private string _errorMessage = "";
    private string _successMessage = "";

    public TemplatesWorkspaceViewModel(PersonalizationTemplatesService templates, CatalogService catalog)
    {
        _templates = templates;
        _catalog = catalog;
        ReloadCatalogCommand = Command(LoadCatalogAsync);
        MoreProductsCommand = Command(LoadMoreProductsAsync, () => _productCursor.HasValue);
        SearchCommand = Command(() => LoadPageAsync(null, 0), () => HasFilters);
        NextPageCommand = Command(() => LoadPageAsync(_nextCursor, _pageIndex + 1), () => _nextCursor is not null);
        PreviousPageCommand = Command(() => LoadPageAsync(_cursors[_pageIndex - 1], _pageIndex - 1),
            () => _pageIndex > 0);
        ReadDetailCommand = Command(ReadDetailAsync, () => SelectedTemplate is not null);
        ToggleActiveCommand = Command(ToggleActiveAsync, () => Detail is not null && !_requiresReload);
        OpenEditorCommand = Command(OpenEditorAsync, () => HasFilters);
        CloseEditorCommand = new AsyncRelayCommand(CloseEditorAsync,
            () => _active && !_disposed && Editor is { IsBusy: false }, ShowError);
    }

    public string SectionTitle => "Plantillas y zonas";
    public ObservableCollection<CatalogProduct> Products { get; } = [];
    public ObservableCollection<CatalogSizeRef> Sizes { get; } = [];
    public ObservableCollection<TemplateHeader> Templates { get; } = [];
    public ObservableCollection<TemplateZoneDisplay> Zones { get; } = [];
    public AsyncRelayCommand ReloadCatalogCommand
    {
        get;
    }
    public AsyncRelayCommand MoreProductsCommand
    {
        get;
    }
    public AsyncRelayCommand SearchCommand
    {
        get;
    }
    public AsyncRelayCommand NextPageCommand
    {
        get;
    }
    public AsyncRelayCommand PreviousPageCommand
    {
        get;
    }
    public AsyncRelayCommand ReadDetailCommand
    {
        get;
    }
    public AsyncRelayCommand ToggleActiveCommand
    {
        get;
    }
    public AsyncRelayCommand OpenEditorCommand
    {
        get;
    }
    public AsyncRelayCommand CloseEditorCommand
    {
        get;
    }

    public TemplateEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (_editor is { } previous)
            {
                previous.PropertyChanged -= OnEditorChanged;
                previous.Dispose();
            }
            _editor = value;
            if (value is not null)
            {
                value.PropertyChanged += OnEditorChanged;
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBrowsing));
            OnPropertyChanged(nameof(CanChangeFilters));
            OnPropertyChanged(nameof(EmptyMessage));
            OnPropertyChanged(nameof(CloseEditorLabel));
            NotifyCommands();
        }
    }

    public bool IsBrowsing => Editor is null;
    public string OpenEditorLabel => Detail is null ? "Nueva versión en blanco" : "Nueva versión copiando el detalle";
    public string CloseEditorLabel => Editor?.SavedVersion is not null
        ? "Volver al historial" : "Descartar borrador y volver al historial";

    public CatalogProduct? SelectedProduct
    {
        get => _selectedProduct;
        set
        {
            if (SetProperty(ref _selectedProduct, value))
            {
                ClearSeries();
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
                ClearSeries();
            }
        }
    }

    public TemplateHeader? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (SetProperty(ref _selectedTemplate, value))
            {
                CancelRequest();
                ClearDetail();
                Editor = null;
                ErrorMessage = "";
                SuccessMessage = "";
                NotifyCommands();
            }
        }
    }

    public TemplateVersion? Detail
    {
        get => _detail;
        private set
        {
            SetProperty(ref _detail, value);
            OnPropertyChanged(nameof(DetailSummary));
            OnPropertyChanged(nameof(ActivationLabel));
            OnPropertyChanged(nameof(OpenEditorLabel));
        }
    }

    public string DetailSummary => Detail is { } item
        ? $"Versión {item.Header.Number} · {(item.Header.Active ? "Activa" : "Inactiva")}\n"
            + $"Frente: {Dimensions(item.Header.Front)} · Espalda: {Dimensions(item.Header.Back)}"
        : "Selecciona una versión y pulsa Ver zonas para consultar sus medidas.";

    public string ActivationLabel => Detail?.Header.Active == true ? "Desactivar versión" : "Activar versión";
    public string PageLabel => $"Página {_pageIndex + 1} · {Templates.Count} versiones";
    public string EmptyMessage => Templates.Count == 0 && IsBrowsing
        ? "No hay versiones cargadas. Selecciona prenda y talla y pulsa Consultar."
        : "";
    public bool HasFilters => SelectedProduct is not null && SelectedSize is not null;
    public bool CanChangeFilters => !IsBusy && IsBrowsing;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value);
            OnPropertyChanged(nameof(CanChangeFilters));
            NotifyCommands();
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

    public Task OnActivatedAsync()
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }
        _active = true;
        if (_session.IsCancellationRequested)
        {
            _session.Dispose();
            _session = new CancellationTokenSource();
        }
        NotifyCommands();
        return Products.Count == 0 ? LoadCatalogAsync() : Task.CompletedTask;
    }

    public void OnSessionEnded()
    {
        _active = false;
        _session.Cancel();
        ClearSeries();
        Products.Clear();
        Sizes.Clear();
        _selectedProduct = null;
        _selectedSize = null;
        _productCursor = null;
        OnPropertyChanged(nameof(SelectedProduct));
        OnPropertyChanged(nameof(SelectedSize));
        NotifyCommands();
    }

    private AsyncRelayCommand Command(Func<Task> execute, Func<bool>? condition = null) =>
        new(execute, () => _active && !_disposed && !IsBusy && IsBrowsing && (condition?.Invoke() ?? true), ShowError);

    private Task OpenEditorAsync()
    {
        var product = SelectedProduct!;
        var size = SelectedSize!;
        var source = Detail;
        return RunAsync(async token =>
        {
            var latest = await _templates.FindLatestNumberAsync(product.Id, size.Id, token);
            token.ThrowIfCancellationRequested();
            if (latest == int.MaxValue)
            {
                throw new ApiException("TEMPLATE_VERSION_LIMIT", 409);
            }
            Editor = new TemplateEditorViewModel(_templates, product.Id, size.Id,
                $"{product.Name} · talla {size.Code}", latest, source);
        });
    }

    private async Task CloseEditorAsync()
    {
        var editor = Editor!;
        var saved = editor.SavedVersion;
        var reconcile = editor.RequiresReconciliation;
        var sessionToken = _session.Token;
        Editor = null;
        if (saved is not null || reconcile)
        {
            await LoadPageAsync(null, 0);
            if (!_disposed && !sessionToken.IsCancellationRequested)
            {
                SuccessMessage = saved is not null
                    ? $"Versión {saved.Header.Number} creada inactiva. "
                        + "Consulta el historial para revisarla y activarla."
                    : "Revisa todas las páginas del historial antes de intentar crear otra versión.";
            }
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        OnPropertyChanged(nameof(CloseEditorLabel));
        CloseEditorCommand.NotifyCanExecuteChanged();
    }

    private Task LoadCatalogAsync()
    {
        ClearSeries();
        Products.Clear();
        Sizes.Clear();
        _selectedProduct = null;
        _selectedSize = null;
        _productCursor = null;
        OnPropertyChanged(nameof(SelectedProduct));
        OnPropertyChanged(nameof(SelectedSize));
        return RunAsync(async token =>
        {
            var references = await _catalog.GetReferencesAsync(forceRefresh: true, cancellationToken: token);
            token.ThrowIfCancellationRequested();
            var products = await _catalog.ListProductsAsync(cancellationToken: token);
            token.ThrowIfCancellationRequested();
            foreach (var size in references.Sizes.OrderBy(item => item.Order))
            {
                Sizes.Add(size);
            }
            foreach (var product in products.Items)
            {
                Products.Add(product);
            }
            _productCursor = products.NextCursor;
        });
    }

    private Task LoadMoreProductsAsync() => RunAsync(async token =>
    {
        var page = await _catalog.ListProductsAsync(after: _productCursor, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        foreach (var product in page.Items.Where(item => Products.All(existing => existing.Id != item.Id)))
        {
            Products.Add(product);
        }
        _productCursor = page.NextCursor;
    });

    private Task LoadPageAsync(string? cursor, int index)
    {
        var product = SelectedProduct!;
        var size = SelectedSize!;
        ClearDetail();
        return RunAsync(async token =>
        {
            var page = await _templates.ListTemplatesAsync(product.Id, size.Id, cursor: cursor,
                cancellationToken: token);
            token.ThrowIfCancellationRequested();
            _selectedTemplate = null;
            OnPropertyChanged(nameof(SelectedTemplate));
            Templates.Clear();
            foreach (var template in page.Items)
            {
                Templates.Add(template);
            }
            _pageIndex = index;
            if (index == 0)
            {
                _cursors.Clear();
                _cursors.Add(null);
            }
            else if (_cursors.Count <= index)
            {
                _cursors.Add(cursor);
            }
            _nextCursor = page.NextCursor;
            NotifyPage();
            if (Templates.Count == 0)
            {
                SuccessMessage = "No hay versiones para esta prenda y talla en la página consultada.";
            }
        });
    }

    private Task ReadDetailAsync()
    {
        var selected = SelectedTemplate!;
        ClearDetail();
        return RunAsync(async token =>
        {
            var detail = await _templates.GetTemplateAsync(selected.Id, token);
            token.ThrowIfCancellationRequested();
            ApplyDetail(detail, selected);
        });
    }

    private Task ToggleActiveAsync()
    {
        var selected = Detail!.Header;
        _requiresReload = true;
        return RunAsync(async token =>
        {
            var result = await _templates.SetTemplateActiveAsync(selected.Id, !selected.Active, token);
            token.ThrowIfCancellationRequested();
            ApplyDetail(result, selected);
            SuccessMessage = result.Header.Active ? "La versión quedó activa." : "La versión quedó inactiva.";
        });
    }

    private void ApplyDetail(TemplateVersion detail, TemplateHeader expected)
    {
        if (detail.Header.Id != expected.Id || detail.Header.ProductId != expected.ProductId
            || detail.Header.SizeId != expected.SizeId)
        {
            throw new ApiException("INVALID_RESPONSE", 200);
        }
        Detail = detail;
        _requiresReload = false;
        Zones.Clear();
        foreach (var zone in detail.Zones)
        {
            var sizes = string.Join("\n", zone.Sizes.Select(item =>
                $"{SizeLabel(item.Label)}: {Dimensions(item.Dimensions)} · "
                + $"{(item.SurchargeCents / 100m).ToString("C2", CultureInfo.GetCultureInfo("es-MX"))} MXN"));
            Zones.Add(new TemplateZoneDisplay(zone.Code, zone.Side == TemplateSide.Front ? "Frente" : "Espalda",
                $"X: {Mm(zone.XMm)} mm · Y: {Mm(zone.YMm)} mm · {Dimensions(zone.Dimensions)}", sizes));
        }
        var position = Templates.ToList().FindIndex(item => item.Id == expected.Id);
        if (position >= 0)
        {
            _selectedTemplate = null;
            OnPropertyChanged(nameof(SelectedTemplate));
            Templates[position] = detail.Header;
        }
        _selectedTemplate = detail.Header;
        OnPropertyChanged(nameof(SelectedTemplate));
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (!_active || _disposed)
        {
            return;
        }
        CancelRequest();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_session.Token);
        _request = request;
        IsBusy = true;
        ErrorMessage = "";
        SuccessMessage = "";
        try
        {
            await action(request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // Selection changes and logout invalidate all late responses, even if transport ignores cancellation.
        }
        catch (Exception error)
        {
            if (!request.IsCancellationRequested)
            {
                ShowError(error);
            }
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                IsBusy = false;
            }
            request.Dispose();
        }
    }

    private void ClearSeries()
    {
        Editor = null;
        CancelRequest();
        Templates.Clear();
        _selectedTemplate = null;
        OnPropertyChanged(nameof(SelectedTemplate));
        _cursors.Clear();
        _cursors.Add(null);
        _pageIndex = 0;
        _nextCursor = null;
        ClearDetail();
        ErrorMessage = "";
        SuccessMessage = "";
        NotifyPage();
        NotifyCommands();
    }

    private void ClearDetail()
    {
        Detail = null;
        Zones.Clear();
        _requiresReload = false;
    }

    private void CancelRequest()
    {
        _request?.Cancel();
        _request = null;
        IsBusy = false;
    }

    private void ShowError(Exception error)
    {
        ErrorMessage = error is ApiException api ? api.Status switch
        {
            400 => "La consulta de plantillas no es válida. Vuelve a consultar desde la primera página.",
            401 => "Tu sesión terminó. Vuelve a iniciar sesión.",
            403 => "No tienes permisos de administrador para gestionar plantillas.",
            404 => "La plantilla o la asociación de prenda y talla ya no está disponible.",
            409 => "La plantilla cambió o alcanzó un límite. Recarga el detalle antes de continuar.",
            422 => "La prenda y talla no son compatibles o los datos de la plantilla no son válidos.",
            429 => "El servicio está ocupado. Espera antes de volver a consultar.",
            >= 500 => "El servicio de plantillas no está disponible temporalmente. Intenta más tarde.",
            _ => "No se pudo completar la operación. Revisa la conexión y vuelve a consultar."
        } : "Ocurrió un error al consultar plantillas. Vuelve a intentarlo.";
        if (_requiresReload)
        {
            ErrorMessage += " No se confirmó el resultado: pulsa Ver zonas antes de volver a cambiar la activación.";
        }
    }

    private void NotifyPage()
    {
        OnPropertyChanged(nameof(PageLabel));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private void NotifyCommands()
    {
        ReloadCatalogCommand.NotifyCanExecuteChanged();
        MoreProductsCommand.NotifyCanExecuteChanged();
        SearchCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        PreviousPageCommand.NotifyCanExecuteChanged();
        ReadDetailCommand.NotifyCanExecuteChanged();
        ToggleActiveCommand.NotifyCanExecuteChanged();
        OpenEditorCommand.NotifyCanExecuteChanged();
        CloseEditorCommand.NotifyCanExecuteChanged();
    }

    private static string Mm(decimal value) => value.ToString("0.###", CultureInfo.GetCultureInfo("es-MX"));

    private static string Dimensions(TemplateDimensions value) => $"{Mm(value.WidthMm)} × {Mm(value.HeightMm)} mm";

    private static string SizeLabel(TemplateSizeLabel label) => label switch
    {
        TemplateSizeLabel.Small => "Pequeño",
        TemplateSizeLabel.Medium => "Mediano",
        _ => "Grande"
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        OnSessionEnded();
        _session.Dispose();
    }
}
