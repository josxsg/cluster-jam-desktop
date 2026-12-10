using System.Numerics;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Dashboard;

public sealed record DailyChartPoint(DateOnly Date, double Payments, double Refunds);
public sealed record DailyChartData(BigInteger MaximumCents, IReadOnlyList<DailyChartPoint> Points);
public sealed record StatusChartRow(string Status, string Count, double Proportion);

public static class DashboardCharts
{
    public static DailyChartData Daily(FinancialReport report)
    {
        var maximum = report.Daily.SelectMany(day => new[]
            { day.Flow.ConfirmedPaymentsCents, day.Flow.CompletedRefundsCents }).DefaultIfEmpty().Max();
        return new DailyChartData(maximum, report.Daily.Select(day => new DailyChartPoint(day.Date,
            Proportion(day.Flow.ConfirmedPaymentsCents, maximum),
            Proportion(day.Flow.CompletedRefundsCents, maximum))).ToArray());
    }

    public static IReadOnlyList<StatusChartRow> Statuses(OrderCountsReport report)
    {
        var maximum = report.ByStatus.Select(row => row.Count).DefaultIfEmpty().Max();
        return report.ByStatus.Select(row => new StatusChartRow(row.Status,
            ReportPresentation.Integer(row.Count), Proportion(row.Count, maximum))).ToArray();
    }

    private static double Proportion(BigInteger value, BigInteger maximum)
    {
        // Only drawing coordinates are approximate. Original cents/counts remain exact for labels and tables.
        const long resolution = 1_000_000_000;
        return maximum.IsZero ? 0 : (double)(value * resolution / maximum) / resolution;
    }
}
