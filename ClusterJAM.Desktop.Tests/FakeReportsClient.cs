using System.Globalization;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakeReportsClient : IReportsClient
{
    public static readonly DateTimeOffset Generated = DateTimeOffset.Parse("2026-12-09T20:15:00Z",
        CultureInfo.InvariantCulture);
    public static readonly Guid ProductId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public Func<ReportInterval, CancellationToken, Task<FinancialReport>>? FinancialHandler
    {
        get; set;
    }
    public Func<ReportInterval, CancellationToken, Task<OrderCountsReport>>? OrdersHandler
    {
        get; set;
    }
    public Func<ReportInterval, int, CancellationToken, Task<GarmentRankingReport>>? GarmentsHandler
    {
        get; set;
    }
    public List<(string Name, ReportInterval Interval, int? Limit)> Requests { get; } = [];

    public Task<FinancialReport> GetFinancialAsync(ReportInterval interval,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(("financial", interval, null));
        return FinancialHandler?.Invoke(interval, cancellationToken) ?? Task.FromResult(Financial(interval));
    }

    public Task<OrderCountsReport> GetOrdersAsync(ReportInterval interval,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(("orders", interval, null));
        return OrdersHandler?.Invoke(interval, cancellationToken) ?? Task.FromResult(Orders(interval));
    }

    public Task<GarmentRankingReport> GetGarmentsAsync(ReportInterval interval, int limit,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(("garments", interval, limit));
        return GarmentsHandler?.Invoke(interval, limit, cancellationToken)
            ?? Task.FromResult(Garments(interval, limit));
    }

    public static ReportMetadata Metadata(ReportInterval interval) =>
        new(interval, Generated, Generated.AddMinutes(-5));

    public static FinancialReport Financial(ReportInterval interval, bool empty = false)
    {
        var totals = empty ? new CashFlow(0, 0, 0, 0, 0) : new CashFlow(12345, 20000, -7655, 2, 1);
        return new FinancialReport(Metadata(interval), totals, Enumerable.Range(0, interval.Days)
            .Select(index => new DailyCashFlow(interval.From.AddDays(index),
                index == 0 ? totals : new CashFlow(0, 0, 0, 0, 0))).ToArray());
    }

    public static OrderCountsReport Orders(ReportInterval interval, bool empty = false) =>
        new(Metadata(interval), empty ? 0 : 6, OrderStatus.All.Select(status =>
            new ReportStatusCount(status, empty ? 0 : 1)).ToArray());

    public static GarmentRankingReport Garments(ReportInterval interval, int limit, bool empty = false) =>
        new(Metadata(interval), limit, empty ? [] : [new RankedGarment(ProductId, "Playera histórica",
            "Playera", 7, 3)]);

    // Test fixtures mirror the reviewed TypeScript DTOs; they are not an exported OpenAPI snapshot.
    public static string Json(string name, ReportInterval interval, int limit = 10)
    {
        var root = new Dictionary<string, object?>
        {
            ["interval"] = new Dictionary<string, object?>
            {
                ["from"] = interval.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["to"] = interval.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["timeZone"] = ReportValidation.TimeZoneId
            },
            ["generatedAt"] = Generated,
            ["consistency"] = "eventual",
            ["dataScope"] = "receivedEvents"
        };
        if (name == "financial")
        {
            ((Dictionary<string, object?>)root["interval"]!)["currency"] = "MXN";
            root["lastEventProcessedAt"] = null;
            root["totals"] = new
            {
                confirmedPaymentsCents = "12345",
                completedRefundsCents = "20000",
                netCashFlowCents = "-7655",
                paymentCount = 2,
                refundCount = 1
            };
            root["daily"] = Enumerable.Range(0, interval.Days).Select(index => new
            {
                date = interval.From.AddDays(index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                confirmedPaymentsCents = index == 0 ? "12345" : "0",
                completedRefundsCents = index == 0 ? "20000" : "0",
                netCashFlowCents = index == 0 ? "-7655" : "0",
                paymentCount = index == 0 ? 2 : 0,
                refundCount = index == 0 ? 1 : 0
            }).ToArray();
            root["availability"] = new
            {
                orderMetrics = true,
                cancelledOrderFiltering = false
            };
        }
        else
        {
            root["lastOrderProcessedAt"] = null;
            root["stateBasis"] = "latestReceivedVersion";
            if (name == "orders")
            {
                root["dateBasis"] = "orderCreatedAt";
                root["totalOrders"] = 6;
                root["byStatus"] = OrderStatus.All.Select(status => new { status, count = 1 }).ToArray();
            }
            else
            {
                root["dateBasis"] = "paymentConfirmedAt";
                root["rankingMetric"] = "netPaidUnits";
                root["includedStatuses"] = new[] { OrderStatus.Confirmed, OrderStatus.Production,
                    OrderStatus.Ready, OrderStatus.Delivered };
                root["completedRefunds"] = "excludedAcrossAllDates";
                root["limit"] = limit;
                root["items"] = new[] { new { productId = ProductId, productName = "Playera histórica",
                    garmentType = "Playera", quantity = "7", paidOrderCount = 3 } };
            }
        }
        return JsonSerializer.Serialize(root);
    }
}

internal sealed class FixedReportTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
