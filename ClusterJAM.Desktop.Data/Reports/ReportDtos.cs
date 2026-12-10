using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClusterJAM.Desktop.Data.Reports;

internal sealed record ReportIntervalDto(DateOnly? From, DateOnly? To, string? TimeZone, string? Currency);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record CashFlowDto(
    string? ConfirmedPaymentsCents, string? CompletedRefundsCents, string? NetCashFlowCents,
    long? PaymentCount, long? RefundCount);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record DailyFlowDto(
    DateOnly? Date, string? ConfirmedPaymentsCents, string? CompletedRefundsCents, string? NetCashFlowCents,
    long? PaymentCount, long? RefundCount);

internal sealed record ReportAvailabilityDto(bool? OrderMetrics, bool? CancelledOrderFiltering);

internal sealed record FinancialReportDto(
    ReportIntervalDto? Interval, CashFlowDto? Totals, IReadOnlyList<DailyFlowDto>? Daily,
    DateTimeOffset? GeneratedAt, JsonElement LastEventProcessedAt, string? Consistency, string? DataScope,
    ReportAvailabilityDto? Availability);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record StatusCountDto(string? Status, long? Count);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record OrderCountsReportDto(
    ReportIntervalDto? Interval, DateTimeOffset? GeneratedAt, JsonElement LastOrderProcessedAt,
    string? StateBasis, string? Consistency, string? DataScope, string? DateBasis, long? TotalOrders,
    IReadOnlyList<StatusCountDto>? ByStatus);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record RankedGarmentDto(
    Guid? ProductId, string? ProductName, string? GarmentType, string? Quantity, long? PaidOrderCount);

[JsonNumberHandling(JsonNumberHandling.Strict)]
internal sealed record GarmentRankingDto(
    ReportIntervalDto? Interval, DateTimeOffset? GeneratedAt, JsonElement LastOrderProcessedAt,
    string? StateBasis, string? Consistency, string? DataScope, string? DateBasis, string? RankingMetric,
    IReadOnlyList<string>? IncludedStatuses, string? CompletedRefunds, int? Limit,
    IReadOnlyList<RankedGarmentDto>? Items);
