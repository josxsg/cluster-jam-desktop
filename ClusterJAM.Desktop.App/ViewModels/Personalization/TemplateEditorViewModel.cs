using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed class TemplateEditorViewModel : ObservableObject, IDisposable
{
    private enum FailureState
    {
        None, Conflict, Uncertain
    }
    private readonly PersonalizationTemplatesService _service;
    private readonly Guid _productId;
    private readonly int _sizeId;
    private readonly CancellationTokenSource _lifetime = new();
    private TemplateZoneEditor? _selectedZone;
    private int _expectedVersion;
    private bool _busy;
    private bool _disposed;
    private FailureState _failure;
    private string _errorMessage = "";
    private TemplateVersion? _savedVersion;

    public TemplateEditorViewModel(PersonalizationTemplatesService service, Guid productId, int sizeId,
        string seriesLabel, int expectedVersion, TemplateVersion? source = null)
    {
        _service = service;
        _productId = productId;
        _sizeId = sizeId;
        SeriesLabel = seriesLabel;
        SourceLabel = source is null ? "Borrador en blanco."
            : $"Copia de la versión {source.Header.Number}; la versión original se conserva.";
        _expectedVersion = expectedVersion;
        Front = new TemplateDimensionsEditor(source?.Header.Front);
        Back = new TemplateDimensionsEditor(source?.Header.Back);
        foreach (var zone in source?.Zones ?? [])
        {
            Zones.Add(new TemplateZoneEditor(() => CanEdit, zone.Code, zone));
        }
        if (Zones.Count == 0)
        {
            Zones.Add(new TemplateZoneEditor(() => CanEdit, "zona-1"));
        }
        _selectedZone = Zones[0];
        AddZoneCommand = new RelayCommand(_ => AddZone(), () => CanEdit && Zones.Count < 20);
        RemoveZoneCommand = new RelayCommand(_ => RemoveZone(),
            () => CanEdit && Zones.Count > 1 && SelectedZone is not null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanSave, error => ShowFailure(error, true));
        RefreshExpectedCommand = new AsyncRelayCommand(RefreshExpectedAsync,
            () => !_disposed && !IsBusy && _failure == FailureState.Conflict && SavedVersion is null,
            error => ShowFailure(error, false));
    }

    public string SeriesLabel
    {
        get; private set;
    }
    public string SourceLabel
    {
        get; private set;
    }
    public int ExpectedVersion => _expectedVersion;
    public string VersionSummary => $"Última versión confirmada: {ExpectedVersion}. "
        + $"Se creará la versión {(long)ExpectedVersion + 1}, inactiva.";
    public TemplateDimensionsEditor Front
    {
        get;
    }
    public TemplateDimensionsEditor Back
    {
        get;
    }
    public ObservableCollection<TemplateZoneEditor> Zones { get; } = [];
    public RelayCommand AddZoneCommand
    {
        get;
    }
    public RelayCommand RemoveZoneCommand
    {
        get;
    }
    public AsyncRelayCommand SaveCommand
    {
        get;
    }
    public AsyncRelayCommand RefreshExpectedCommand
    {
        get;
    }
    public bool CanEdit => !_disposed && !IsBusy && SavedVersion is null && _failure != FailureState.Uncertain;
    public bool CanSave => CanEdit && _failure == FailureState.None && ExpectedVersion < int.MaxValue;
    public bool RequiresReconciliation => _failure == FailureState.Uncertain;

    public TemplateZoneEditor? SelectedZone
    {
        get => _selectedZone;
        set
        {
            SetProperty(ref _selectedZone, value);
            NotifyCommands();
        }
    }

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            SetProperty(ref _busy, value);
            NotifyCommands();
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public TemplateVersion? SavedVersion
    {
        get => _savedVersion;
        private set
        {
            SetProperty(ref _savedVersion, value);
            OnPropertyChanged(nameof(SuccessMessage));
            NotifyCommands();
        }
    }

    public string SuccessMessage => SavedVersion is { } saved
        ? $"Versión {saved.Header.Number} creada inactiva. Vuelve al historial para consultarla y activarla."
        : "";

    private void AddZone()
    {
        if (!AddZoneCommand.CanExecute(null))
        {
            return;
        }
        var number = 1;
        while (Zones.Any(zone => zone.Side == TemplateSide.Front && zone.Code == $"zona-{number}"))
        {
            number++;
        }
        var zone = new TemplateZoneEditor(() => CanEdit, $"zona-{number}");
        Zones.Add(zone);
        SelectedZone = zone;
        NotifyCommands();
    }

    private void RemoveZone()
    {
        if (!RemoveZoneCommand.CanExecute(null))
        {
            return;
        }
        var zone = SelectedZone!;
        Zones.Remove(zone);
        zone.Clear();
        SelectedZone = Zones[0];
        NotifyCommands();
    }

    private Task SaveAsync()
    {
        CreateTemplateInput input;
        try
        {
            input = new CreateTemplateInput(_productId, _sizeId, ExpectedVersion, Front.Read("Frente"),
                Back.Read("Espalda"), Zones.Select((zone, index) => zone.Read(index)).ToArray());
            TemplateGeometryValidation.Validate(input);
        }
        catch (ArgumentException error)
        {
            ErrorMessage = error.Message;
            return Task.CompletedTask;
        }
        return RunAsync(async token =>
        {
            var created = await _service.CreateTemplateAsync(input, token);
            token.ThrowIfCancellationRequested();
            SavedVersion = created;
        }, true);
    }

    private Task RefreshExpectedAsync() => RunAsync(async token =>
    {
        var latest = await _service.FindLatestNumberAsync(_productId, _sizeId, token);
        token.ThrowIfCancellationRequested();
        _expectedVersion = latest;
        _failure = FailureState.None;
        ErrorMessage = latest == int.MaxValue ? "La serie alcanzó el número máximo de versiones." : "";
        OnPropertyChanged(nameof(ExpectedVersion));
        OnPropertyChanged(nameof(VersionSummary));
    }, false);

    private async Task RunAsync(Func<CancellationToken, Task> action, bool writing)
    {
        var token = _lifetime.Token;
        IsBusy = true;
        ErrorMessage = "";
        try
        {
            await action(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The workspace owns the draft lifetime; logout/discard must not restore editor data.
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                ShowFailure(error, writing);
            }
        }
        finally
        {
            if (!_disposed)
            {
                IsBusy = false;
            }
        }
    }

    private void ShowFailure(Exception error, bool writing)
    {
        if (writing && error is ApiException { Status: 409 })
        {
            _failure = FailureState.Conflict;
            ErrorMessage = "Otra versión fue publicada o se alcanzó el límite. Actualiza la versión esperada "
                + "y revisa el borrador antes de guardar de nuevo.";
        }
        else if (writing && error is not ApiException { Status: 400 or 401 or 403 or 404 or 422 or 429 })
        {
            _failure = FailureState.Uncertain;
            ErrorMessage = "No se confirmó la creación. Vuelve al historial para comprobar si se creó una versión "
                + "antes de abrir otro borrador. No se reintentó la escritura.";
        }
        else
        {
            ErrorMessage = error is ApiException api ? api.Status switch
            {
                401 => "Tu sesión terminó. Vuelve a iniciar sesión.",
                403 => "No tienes permisos de administrador para crear plantillas.",
                404 or 422 => "Revisa la geometría y la asociación de prenda/talla; la prenda no debe estar retirada.",
                429 => "El servicio está ocupado. Espera antes de reintentar.",
                _ => "No se pudo completar la consulta o guardar el borrador. Vuelve a intentarlo."
            } : "No se pudo completar la operación del editor.";
        }
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(RequiresReconciliation));
        AddZoneCommand.NotifyCanExecuteChanged();
        RemoveZoneCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        RefreshExpectedCommand.NotifyCanExecuteChanged();
        foreach (var zone in Zones)
        {
            zone.RefreshCommands();
        }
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
        foreach (var zone in Zones)
        {
            zone.Clear();
        }
        Zones.Clear();
        SelectedZone = null;
        Front.Clear();
        Back.Clear();
        SavedVersion = null;
        ErrorMessage = "";
        SeriesLabel = "";
        SourceLabel = "";
        _expectedVersion = 0;
        _busy = false;
        NotifyCommands();
    }
}
