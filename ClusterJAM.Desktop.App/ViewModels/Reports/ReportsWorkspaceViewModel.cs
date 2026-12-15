using System.ComponentModel;
using System.Globalization;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Reports;

public sealed class ReportsWorkspaceViewModel : ReportWorkspaceViewModel
{
    private readonly ReportsService _reports;
    private string _limitText = "10";
    private int _limit;
    private DailyChartData? _dailyChart;
    private IReadOnlyList<StatusChartRow> _statusChartRows = [];

    public ReportsWorkspaceViewModel(ReportsService reports) : base(reports)
    {
        _reports = reports;
        Financial.PropertyChanged += OnPanelChanged;
        Orders.PropertyChanged += OnPanelChanged;
        Garments.PropertyChanged += OnPanelChanged;
    }

    public override string SectionTitle => "Reportes";
    public ReportPanel<FinancialReport> Financial { get; } = new();
    public ReportPanel<OrderCountsReport> Orders { get; } = new();
    public ReportPanel<GarmentRankingReport> Garments { get; } = new();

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

    public string FinancialSummary => Financial.Value is { } report
        ? $"Cobros confirmados: {ReportPresentation.Money(report.Totals.ConfirmedPaymentsCents)}\n"
            + $"Reembolsos completados: {ReportPresentation.Money(report.Totals.CompletedRefundsCents)}\n"
            + $"Flujo neto de efectivo: {ReportPresentation.Money(report.Totals.NetCashFlowCents)}\n"
            + $"Cobros: {ReportPresentation.Integer(report.Totals.PaymentCount)} · "
            + $"Reembolsos: {ReportPresentation.Integer(report.Totals.RefundCount)}"
        : "";

    public string FinancialStamp => ReportPresentation.Stamp(Financial.Value?.Metadata);
    public ReportMetadataDisplay? FinancialMetadata => ReportPresentation.Metadata(Financial.Value?.Metadata);
    public ReportMetadataDisplay? OrdersMetadata => ReportPresentation.Metadata(Orders.Value?.Metadata);
    public ReportMetadataDisplay? GarmentsMetadata => ReportPresentation.Metadata(Garments.Value?.Metadata);
    public FinancialTotalsDisplay? FinancialTotals => Financial.Value is { } report ? new(
        ReportPresentation.Money(report.Totals.ConfirmedPaymentsCents),
        ReportPresentation.Money(report.Totals.CompletedRefundsCents),
        ReportPresentation.Money(report.Totals.NetCashFlowCents),
        ReportPresentation.Integer(report.Totals.PaymentCount),
        ReportPresentation.Integer(report.Totals.RefundCount)) : null;
    public string OrdersTotal => Orders.Value is { } report ? ReportPresentation.Integer(report.TotalOrders) : "";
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
    public DailyChartData? DailyChart => _dailyChart;
    public string FinancialChartScale => DailyChart is { } data
        ? $"Escala lineal: $0.00 a {ReportPresentation.Money(data.MaximumCents)}." : "";
    public IReadOnlyList<StatusChartRow> StatusChartRows => _statusChartRows;
    public IReadOnlyList<GarmentReportRow> GarmentRows => Garments.Value?.Items.Select(item => new GarmentReportRow(
        item.ProductName, item.GarmentType, ReportPresentation.Integer(item.Quantity),
        ReportPresentation.Integer(item.PaidOrderCount))).ToArray() ?? [];

    protected override void ValidateFilters()
    {
        if (!int.TryParse(LimitText, NumberStyles.None, CultureInfo.InvariantCulture, out _limit)
            || _limit is < 1 or > 100)
        {
            throw new ArgumentException("El límite de prendas debe ser un entero entre 1 y 100.");
        }
    }

    protected override Task LoadReportsAsync(ReportInterval interval, CancellationToken token)
    {
        var limit = _limit;
        return Task.WhenAll(
            Financial.LoadAsync(ct => _reports.GetFinancialAsync(interval, ct), token),
            Orders.LoadAsync(ct => _reports.GetOrdersAsync(interval, ct), token),
            Garments.LoadAsync(ct => _reports.GetGarmentsAsync(interval, limit, ct), token));
    }

    protected override void ClearReports()
    {
        Financial.Clear();
        Orders.Clear();
        Garments.Clear();
    }

    protected override void ResetFilters()
    {
        _limitText = "10";
        OnPropertyChanged(nameof(LimitText));
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != "Value")
        {
            return;
        }
        _dailyChart = Financial.Value is { } finance ? ReportCharts.Daily(finance) : null;
        _statusChartRows = Orders.Value is { } orders ? ReportCharts.Statuses(orders) : [];
        foreach (var property in new[] { nameof(FinancialSummary), nameof(FinancialStamp), nameof(OrdersStamp),
            nameof(GarmentsStamp), nameof(OrdersSummary), nameof(FinancialEmpty), nameof(OrdersEmpty),
            nameof(GarmentsEmpty), nameof(DailyRows), nameof(StatusRows), nameof(GarmentRows),
            nameof(DailyChart), nameof(FinancialChartScale), nameof(StatusChartRows),
            nameof(FinancialMetadata), nameof(OrdersMetadata), nameof(GarmentsMetadata),
            nameof(FinancialTotals), nameof(OrdersTotal) })
        {
            OnPropertyChanged(property);
        }
    }

    protected override void DisposeReports()
    {
        Financial.PropertyChanged -= OnPanelChanged;
        Orders.PropertyChanged -= OnPanelChanged;
        Garments.PropertyChanged -= OnPanelChanged;
    }
}
