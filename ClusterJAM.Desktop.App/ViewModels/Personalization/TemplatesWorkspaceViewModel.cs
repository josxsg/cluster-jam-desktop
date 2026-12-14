using System.Collections.ObjectModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed record TemplateOptionItemViewModel(TemplateVersion Option)
{
    private static readonly CultureInfo MxCulture = CultureInfo.GetCultureInfo("es-MX");

    public Guid TemplateId => Option.Header.Id;

    public string PresetCode => Option.Header.PresetCode ?? "";

    public string DisplayName => Option.Header.PresetName
        ?? Option.Header.PresetCode
        ?? $"Plantilla {Option.Header.Id.ToString("N")[..8]}";

    public string ZoneCountSummary
    {
        get
        {
            var frontCount = Option.Zones.Count(zone => zone.Side == TemplateSide.Front);
            var backCount = Option.Zones.Count(zone => zone.Side == TemplateSide.Back);
            return $"Frente: {frontCount} zona(s) · Espalda: {backCount} zona(s)";
        }
    }

    public string CompactSurchargeSummary
    {
        get
        {
            var minCents = Option.Zones
                .SelectMany(zone => zone.Sizes)
                .Select(size => size.SurchargeCents)
                .DefaultIfEmpty(0)
                .Min();
            var maxCents = Option.Zones
                .SelectMany(zone => zone.Sizes)
                .Select(size => size.SurchargeCents)
                .DefaultIfEmpty(0)
                .Max();
            return minCents == maxCents
                ? $"Recargo por zona: {(minCents / 100m).ToString("C2", MxCulture)} MXN"
                : $"Recargos por zona: {(minCents / 100m).ToString("C2", MxCulture)} – "
                    + $"{(maxCents / 100m).ToString("C2", MxCulture)} MXN";
        }
    }
}

public sealed record TemplateZoneDisplay(
    Guid ZoneId,
    string Code,
    string SideLabel,
    string PositionText,
    string DimensionsText,
    string SurchargeText,
    string Geometry,
    string AllowedSizes);

public sealed class TemplatesWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private static readonly CultureInfo MxCulture = CultureInfo.GetCultureInfo("es-MX");

    private readonly PersonalizationTemplatesService _templates;
    private readonly CatalogService _catalog;
    private CancellationTokenSource _session = new();
    private CancellationTokenSource? _request;
    private CatalogProduct? _selectedProduct;
    private CatalogSizeRef? _selectedSize;
    private TemplateOptionItemViewModel? _selectedOption;
    private TemplateDimensions? _frontDimensions;
    private TemplateDimensions? _backDimensions;
    private IReadOnlyList<TemplateZone> _frontZones = [];
    private IReadOnlyList<TemplateZone> _backZones = [];
    private Guid? _productCursor;
    private bool _isBusy;
    private bool _active;
    private bool _disposed;
    private string _errorMessage = "";
    private string _successMessage = "";

    public TemplatesWorkspaceViewModel(PersonalizationTemplatesService templates, CatalogService catalog)
    {
        _templates = templates;
        _catalog = catalog;
        ReloadCatalogCommand = Command(LoadCatalogAsync);
        MoreProductsCommand = Command(LoadMoreProductsAsync, () => _productCursor.HasValue);
        SearchCommand = Command(LoadOptionsAsync, () => HasFilters);
    }

    public string SectionTitle => "Plantillas y zonas";

    public ObservableCollection<CatalogProduct> Products { get; } = [];

    public ObservableCollection<CatalogSizeRef> Sizes { get; } = [];

    public ObservableCollection<TemplateOptionItemViewModel> Options { get; } = [];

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

    public CatalogProduct? SelectedProduct
    {
        get => _selectedProduct;
        set
        {
            if (SetProperty(ref _selectedProduct, value))
            {
                ClearOptions();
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
                ClearOptions();
            }
        }
    }

    public TemplateOptionItemViewModel? SelectedOption
    {
        get => _selectedOption;
        set
        {
            if (SetProperty(ref _selectedOption, value))
            {
                ApplySelectedOption(value?.Option);
            }
        }
    }

    public TemplateVersion? Detail => SelectedOption?.Option;

    public TemplateDimensions? FrontDimensions
    {
        get => _frontDimensions;
        private set => SetProperty(ref _frontDimensions, value);
    }

    public TemplateDimensions? BackDimensions
    {
        get => _backDimensions;
        private set => SetProperty(ref _backDimensions, value);
    }

    public IReadOnlyList<TemplateZone> FrontZones
    {
        get => _frontZones;
        private set => SetProperty(ref _frontZones, value);
    }

    public IReadOnlyList<TemplateZone> BackZones
    {
        get => _backZones;
        private set => SetProperty(ref _backZones, value);
    }

    public bool HasOptions => Options.Count > 0;

    public bool HasSelectedOption => SelectedOption is not null;

    public string DetailSummary => SelectedOption is { } selected
        ? BuildDetailSummary(selected)
        : "Selecciona prenda y talla y pulsa Consultar para inspeccionar las cuatro opciones fijas.";

    public string PricingNote =>
        "Se cobra cada zona ocupada con el importe devuelto por el servidor. "
        + "Reducir el tamaño del estampado no reduce el recargo de la zona.";

    public string SchematicNote =>
        "Distribución esquemática generada desde las coordenadas y dimensiones del servidor "
        + "(escala uniforme; no representa un fotomontaje calibrado sobre la fotografía de la prenda).";

    public string EmptyMessage => Options.Count == 0
        ? "No hay opciones consultadas. Selecciona prenda y talla y pulsa Consultar."
        : "";

    public bool HasFilters => SelectedProduct is not null && SelectedSize is not null;

    public bool CanChangeFilters => !IsBusy;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanChangeFilters));
                NotifyCommands();
            }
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
        ClearOptions();
        Products.Clear();
        Sizes.Clear();
        _selectedProduct = null;
        _selectedSize = null;
        _productCursor = null;
        OnPropertyChanged(nameof(SelectedProduct));
        OnPropertyChanged(nameof(SelectedSize));
        OnPropertyChanged(nameof(HasFilters));
        NotifyCommands();
    }

    private AsyncRelayCommand Command(Func<Task> execute, Func<bool>? condition = null) =>
        new(execute, () => _active && !_disposed && !IsBusy && (condition?.Invoke() ?? true), ShowError);

    private Task LoadCatalogAsync()
    {
        ClearOptions();
        Products.Clear();
        Sizes.Clear();
        _selectedProduct = null;
        _selectedSize = null;
        _productCursor = null;
        OnPropertyChanged(nameof(SelectedProduct));
        OnPropertyChanged(nameof(SelectedSize));
        OnPropertyChanged(nameof(HasFilters));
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

    private Task LoadOptionsAsync()
    {
        var product = SelectedProduct!;
        var size = SelectedSize!;
        ClearOptionSelection();
        Options.Clear();
        NotifyOptionState();
        return RunAsync(async token =>
        {
            var options = await _templates.ListTemplateOptionsAsync(product.Id, size.Id, token);
            token.ThrowIfCancellationRequested();
            if (options.Any(item => item.Header.ProductId != product.Id || item.Header.SizeId != size.Id))
            {
                throw new ApiException("INVALID_RESPONSE", 200);
            }

            Options.Clear();
            foreach (var option in options)
            {
                Options.Add(new TemplateOptionItemViewModel(option));
            }
            NotifyOptionState();
            if (Options.Count > 0)
            {
                SelectedOption = Options[0];
                SuccessMessage =
                    $"Se consultaron {Options.Count} opciones fijas (solo lectura) para {product.Name} · talla {size.Code}.";
            }
        });
    }

    private void ApplySelectedOption(TemplateVersion? option)
    {
        Zones.Clear();
        if (option is null)
        {
            FrontDimensions = null;
            BackDimensions = null;
            FrontZones = [];
            BackZones = [];
        }
        else
        {
            FrontDimensions = option.Header.Front;
            BackDimensions = option.Header.Back;
            FrontZones = option.Zones.Where(zone => zone.Side == TemplateSide.Front).ToArray();
            BackZones = option.Zones.Where(zone => zone.Side == TemplateSide.Back).ToArray();
            foreach (var zone in option.Zones)
            {
                var position = $"X: {Mm(zone.XMm)} mm · Y: {Mm(zone.YMm)} mm";
                var dimensions = $"{Cm(zone.Dimensions)} ({Dimensions(zone.Dimensions)})";
                var surcharge = FormatSurcharge(zone);
                var allowedSizes = FormatAllowedSizes(zone);
                Zones.Add(new TemplateZoneDisplay(
                    zone.Id,
                    zone.Code,
                    zone.Side == TemplateSide.Front ? "Frente" : "Espalda",
                    position,
                    dimensions,
                    surcharge,
                    $"{position} · {dimensions}",
                    allowedSizes));
            }
        }
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HasSelectedOption));
        OnPropertyChanged(nameof(DetailSummary));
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

    private void ClearOptions()
    {
        CancelRequest();
        Options.Clear();
        ClearOptionSelection();
        ErrorMessage = "";
        SuccessMessage = "";
        OnPropertyChanged(nameof(HasFilters));
        NotifyOptionState();
        NotifyCommands();
    }

    private void ClearOptionSelection()
    {
        _selectedOption = null;
        OnPropertyChanged(nameof(SelectedOption));
        ApplySelectedOption(null);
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
            400 => "La consulta de opciones de plantilla no es válida. Revisa prenda y talla.",
            401 => "Tu sesión terminó. Vuelve a iniciar sesión.",
            403 => "No tienes permisos para consultar las opciones de plantilla.",
            404 => "La prenda o la talla seleccionada no existe o ya no está disponible.",
            405 => "Las plantillas son fijas de solo lectura; la edición manual fue retirada.",
            422 => "La prenda está retirada o no es compatible con la talla seleccionada.",
            429 => "El servicio está ocupado. Espera antes de volver a consultar.",
            >= 500 => "El servicio de personalización no está disponible temporalmente. Intenta más tarde.",
            _ => "No se pudo completar la consulta de plantillas. Revisa la conexión y vuelve a intentar."
        } : "Ocurrió un error al consultar las plantillas. Vuelve a intentarlo.";
    }

    private void NotifyOptionState()
    {
        OnPropertyChanged(nameof(HasOptions));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private void NotifyCommands()
    {
        ReloadCatalogCommand.NotifyCanExecuteChanged();
        MoreProductsCommand.NotifyCanExecuteChanged();
        SearchCommand.NotifyCanExecuteChanged();
    }

    private static string BuildDetailSummary(TemplateOptionItemViewModel selected)
    {
        var header = selected.Option.Header;
        var revisionText = header.PresetRevision is { } rev ? $" · Revisión {rev}" : "";
        var codeText = string.IsNullOrWhiteSpace(header.PresetCode) ? "" : $" ({header.PresetCode})";
        return $"{selected.DisplayName}{codeText}{revisionText} · Solo lectura\n"
            + $"Template ID: {header.Id:D}\n"
            + $"Plano lógico · Frente: {Cm(header.Front)} ({Dimensions(header.Front)}) · "
            + $"Espalda: {Cm(header.Back)} ({Dimensions(header.Back)})";
    }

    private static string FormatSurcharge(TemplateZone zone)
    {
        if (zone.Sizes.Count == 1)
        {
            return $"{(zone.Sizes[0].SurchargeCents / 100m).ToString("C2", MxCulture)} {zone.Sizes[0].Currency}";
        }
        return string.Join(" · ", zone.Sizes.Select(item =>
            $"{SizeLabel(item.Label)}: {(item.SurchargeCents / 100m).ToString("C2", MxCulture)} {item.Currency}"));
    }

    private static string FormatAllowedSizes(TemplateZone zone)
    {
        if (zone.Sizes.Count == 1)
        {
            var max = zone.Sizes[0];
            return $"Capacidad máxima: {Cm(max.Dimensions)} ({Dimensions(max.Dimensions)}) · "
                + $"Recargo por zona ocupada: {(max.SurchargeCents / 100m).ToString("C2", MxCulture)} {max.Currency}";
        }
        return string.Join("\n", zone.Sizes.Select(item =>
            $"{SizeLabel(item.Label)}: {Dimensions(item.Dimensions)} · "
            + $"{(item.SurchargeCents / 100m).ToString("C2", MxCulture)} {item.Currency}"));
    }

    private static string Mm(decimal value) => value.ToString("0.###", MxCulture);

    private static string Cm(TemplateDimensions value) =>
        $"{(value.WidthMm / 10m).ToString("0.###", MxCulture)} × {(value.HeightMm / 10m).ToString("0.###", MxCulture)} cm";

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
