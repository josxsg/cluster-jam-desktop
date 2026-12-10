using System.Collections.ObjectModel;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class CatalogReferencesViewModel : ObservableObject, IDisposable
{
    private readonly CatalogService _catalog;
    private readonly CancellationTokenSource _lifetime = new();
    private IReadOnlyList<CatalogSizeRef> _sizes = [];
    private int _selectedTabIndex;
    private CatalogColorRef? _selectedColor;
    private CatalogTypeRef? _selectedType;
    private ColorEditorViewModel? _activeColorEditor;
    private GarmentTypeEditorViewModel? _activeTypeEditor;
    private string _errorMessage = "";
    private bool _isBusy;
    private bool _disposed;

    public CatalogReferencesViewModel(CatalogService catalog, CatalogReferences? initialReferences = null)
    {
        _catalog = catalog;

        BackCommand = new RelayCommand(_ => BackRequested?.Invoke(this, EventArgs.Empty), () => !IsBusy);
        ReloadCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy, HandleError);
        NewColorCommand = new RelayCommand(_ => OpenCreateColorEditor(), () => !IsBusy);
        EditColorCommand = new AsyncRelayCommand(OpenEditColorEditorAsync,
            () => !IsBusy && SelectedColor is not null, HandleError);
        NewTypeCommand = new RelayCommand(_ => OpenCreateTypeEditor(), () => !IsBusy);
        EditTypeCommand = new AsyncRelayCommand(OpenEditTypeEditorAsync,
            () => !IsBusy && SelectedType is not null, HandleError);

        if (initialReferences is not null)
        {
            ApplyReferences(initialReferences);
        }
    }

    public event EventHandler? BackRequested;
    public event EventHandler<CatalogReferences>? ReferencesChanged;

    public ObservableCollection<CatalogColorRef> Colors { get; } = [];

    public ObservableCollection<CatalogTypeRef> Types { get; } = [];

    public RelayCommand BackCommand
    {
        get;
    }

    public AsyncRelayCommand ReloadCommand
    {
        get;
    }

    public RelayCommand NewColorCommand
    {
        get;
    }

    public AsyncRelayCommand EditColorCommand
    {
        get;
    }

    public RelayCommand NewTypeCommand
    {
        get;
    }

    public AsyncRelayCommand EditTypeCommand
    {
        get;
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, value);
    }

    public CatalogColorRef? SelectedColor
    {
        get => _selectedColor;
        set
        {
            if (SetProperty(ref _selectedColor, value))
            {
                EditColorCommand.NotifyCanExecuteChanged();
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
                EditTypeCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public ColorEditorViewModel? ActiveColorEditor
    {
        get => _activeColorEditor;
        private set
        {
            if (SetProperty(ref _activeColorEditor, value))
            {
                OnPropertyChanged(nameof(HasActiveColorEditor));
            }
        }
    }

    public bool HasActiveColorEditor => ActiveColorEditor is not null;

    public GarmentTypeEditorViewModel? ActiveTypeEditor
    {
        get => _activeTypeEditor;
        private set
        {
            if (SetProperty(ref _activeTypeEditor, value))
            {
                OnPropertyChanged(nameof(HasActiveTypeEditor));
            }
        }
    }

    public bool HasActiveTypeEditor => ActiveTypeEditor is not null;

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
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

    public string SummaryText =>
        $"{Colors.Count} colores · {Types.Count} tipos de prenda · {_sizes.Count} tallas";

    public string ColorsSummary => Colors.Count == 1
        ? "1 color registrado."
        : $"{Colors.Count} colores registrados.";

    public string TypesSummary => Types.Count == 1
        ? "1 tipo de prenda registrado."
        : $"{Types.Count} tipos de prenda registrados.";

    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }
        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var loaded = await _catalog.GetReferencesAsync(forceRefresh: true, _lifetime.Token);
            if (_disposed)
            {
                return;
            }
            ApplyReferences(loaded);
            ReferencesChanged?.Invoke(this, loaded);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Disposed.
        }
        catch (Exception error)
        {
            HandleError(error);
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    public void OpenCreateColorEditor()
    {
        DisposeActiveColorEditor();
        var editor = new ColorEditorViewModel(_catalog);
        editor.ColorSaved += OnColorSaved;
        editor.CloseRequested += OnColorEditorCloseRequested;
        ActiveColorEditor = editor;
    }

    public async Task OpenEditColorEditorAsync()
    {
        if (SelectedColor is not { } selected)
        {
            return;
        }
        DisposeActiveColorEditor();
        var editor = new ColorEditorViewModel(_catalog, selected);
        editor.ColorSaved += OnColorSaved;
        editor.CloseRequested += OnColorEditorCloseRequested;
        ActiveColorEditor = editor;
        await editor.LoadCurrentAsync();
    }

    public void OpenCreateTypeEditor()
    {
        DisposeActiveTypeEditor();
        var editor = new GarmentTypeEditorViewModel(_catalog);
        editor.TypeSaved += OnTypeSaved;
        editor.CloseRequested += OnTypeEditorCloseRequested;
        ActiveTypeEditor = editor;
    }

    public async Task OpenEditTypeEditorAsync()
    {
        if (SelectedType is not { } selected)
        {
            return;
        }
        DisposeActiveTypeEditor();
        var editor = new GarmentTypeEditorViewModel(_catalog, selected);
        editor.TypeSaved += OnTypeSaved;
        editor.CloseRequested += OnTypeEditorCloseRequested;
        ActiveTypeEditor = editor;
        await editor.LoadCurrentAsync();
    }

    private void OnColorSaved(object? sender, VersionedResource<CatalogColorRef> saved)
    {
        UpsertColor(saved.Value);
        PublishReferencesChanged();
        if (sender is ColorEditorViewModel editor && editor.IsCreateMode)
        {
            DisposeActiveColorEditor();
            var editViewModel = new ColorEditorViewModel(_catalog, saved.Value, saved.ETag);
            editViewModel.ShowSuccess("Color creado correctamente.");
            editViewModel.ColorSaved += OnColorSaved;
            editViewModel.CloseRequested += OnColorEditorCloseRequested;
            ActiveColorEditor = editViewModel;
        }
    }

    private void OnTypeSaved(object? sender, VersionedResource<CatalogTypeRef> saved)
    {
        UpsertType(saved.Value);
        PublishReferencesChanged();
        if (sender is GarmentTypeEditorViewModel editor && editor.IsCreateMode)
        {
            DisposeActiveTypeEditor();
            var editViewModel = new GarmentTypeEditorViewModel(_catalog, saved.Value, saved.ETag);
            editViewModel.ShowSuccess("Tipo de prenda creado correctamente.");
            editViewModel.TypeSaved += OnTypeSaved;
            editViewModel.CloseRequested += OnTypeEditorCloseRequested;
            ActiveTypeEditor = editViewModel;
        }
    }

    private void OnColorEditorCloseRequested(object? sender, EventArgs args) => DisposeActiveColorEditor();

    private void OnTypeEditorCloseRequested(object? sender, EventArgs args) => DisposeActiveTypeEditor();

    private void ApplyReferences(CatalogReferences references)
    {
        var selectedColorId = SelectedColor?.Id;
        var selectedTypeId = SelectedType?.Id;

        _sizes = references.Sizes;

        Colors.Clear();
        foreach (var color in references.Colors.OrderBy(item => item.Id))
        {
            Colors.Add(color);
        }

        Types.Clear();
        foreach (var type in references.Types.OrderBy(item => item.Id))
        {
            Types.Add(type);
        }

        SelectedColor = selectedColorId is not null
            ? Colors.FirstOrDefault(item => item.Id == selectedColorId.Value)
            : Colors.FirstOrDefault();
        SelectedType = selectedTypeId is not null
            ? Types.FirstOrDefault(item => item.Id == selectedTypeId.Value)
            : Types.FirstOrDefault();

        RaiseSummaryProperties();
    }

    private void UpsertColor(CatalogColorRef color)
    {
        var replaced = false;
        for (var index = 0; index < Colors.Count; index++)
        {
            if (Colors[index].Id == color.Id)
            {
                Colors[index] = color;
                replaced = true;
                break;
            }
        }
        if (!replaced)
        {
            Colors.Add(color);
        }
        SelectedColor = color;
        RaiseSummaryProperties();
    }

    private void UpsertType(CatalogTypeRef type)
    {
        var replaced = false;
        for (var index = 0; index < Types.Count; index++)
        {
            if (Types[index].Id == type.Id)
            {
                Types[index] = type;
                replaced = true;
                break;
            }
        }
        if (!replaced)
        {
            Types.Add(type);
        }
        SelectedType = type;
        RaiseSummaryProperties();
    }

    private void PublishReferencesChanged()
    {
        var snapshot = new CatalogReferences(Types.ToArray(), _sizes, Colors.ToArray());
        ReferencesChanged?.Invoke(this, snapshot);
    }

    private void RaiseSummaryProperties()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ColorsSummary));
        OnPropertyChanged(nameof(TypesSummary));
    }

    private void HandleError(Exception error)
    {
        if (_disposed || error is OperationCanceledException && _lifetime.IsCancellationRequested)
        {
            return;
        }
        ErrorMessage = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => CatalogErrorMessages.For(api, CatalogOperation.General),
            _ => "Ocurrió un error inesperado al consultar colores y tipos de prenda."
        };
    }

    private void NotifyCommands()
    {
        BackCommand.NotifyCanExecuteChanged();
        ReloadCommand.NotifyCanExecuteChanged();
        NewColorCommand.NotifyCanExecuteChanged();
        EditColorCommand.NotifyCanExecuteChanged();
        NewTypeCommand.NotifyCanExecuteChanged();
        EditTypeCommand.NotifyCanExecuteChanged();
    }

    private void DisposeActiveColorEditor()
    {
        if (_activeColorEditor is null)
        {
            return;
        }
        _activeColorEditor.ColorSaved -= OnColorSaved;
        _activeColorEditor.CloseRequested -= OnColorEditorCloseRequested;
        _activeColorEditor.Dispose();
        ActiveColorEditor = null;
    }

    private void DisposeActiveTypeEditor()
    {
        if (_activeTypeEditor is null)
        {
            return;
        }
        _activeTypeEditor.TypeSaved -= OnTypeSaved;
        _activeTypeEditor.CloseRequested -= OnTypeEditorCloseRequested;
        _activeTypeEditor.Dispose();
        ActiveTypeEditor = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        DisposeActiveColorEditor();
        DisposeActiveTypeEditor();
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
