using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Reports;

public abstract class ReportWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly ReportsService _reports;
    private CancellationTokenSource _session = new();
    private CancellationTokenSource? _request;
    private DateTime? _fromDate;
    private DateTime? _toDate;
    private string _validationMessage = "";
    private bool _isBusy;
    private bool _active;
    private bool _initialised;
    private bool _hasLoaded;
    private bool _disposed;

    protected ReportWorkspaceViewModel(ReportsService reports)
    {
        _reports = reports;
        QueryCommand = new AsyncRelayCommand(QueryAsync, () => _active && !_disposed && !IsBusy,
            error => ValidationMessage = ReportPresentation.Error(error));
    }

    public abstract string SectionTitle
    {
        get;
    }
    public AsyncRelayCommand QueryCommand
    {
        get;
    }

    public DateTime? FromDate
    {
        get => _fromDate;
        set
        {
            if (SetProperty(ref _fromDate, value))
            {
                Invalidate();
            }
        }
    }

    public DateTime? ToDate
    {
        get => _toDate;
        set
        {
            if (SetProperty(ref _toDate, value))
            {
                Invalidate();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            SetProperty(ref _isBusy, value);
            QueryCommand.NotifyCanExecuteChanged();
        }
    }

    public string ValidationMessage
    {
        get => _validationMessage;
        private set => SetProperty(ref _validationMessage, value);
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
        if (!_initialised)
        {
            var interval = _reports.DefaultInterval();
            _fromDate = interval.From.ToDateTime(TimeOnly.MinValue);
            _toDate = interval.To.ToDateTime(TimeOnly.MinValue);
            _initialised = true;
            OnPropertyChanged(nameof(FromDate));
            OnPropertyChanged(nameof(ToDate));
        }
        QueryCommand.NotifyCanExecuteChanged();
        return _hasLoaded || IsBusy ? Task.CompletedTask : QueryAsync();
    }

    private async Task QueryAsync()
    {
        ReportInterval interval;
        try
        {
            if (FromDate is null || ToDate is null)
            {
                throw new ArgumentException("Selecciona las fechas Desde y Hasta.");
            }
            interval = ReportValidation.Validate(new(DateOnly.FromDateTime(FromDate.Value),
                DateOnly.FromDateTime(ToDate.Value)));
            ValidateFilters();
        }
        catch (ArgumentException error)
        {
            ValidationMessage = error.Message;
            return;
        }
        Invalidate();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_session.Token);
        _request = request;
        IsBusy = true;
        try
        {
            await LoadReportsAsync(interval, request.Token);
            if (!request.IsCancellationRequested)
            {
                _hasLoaded = true;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // Authentication can end the session before all panel requests have started.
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

    protected void Invalidate()
    {
        _request?.Cancel();
        _request = null;
        IsBusy = false;
        _hasLoaded = false;
        ValidationMessage = "";
        ClearReports();
    }

    protected abstract Task LoadReportsAsync(ReportInterval interval, CancellationToken token);
    protected abstract void ClearReports();
    protected virtual void ValidateFilters()
    {
        // Date-only workspaces have no additional filters to validate.
    }
    protected virtual void ResetFilters()
    {
        // Date-only workspaces have no additional filters to reset.
    }
    protected virtual void DisposeReports()
    {
        // Derived workspaces release their panel subscriptions when needed.
    }

    public void OnSessionEnded()
    {
        _active = false;
        _session.Cancel();
        Invalidate();
        _fromDate = null;
        _toDate = null;
        _initialised = false;
        ResetFilters();
        OnPropertyChanged(nameof(FromDate));
        OnPropertyChanged(nameof(ToDate));
        QueryCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        if (disposing)
        {
            OnSessionEnded();
            _session.Dispose();
            DisposeReports();
        }
    }
}
