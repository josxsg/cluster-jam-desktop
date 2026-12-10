using System.Numerics;
using ClusterJAM.Desktop.App.ViewModels.Dashboard;
using ClusterJAM.Desktop.Business.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class DashboardChartsTests
{
    private static readonly ReportInterval Interval = new(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9));

    [Fact]
    public void DailySeriesUsesEveryReceivedDayAndDistinctPaymentsAndRefunds()
    {
        var report = FakeReportsClient.Financial(Interval);
        var chart = DashboardCharts.Daily(report);
        Assert.Equal(20000, chart.MaximumCents);
        Assert.Equal(Interval.From, chart.Points[0].Date);
        Assert.Equal(Interval.To, chart.Points[1].Date);
        Assert.Equal(0.61725, chart.Points[0].Payments, 8);
        Assert.Equal(1, chart.Points[0].Refunds);
        Assert.Equal(0, chart.Points[1].Payments);
        Assert.Equal(0, chart.Points[1].Refunds);
        Assert.Equal(-7655, report.Totals.NetCashFlowCents);
    }

    [Fact]
    public void MoneyLargerThanDoubleRangeHasFiniteCoordinatesAndRetainsExactMaximum()
    {
        var huge = BigInteger.Pow(10, 500);
        var report = FakeReportsClient.Financial(Interval) with
        {
            Daily = [new(Interval.From, new(huge, huge / 4, huge * 3 / 4, 1, 1)),
                new(Interval.To, new(1, 0, 1, 1, 0))]
        };
        var chart = DashboardCharts.Daily(report);
        Assert.Equal(huge, chart.MaximumCents);
        Assert.Equal(1, chart.Points[0].Payments);
        Assert.Equal(0.25, chart.Points[0].Refunds);
        Assert.All(chart.Points, point =>
        {
            Assert.True(double.IsFinite(point.Payments));
            Assert.True(double.IsFinite(point.Refunds));
            Assert.InRange(point.Payments, 0, 1);
            Assert.InRange(point.Refunds, 0, 1);
        });
        Assert.Equal(BigInteger.One, report.Daily[1].Flow.ConfirmedPaymentsCents);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(366)]
    public void ZeroOrLongIntervalsDoNotOmitDatesOrProduceInvalidCoordinates(int days)
    {
        var interval = new ReportInterval(new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 1).AddDays(days - 1));
        var chart = DashboardCharts.Daily(FakeReportsClient.Financial(interval, true));
        Assert.Equal(BigInteger.Zero, chart.MaximumCents);
        Assert.Equal(days, chart.Points.Count);
        Assert.Equal(interval.To, chart.Points[^1].Date);
        Assert.All(chart.Points, point => { Assert.Equal(0, point.Payments); Assert.Equal(0, point.Refunds); });
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(9_007_199_254_740_991L)]
    public void StateChartKeepsExactSafeIntegerCountsAndZeroStates(long maximum)
    {
        var report = FakeReportsClient.Orders(Interval) with
        {
            ByStatus = [new("CONFIRMADO", maximum), new("CANCELADO", 0)]
        };
        var rows = DashboardCharts.Statuses(report);
        Assert.Equal("CONFIRMADO", rows[0].Status);
        Assert.Equal(maximum == 0 ? "0" : "9,007,199,254,740,991", rows[0].Count);
        Assert.Equal(maximum == 0 ? 0 : 1, rows[0].Proportion);
        Assert.Equal("CANCELADO", rows[1].Status);
        Assert.Equal("0", rows[1].Count);
        Assert.Equal(0, rows[1].Proportion);
    }
}
