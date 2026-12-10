using System.ComponentModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Reports;

public sealed class ReportsWorkspaceViewModel : ObservableObject, IAdminWorkspace, IDisposable
{
    private readonly ReportsService _reports;
    private CancellationTokenSource _session = new();
    private CancellationTokenSource? _request;
    private DateTime? _fromDate;
    private DateTime? _toDate;
    private string _limitText = "10";
    private string _validationMessage = "";
    private bool _isBusy;
    private bool _active;
    private bool _initialised;
    private bool _hasLoaded;
    private bool _disposed;

    public ReportsWorkspaceViewModel(ReportsService reports)
    {
        _reports = reports;
        Financial.PropertyChanged += OnPanelChanged;
        Orders.PropertyChanged += OnPanelChanged;
        Garments.PropertyChanged += OnPanelChanged;
        QueryCommand = new AsyncRelayCommand(QueryAsync, () => _active && !_disposed && !IsBusy,
            error => ValidationMessage = ReportPresentation.Error(error));
    }

    public string SectionTitle => "Reportes";
    public ReportPanel<FinancialReport> Financial { get; } = new();
    public ReportPanel<OrderCountsReport> Orders { get; } = new();
    public ReportPanel<GarmentRankingReport> Garments { get; } = new();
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

    public string LimitText
    {
        get => _limitText;
        set
        {
            if (SetProperty(ref _limitText, value))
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

    public string FinancialSummary => Financial.Value is { } report
        ? $"Cobros confirmados: {ReportPresentation.Money(report.Totals.ConfirmedPaymentsCents)}\n"
            + $"Reembolsos completados: {ReportPresentation.Money(report.Totals.CompletedRefundsCents)}\n"
            + $"Flujo neto de efectivo: {ReportPresentation.Money(report.Totals.NetCashFlowCents)}\n"
            + $"Cobros: {ReportPresentation.Integer(report.Totals.PaymentCount)} · "
            + $"Reembolsos: {ReportPresentation.Integer(report.Totals.RefundCount)}"
        : "";

    public string FinancialStamp => ReportPresentation.Stamp(Financial.Value?.Metadata);
    public string OrdersStamp => ReportPresentation.Stamp(Orders.Value?.Metadata);
    public string GarmentsStamp => ReportPresentation.Stamp(Garments.Value?.Metadata);
    public string OrdersSummary => Orders.Value is { } report
        ? $"Total de pedidos recibidos: {ReportPresentation.Integer(report.TotalOrders)}" : "";
    public string FinancialEmpty => Financial.Value is { Totals.PaymentCount: 0, Totals.RefundCount: 0 }
        ? "Sin movimientos financieros recibidos para este intervalo." : "";
    public string OrdersEmpty => Orders.Value?.TotalOrders == 0 ? "Sin pedidos recibidos para este intervalo." : "";
    public string GarmentsEmpty => Garments.Value is { Items.Count: 0 }
        ? "Sin prendas elegibles según los eventos recibidos para este intervalo." : "";

    public IReadOnlyList<DailyReportRow> DailyRows => Financial.Value?.Daily.Select(day => new DailyReportRow(
        day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ReportPresentation.Money(day.Flow.ConfirmedPaymentsCents),
        ReportPresentation.Money(day.Flow.CompletedRefundsCents),
        ReportPresentation.Money(day.Flow.NetCashFlowCents))).ToArray() ?? [];
    public IReadOnlyList<ReportStatusCount> StatusRows => Orders.Value?.ByStatus ?? [];
    public IReadOnlyList<GarmentReportRow> GarmentRows => Garments.Value?.Items.Select(item => new GarmentReportRow(
        item.ProductName, item.GarmentType, ReportPresentation.Integer(item.Quantity),
        ReportPresentation.Integer(item.PaidOrderCount))).ToArray() ?? [];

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
        int limit;
        try
        {
            if (FromDate is null || ToDate is null)
            {
                throw new ArgumentException("Selecciona las fechas Desde y Hasta.");
            }
            interval = ReportValidation.Validate(new(DateOnly.FromDateTime(FromDate.Value),
                DateOnly.FromDateTime(ToDate.Value)));
            if (!int.TryParse(LimitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit)
                || limit is < 1 or > 100)
            {
                throw new ArgumentException("El límite de prendas debe ser un entero entre 1 y 100.");
            }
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
            await Task.WhenAll(
                Financial.LoadAsync(token => _reports.GetFinancialAsync(interval, token), request.Token),
                Orders.LoadAsync(token => _reports.GetOrdersAsync(interval, token), request.Token),
                Garments.LoadAsync(token => _reports.GetGarmentsAsync(interval, limit, token), request.Token));
            if (!request.IsCancellationRequested)
            {
                _hasLoaded = true;
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // Authentication can end the session before all three panel requests have started.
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

    private void Invalidate()
    {
        _request?.Cancel();
        _request = null;
        IsBusy = false;
        _hasLoaded = false;
        ValidationMessage = "";
        Financial.Clear();
        Orders.Clear();
        Garments.Clear();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != "Value")
        {
            return;
        }
        foreach (var property in new[] { nameof(FinancialSummary), nameof(FinancialStamp), nameof(OrdersStamp),
            nameof(GarmentsStamp), nameof(OrdersSummary), nameof(FinancialEmpty), nameof(OrdersEmpty),
            nameof(GarmentsEmpty), nameof(DailyRows), nameof(StatusRows), nameof(GarmentRows) })
        {
            OnPropertyChanged(property);
        }
    }

    public void OnSessionEnded()
    {
        _active = false;
        _session.Cancel();
        Invalidate();
        _fromDate = null;
        _toDate = null;
        _limitText = "10";
        _initialised = false;
        OnPropertyChanged(nameof(FromDate));
        OnPropertyChanged(nameof(ToDate));
        OnPropertyChanged(nameof(LimitText));
        QueryCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        OnSessionEnded();
        _session.Dispose();
        Financial.PropertyChanged -= OnPanelChanged;
        Orders.PropertyChanged -= OnPanelChanged;
        Garments.PropertyChanged -= OnPanelChanged;
    }
}
