using System.Numerics;

namespace ClusterJAM.Desktop.Business.Reports;

public sealed record ReportInterval(DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
}

public sealed record ReportMetadata(
    ReportInterval Interval, DateTimeOffset GeneratedAt, DateTimeOffset? LastProcessedAt);

public sealed record CashFlow(
    BigInteger ConfirmedPaymentsCents, BigInteger CompletedRefundsCents, BigInteger NetCashFlowCents,
    long PaymentCount, long RefundCount);

public sealed record DailyCashFlow(DateOnly Date, CashFlow Flow);

public sealed record FinancialReport(ReportMetadata Metadata, CashFlow Totals, IReadOnlyList<DailyCashFlow> Daily);

public sealed record ReportStatusCount(string Status, long Count);

public sealed record OrderCountsReport(
    ReportMetadata Metadata, long TotalOrders, IReadOnlyList<ReportStatusCount> ByStatus);

public sealed record RankedGarment(
    Guid ProductId, string ProductName, string GarmentType, BigInteger Quantity, long PaidOrderCount);

public sealed record GarmentRankingReport(
    ReportMetadata Metadata, int Limit, IReadOnlyList<RankedGarment> Items);
