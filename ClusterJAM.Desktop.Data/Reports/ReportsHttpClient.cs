using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Business.Reports;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Reports;

public sealed class ReportsHttpClient(AuthenticatedApiExecutor api) : IReportsClient
{
    private static readonly string[] SoldStates =
        [OrderStatus.Confirmed, OrderStatus.Production, OrderStatus.Ready, OrderStatus.Delivered];

    public async Task<FinancialReport> GetFinancialAsync(ReportInterval interval,
        CancellationToken cancellationToken = default)
    {
        var dto = await GetAsync<FinancialReportDto>("financial", interval, null, cancellationToken)
            .ConfigureAwait(false);
        var metadata = Metadata(dto.Interval, interval, dto.GeneratedAt, dto.LastEventProcessedAt,
            dto.Consistency, dto.DataScope);
        if (dto.Interval?.Currency != "MXN" || dto.Totals is null || dto.Daily is null
            || dto.Daily.Count != interval.Days
            || dto.Availability is not { OrderMetrics: true, CancelledOrderFiltering: false })
        {
            throw Invalid();
        }
        var daily = dto.Daily.Select((day, index) => MapDay(day, interval.From.AddDays(index))).ToArray();
        return new FinancialReport(metadata, Flow(dto.Totals.ConfirmedPaymentsCents, dto.Totals.CompletedRefundsCents,
            dto.Totals.NetCashFlowCents, dto.Totals.PaymentCount, dto.Totals.RefundCount), daily);
    }

    public async Task<OrderCountsReport> GetOrdersAsync(ReportInterval interval,
        CancellationToken cancellationToken = default)
    {
        var dto = await GetAsync<OrderCountsReportDto>("orders", interval, null, cancellationToken)
            .ConfigureAwait(false);
        var metadata = Metadata(dto.Interval, interval, dto.GeneratedAt, dto.LastOrderProcessedAt,
            dto.Consistency, dto.DataScope);
        if (dto.DateBasis != "orderCreatedAt" || dto.StateBasis != "latestReceivedVersion" || dto.ByStatus is null
            || dto.ByStatus.Count != OrderStatus.All.Count)
        {
            throw Invalid();
        }
        var statuses = new HashSet<string>(StringComparer.Ordinal);
        var rows = dto.ByStatus.Select(row =>
        {
            if (row is null || !OrderStatus.IsValid(row.Status) || !statuses.Add(row.Status!))
            {
                throw Invalid();
            }
            return new ReportStatusCount(row.Status!, Count(row.Count));
        }).ToArray();
        return new OrderCountsReport(metadata, Count(dto.TotalOrders), rows);
    }

    public async Task<GarmentRankingReport> GetGarmentsAsync(ReportInterval interval, int limit,
        CancellationToken cancellationToken = default)
    {
        var dto = await GetAsync<GarmentRankingDto>("garments", interval, limit, cancellationToken)
            .ConfigureAwait(false);
        var metadata = Metadata(dto.Interval, interval, dto.GeneratedAt, dto.LastOrderProcessedAt,
            dto.Consistency, dto.DataScope);
        if (dto.DateBasis != "paymentConfirmedAt" || dto.StateBasis != "latestReceivedVersion"
            || dto.RankingMetric != "netPaidUnits" || dto.CompletedRefunds != "excludedAcrossAllDates"
            || dto.IncludedStatuses is null || dto.IncludedStatuses.Count != SoldStates.Length
            || !SoldStates.All(state => dto.IncludedStatuses.Contains(state, StringComparer.Ordinal))
            || dto.Limit != limit || dto.Items is null || dto.Items.Count > limit)
        {
            throw Invalid();
        }
        var ids = new HashSet<Guid>();
        var rows = dto.Items.Select(row =>
        {
            if (row is null || row.ProductId is null || row.ProductId == Guid.Empty || !ids.Add(row.ProductId.Value)
                || string.IsNullOrWhiteSpace(row.ProductName) || string.IsNullOrWhiteSpace(row.GarmentType)
                || row.PaidOrderCount is not >= 1)
            {
                throw Invalid();
            }
            return new RankedGarment(row.ProductId.Value, row.ProductName, row.GarmentType,
                Integer(row.Quantity), Count(row.PaidOrderCount));
        }).ToArray();
        return new GarmentRankingReport(metadata, limit, rows);
    }

    private async Task<T> GetAsync<T>(string name, ReportInterval interval, int? limit, CancellationToken token)
    {
        var route = $"/api/v1/reports/{name}";
        var query = string.Create(CultureInfo.InvariantCulture,
            $"?from={interval.From:yyyy-MM-dd}&to={interval.To:yyyy-MM-dd}");
        if (limit.HasValue)
        {
            query += string.Create(CultureInfo.InvariantCulture, $"&limit={limit.Value}");
        }
        var response = await api.SendAsync<T>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = route.TrimStart('/') + query,
            RouteTemplate = route,
            ExpectedStatuses = [HttpStatusCode.OK]
        }, token).ConfigureAwait(false);
        return response.Value;
    }

    private static ReportMetadata Metadata(ReportIntervalDto? actual, ReportInterval expected,
        DateTimeOffset? generated, JsonElement processed, string? consistency, string? scope)
    {
        if (actual is null || actual.From != expected.From || actual.To != expected.To
            || actual.TimeZone != ReportValidation.TimeZoneId
            || generated is null || consistency != "eventual" || scope != "receivedEvents")
        {
            throw Invalid();
        }
        DateTimeOffset? last = null;
        if (processed.ValueKind != JsonValueKind.Null)
        {
            if (processed.ValueKind != JsonValueKind.String || !processed.TryGetDateTimeOffset(out var timestamp))
            {
                throw Invalid();
            }
            last = timestamp;
        }
        return new ReportMetadata(expected, generated.Value, last);
    }

    private static DailyCashFlow MapDay(DailyFlowDto? dto, DateOnly expected)
    {
        if (dto is null || dto.Date != expected)
        {
            throw Invalid();
        }
        return new DailyCashFlow(expected, Flow(dto.ConfirmedPaymentsCents, dto.CompletedRefundsCents,
            dto.NetCashFlowCents, dto.PaymentCount, dto.RefundCount));
    }

    private static CashFlow Flow(string? payments, string? refunds, string? net, long? count, long? refundCount) =>
        new(Integer(payments), Integer(refunds), Integer(net, true), Count(count), Count(refundCount));

    private static BigInteger Integer(string? text, bool signed = false)
    {
        var digits = signed && text?.StartsWith("-", StringComparison.Ordinal) == true ? text[1..] : text;
        if (string.IsNullOrEmpty(digits) || !digits.All(character => character is >= '0' and <= '9')
            || !BigInteger.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            throw Invalid();
        }
        return value;
    }

    private static long Count(long? value) =>
        value is >= 0 and <= ReportValidation.MaxSafeCount ? value.Value : throw Invalid();

    private static ApiException Invalid() => new("INVALID_RESPONSE", 200);
}
