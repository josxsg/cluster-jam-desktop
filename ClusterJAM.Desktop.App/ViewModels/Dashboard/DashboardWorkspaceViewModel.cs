using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Dashboard;

public sealed class DashboardWorkspaceViewModel : ReportWorkspaceViewModel
{
    private readonly ReportsService _reports;
    private DailyChartData? _dailyChart;
    private IReadOnlyList<StatusChartRow> _statusRows = [];

    public DashboardWorkspaceViewModel(ReportsService reports) : base(reports)
    {
        _reports = reports;
        Financial.PropertyChanged += OnPanelChanged;
        Orders.PropertyChanged += OnPanelChanged;
    }

    public override string SectionTitle => "Resumen";
    public ReportPanel<FinancialReport> Financial { get; } = new();
    public ReportPanel<OrderCountsReport> Orders { get; } = new();
    public DailyChartData? DailyChart => _dailyChart;
    public IReadOnlyList<StatusChartRow> StatusRows => _statusRows;
    public string FinancialStamp => ReportPresentation.Stamp(Financial.Value?.Metadata);
    public string OrdersStamp => ReportPresentation.Stamp(Orders.Value?.Metadata);
    public string Scale => DailyChart is { } data
        ? $"Escala lineal: $0.00 a {ReportPresentation.Money(data.MaximumCents)}." : "";
    public string Payments => Amount(Financial.Value?.Totals.ConfirmedPaymentsCents);
    public string Refunds => Amount(Financial.Value?.Totals.CompletedRefundsCents);
    public string Net => Amount(Financial.Value?.Totals.NetCashFlowCents);
    public string TotalOrders => Orders.Value is { } report ? ReportPresentation.Integer(report.TotalOrders) : "";
    public string FinancialEmpty => Financial.Value is { Totals.PaymentCount: 0, Totals.RefundCount: 0 }
        ? "Sin movimientos financieros recibidos en el intervalo." : "";
    public string OrdersEmpty => Orders.Value?.TotalOrders == 0 ? "Sin pedidos recibidos en el intervalo." : "";
    public IReadOnlyList<DailyReportRow> DailyRows => Financial.Value?.Daily.Select(day => new DailyReportRow(
        day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ReportPresentation.Money(day.Flow.ConfirmedPaymentsCents),
        ReportPresentation.Money(day.Flow.CompletedRefundsCents),
        ReportPresentation.Money(day.Flow.NetCashFlowCents))).ToArray() ?? [];

    private static string Amount(BigInteger? cents) => cents.HasValue ? ReportPresentation.Money(cents.Value) : "";

    protected override Task LoadReportsAsync(ReportInterval interval, CancellationToken token) => Task.WhenAll(
        Financial.LoadAsync(ct => _reports.GetFinancialAsync(interval, ct), token),
        Orders.LoadAsync(ct => _reports.GetOrdersAsync(interval, ct), token));

    protected override void ClearReports()
    {
        Financial.Clear();
        Orders.Clear();
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(ReportPanel<FinancialReport>.Value))
        {
            return;
        }
        _dailyChart = Financial.Value is { } finance ? DashboardCharts.Daily(finance) : null;
        _statusRows = Orders.Value is { } orders ? DashboardCharts.Statuses(orders) : [];
        foreach (var property in new[] { nameof(DailyChart), nameof(StatusRows), nameof(Scale), nameof(Payments),
            nameof(Refunds), nameof(Net), nameof(TotalOrders), nameof(FinancialStamp), nameof(OrdersStamp),
            nameof(FinancialEmpty), nameof(OrdersEmpty), nameof(DailyRows) })
        {
            OnPropertyChanged(property);
        }
    }

    protected override void DisposeReports()
    {
        Financial.PropertyChanged -= OnPanelChanged;
        Orders.PropertyChanged -= OnPanelChanged;
    }
}
