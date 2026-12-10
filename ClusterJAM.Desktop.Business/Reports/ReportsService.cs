namespace ClusterJAM.Desktop.Business.Reports;

public static class ReportValidation
{
    public const string TimeZoneId = "America/Mexico_City";
    public const long MaxSafeCount = 9_007_199_254_740_991L;
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public static ReportInterval Validate(ReportInterval interval)
    {
        if (interval.Days is < 1 or > 366)
        {
            throw new ArgumentException("El intervalo debe estar ordenado y abarcar entre 1 y 366 días, inclusive.");
        }
        return interval;
    }

    public static int Limit(int limit)
    {
        if (limit is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "El límite de prendas debe estar entre 1 y 100.");
        }
        return limit;
    }
}

public sealed class ReportsService(IReportsClient client, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public ReportInterval DefaultInterval()
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), ReportValidation.Zone).DateTime);
        return new ReportInterval(today.AddDays(-29), today);
    }

    public Task<FinancialReport> GetFinancialAsync(ReportInterval interval,
        CancellationToken cancellationToken = default) =>
        client.GetFinancialAsync(ReportValidation.Validate(interval), cancellationToken);

    public Task<OrderCountsReport> GetOrdersAsync(ReportInterval interval,
        CancellationToken cancellationToken = default) =>
        client.GetOrdersAsync(ReportValidation.Validate(interval), cancellationToken);

    public Task<GarmentRankingReport> GetGarmentsAsync(ReportInterval interval, int limit = 10,
        CancellationToken cancellationToken = default) =>
        client.GetGarmentsAsync(ReportValidation.Validate(interval), ReportValidation.Limit(limit), cancellationToken);
}
