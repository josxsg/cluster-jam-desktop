using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels;

public sealed class ShellViewModel : ObservableObject, IDisposable
{
    private readonly AuthenticationService _authentication;
    private readonly IAdminWorkspace _catalogWorkspace;
    private readonly IAdminWorkspace? _ordersWorkspace;
    private readonly IAdminWorkspace? _printsWorkspace;
    private readonly IAdminWorkspace? _templatesWorkspace;
    private readonly IAdminWorkspace? _reportsWorkspace;
    private readonly IAdminWorkspace? _dashboardWorkspace;
    private readonly CancellationTokenSource _lifetime = new();
    private AdminModule _selectedModule = AdminModule.Catalog;
    private IAdminWorkspace _activeWorkspace;
    private string _statusMessage = "";
    private bool _isStatusError;
    private bool _isBusy;
    private bool _wasAuthenticatedAdmin;
    private bool _disposed;

    public ShellViewModel(
        AuthenticationService authentication,
        IAdminWorkspace? catalogWorkspace = null,
        IAdminWorkspace? ordersWorkspace = null,
        IAdminWorkspace? printsWorkspace = null,
        IAdminWorkspace? templatesWorkspace = null,
        IAdminWorkspace? reportsWorkspace = null,
        IAdminWorkspace? dashboardWorkspace = null)
    {
        _authentication = authentication;
        _catalogWorkspace = catalogWorkspace ?? new CatalogModulePlaceholderViewModel();
        _ordersWorkspace = ordersWorkspace;
        _printsWorkspace = printsWorkspace;
        _templatesWorkspace = templatesWorkspace;
        _reportsWorkspace = reportsWorkspace;
        _dashboardWorkspace = dashboardWorkspace;
        _activeWorkspace = _catalogWorkspace;
        _wasAuthenticatedAdmin = _authentication.HasActiveSession;
        Authentication = new AuthenticationViewModel(authentication);

        SelectModuleCommand = new RelayCommand(SelectModule, () => !IsBusy && IsAuthenticatedAdmin);
        CheckSessionCommand = new AsyncRelayCommand(() => RunAsync(CheckSessionAsync),
            () => !IsBusy && IsAuthenticatedAdmin, HandleError);
        LogoutCommand = new AsyncRelayCommand(() => RunAsync(LogoutAsync),
            () => !IsBusy && IsAuthenticatedAdmin, HandleError);

        _authentication.SessionChanged += OnSessionChanged;
    }

    public AuthenticationViewModel Authentication
    {
        get;
    }

    public RelayCommand SelectModuleCommand
    {
        get;
    }

    public AsyncRelayCommand CheckSessionCommand
    {
        get;
    }

    public AsyncRelayCommand LogoutCommand
    {
        get;
    }

    public bool IsAuthenticatedAdmin => _authentication.HasActiveSession;

    public bool ShowAuthentication => !IsAuthenticatedAdmin;

    public object ActiveRoot => IsAuthenticatedAdmin ? this : Authentication;

    public string SignedInEmail => _authentication.Identity?.Email ?? "";

    public AdminModule SelectedModule
    {
        get => _selectedModule;
        private set
        {
            if (SetProperty(ref _selectedModule, value))
            {
                OnPropertyChanged(nameof(CatalogNavTag));
                OnPropertyChanged(nameof(OrdersNavTag));
                OnPropertyChanged(nameof(PrintsNavTag));
                OnPropertyChanged(nameof(TemplatesNavTag));
                OnPropertyChanged(nameof(ReportsNavTag));
                OnPropertyChanged(nameof(DashboardNavTag));
            }
        }
    }

    public string CatalogNavTag => SelectedModule == AdminModule.Catalog ? "Active" : "";

    public string OrdersNavTag => SelectedModule == AdminModule.Orders ? "Active" : "";

    public string PrintsNavTag => SelectedModule == AdminModule.Prints ? "Active" : "";

    public bool HasOrdersModule => _ordersWorkspace is not null;

    public bool HasPrintsModule => _printsWorkspace is not null;

    public bool HasTemplatesModule => _templatesWorkspace is not null;

    public string TemplatesNavTag => SelectedModule == AdminModule.Templates ? "Active" : "";

    public bool HasReportsModule => _reportsWorkspace is not null;
    public string ReportsNavTag => SelectedModule == AdminModule.Reports ? "Active" : "";

    public bool HasDashboardModule => _dashboardWorkspace is not null;
    public string DashboardNavTag => SelectedModule == AdminModule.Dashboard ? "Active" : "";

    public IAdminWorkspace ActiveWorkspace
    {
        get => _activeWorkspace;
        private set
        {
            if (SetProperty(ref _activeWorkspace, value))
            {
                OnPropertyChanged(nameof(ActiveSectionTitle));
            }
        }
    }

    public string ActiveSectionTitle => ActiveWorkspace.SectionTitle;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        private set => SetProperty(ref _isStatusError, value);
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

    public void RecordUserActivity() => _authentication.RecordActivity();

    public async Task MaintainSessionAsync()
    {
        if (IsBusy || !_authentication.HasActiveSession)
        {
            return;
        }
        try
        {
            await _authentication.MaintainSessionAsync(_lifetime.Token);
        }
        catch (ApiException error) when (error.Code == "ADMIN_ROLE_REQUIRED")
        {
            ClearStatus();
            Authentication.ShowNotice("", isError: false);
        }
        catch (ApiException error)
        {
            if (_authentication.HasActiveSession)
            {
                IsStatusError = true;
                StatusMessage = AuthErrorMessages.For(error);
            }
            else
            {
                Authentication.ShowNotice(AuthErrorMessages.For(error), isError: true);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // Window closed during background maintenance.
        }
    }

    private void SelectModule(object? parameter)
    {
        if (!Enum.TryParse<AdminModule>(parameter?.ToString(), out var module))
        {
            return;
        }
        if ((module == AdminModule.Orders && _ordersWorkspace is null)
            || (module == AdminModule.Prints && _printsWorkspace is null)
            || (module == AdminModule.Templates && _templatesWorkspace is null)
            || (module == AdminModule.Reports && _reportsWorkspace is null)
            || (module == AdminModule.Dashboard && _dashboardWorkspace is null))
        {
            return;
        }
        SelectedModule = module;
        ActiveWorkspace = module switch
        {
            AdminModule.Orders when _ordersWorkspace is not null => _ordersWorkspace,
            AdminModule.Prints when _printsWorkspace is not null => _printsWorkspace,
            AdminModule.Templates when _templatesWorkspace is not null => _templatesWorkspace,
            AdminModule.Reports when _reportsWorkspace is not null => _reportsWorkspace,
            AdminModule.Dashboard when _dashboardWorkspace is not null => _dashboardWorkspace,
            AdminModule.Catalog => _catalogWorkspace,
            _ => _catalogWorkspace
        };
        _ = ActivateWorkspaceSafelyAsync(ActiveWorkspace);
    }

    public Task ActivateCurrentWorkspaceAsync() => ActivateWorkspaceSafelyAsync(ActiveWorkspace);

    private async Task ActivateWorkspaceSafelyAsync(IAdminWorkspace workspace)
    {
        try
        {
            await workspace.OnActivatedAsync();
        }
        catch (Exception error)
        {
            HandleError(error);
        }
    }

    private async Task CheckSessionAsync()
    {
        try
        {
            await _authentication.CheckIdentityAsync(_lifetime.Token);
            IsStatusError = false;
            StatusMessage = "Identidad y permisos verificados con el servidor.";
        }
        catch (ApiException error) when (error.Code == "ADMIN_ROLE_REQUIRED")
        {
            ClearStatus();
            Authentication.ShowNotice("", isError: false);
        }
    }

    private async Task LogoutAsync()
    {
        try
        {
            await _authentication.LogoutAsync(_lifetime.Token);
            Authentication.ShowNotice("Sesión cerrada.", isError: false);
        }
        catch (ApiException)
        {
            Authentication.ShowNotice(
                "Se cerró la sesión en este equipo. No se pudo confirmar la revocación en el servidor.",
                isError: true);
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        IsBusy = true;
        ClearStatus();
        try
        {
            await operation();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnSessionChanged(object? sender, EventArgs args)
    {
        var isAdmin = _authentication.HasActiveSession;
        OnPropertyChanged(nameof(IsAuthenticatedAdmin));
        OnPropertyChanged(nameof(ShowAuthentication));
        OnPropertyChanged(nameof(ActiveRoot));
        OnPropertyChanged(nameof(SignedInEmail));

        if (!_wasAuthenticatedAdmin && isAdmin)
        {
            ClearStatus();
            SelectedModule = AdminModule.Catalog;
            ActiveWorkspace = _catalogWorkspace;
            _ = ActivateWorkspaceSafelyAsync(_catalogWorkspace);
        }
        else if (_wasAuthenticatedAdmin && !isAdmin)
        {
            ClearStatus();
            _catalogWorkspace.OnSessionEnded();
            _ordersWorkspace?.OnSessionEnded();
            _printsWorkspace?.OnSessionEnded();
            _templatesWorkspace?.OnSessionEnded();
            _reportsWorkspace?.OnSessionEnded();
            _dashboardWorkspace?.OnSessionEnded();
            if (_authentication.LastEndReason == SessionEndReason.IdleTimeout)
            {
                Authentication.ShowNotice(
                    AuthErrorMessages.For(new ApiException("SESSION_IDLE_TIMEOUT", 401)),
                    isError: true);
            }
            else if (_authentication.LastEndReason == SessionEndReason.SessionExpired)
            {
                Authentication.ShowNotice(
                    AuthErrorMessages.For(new ApiException("SESSION_EXPIRED", 401)),
                    isError: true);
            }
        }

        _wasAuthenticatedAdmin = isAdmin;
        NotifyCommands();
    }

    private void HandleError(Exception error)
    {
        if (error is OperationCanceledException && _lifetime.IsCancellationRequested)
        {
            return;
        }
        var message = error switch
        {
            ArgumentException validation => validation.Message,
            ApiException api => AuthErrorMessages.For(api),
            _ => "Ocurrió un error inesperado. Cierra la aplicación y vuelve a intentar."
        };
        if (_authentication.HasActiveSession)
        {
            IsStatusError = true;
            StatusMessage = message;
        }
        else
        {
            Authentication.ShowNotice(message, isError: true);
        }
    }

    private void ClearStatus()
    {
        StatusMessage = "";
        IsStatusError = false;
    }

    private void NotifyCommands()
    {
        SelectModuleCommand.NotifyCanExecuteChanged();
        CheckSessionCommand.NotifyCanExecuteChanged();
        LogoutCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _authentication.SessionChanged -= OnSessionChanged;
        _lifetime.Cancel();
        _lifetime.Dispose();
        Authentication.Dispose();
        if (_catalogWorkspace is IDisposable disposableWorkspace)
        {
            disposableWorkspace.Dispose();
        }
        if (_ordersWorkspace is IDisposable disposableOrdersWorkspace)
        {
            disposableOrdersWorkspace.Dispose();
        }
        if (_printsWorkspace is IDisposable disposablePrintsWorkspace)
        {
            disposablePrintsWorkspace.Dispose();
        }
        if (_templatesWorkspace is IDisposable disposableTemplatesWorkspace)
        {
            disposableTemplatesWorkspace.Dispose();
        }
        if (_reportsWorkspace is IDisposable disposableReportsWorkspace)
        {
            disposableReportsWorkspace.Dispose();
        }
        if (_dashboardWorkspace is IDisposable disposableDashboardWorkspace)
        {
            disposableDashboardWorkspace.Dispose();
        }
    }
}
