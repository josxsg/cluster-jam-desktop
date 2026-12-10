using System.Globalization;
using System.Numerics;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class ReportsServiceTests
{
    [Theory]
    [InlineData("2026-12-10T03:00:00Z", "2026-11-10", "2026-12-09")]
    [InlineData("2026-12-10T06:00:00Z", "2026-11-11", "2026-12-10")]
    public void DefaultCalendarIntervalUsesMexicoInsteadOfUtcOrComputerDate(string now, string from, string to)
    {
        var service = new ReportsService(new FakeReportsClient(),
            new FixedReportTime(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)));
        var interval = service.DefaultInterval();
        Assert.Equal(DateOnly.Parse(from, CultureInfo.InvariantCulture), interval.From);
        Assert.Equal(DateOnly.Parse(to, CultureInfo.InvariantCulture), interval.To);
        Assert.Equal(30, interval.Days);
    }

    [Fact]
    public async Task ServiceValidatesInclusiveLeapYearRangeAndLimitBeforeNetworkCalls()
    {
        var fake = new FakeReportsClient();
        var service = new ReportsService(fake);
        var leap = new ReportInterval(new(2024, 1, 1), new(2024, 12, 31));
        var same = new ReportInterval(new(2026, 12, 1), new(2026, 12, 1));
        foreach (var invalid in new[] { leap with { To = new(2025, 1, 1) }, same with { From = new(2026, 12, 2) } })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetFinancialAsync(invalid));
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetOrdersAsync(invalid));
            await Assert.ThrowsAsync<ArgumentException>(() => service.GetGarmentsAsync(invalid));
        }
        foreach (var limit in new[] { 0, 101 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetGarmentsAsync(same, limit));
        }
        Assert.Empty(fake.Requests);
        await service.GetFinancialAsync(leap);
        await service.GetOrdersAsync(same);
        await service.GetGarmentsAsync(same, 100);
        Assert.Equal(366, fake.Requests[0].Interval.Days);
        Assert.Equal(100, fake.Requests[2].Limit);
    }

    [Theory]
    [InlineData(1, "$0.01 MXN")]
    [InlineData(-1, "-$0.01 MXN")]
    [InlineData(-7655, "-$76.55 MXN")]
    [InlineData(1234500, "$12,345.00 MXN")]
    public void ExactCentsFormattingSupportsNegativeNetCashFlow(long cents, string expected) =>
        Assert.Equal(expected, ReportPresentation.Money(cents));

    [Fact]
    public void HugeMoneyAndQuantityRemainExactBeyondDecimalCapacity()
    {
        const string digits = "81000000000000000000000000000001";
        var value = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
        var money = ReportPresentation.Money(value);
        Assert.Equal(digits, money.Replace("$", "", StringComparison.Ordinal)
            .Replace(" MXN", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal)
            .Replace(".", "", StringComparison.Ordinal));
        Assert.Equal(digits, ReportPresentation.Integer(value).Replace(",", "", StringComparison.Ordinal));
        Assert.Equal("", ReportPresentation.Stamp(null));
        var interval = new ReportInterval(new(2026, 12, 1), new(2026, 12, 1));
        Assert.Contains("Sin eventos", ReportPresentation.Stamp(new(interval, FakeReportsClient.Generated, null)));
        Assert.Contains("14:15:00", ReportPresentation.Stamp(FakeReportsClient.Metadata(interval)));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(400)]
    [InlineData(422)]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(0)]
    public void ErrorsUseStatusAndNeverExposeRawExceptionDetails(int status)
    {
        Assert.NotEmpty(ReportPresentation.Error(new ApiException("HTTP_" + status, status)));
        Assert.Contains("inesperado", ReportPresentation.Error(new ApiException("INVALID_RESPONSE", 200)));
        Assert.DoesNotContain("private-detail",
            ReportPresentation.Error(new InvalidOperationException("private-detail")));
    }
}
