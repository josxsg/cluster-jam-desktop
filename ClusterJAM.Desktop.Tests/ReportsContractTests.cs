using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Reports;
using ClusterJAM.Desktop.Data.Http;
using ClusterJAM.Desktop.Data.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class ReportsContractTests
{
    private static readonly ReportInterval Interval = new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2));

    [Theory]
    [InlineData("financial")]
    [InlineData("orders")]
    [InlineData("garments")]
    public async Task GetsRealRoutesWithAuthenticatedExplicitCalendarIntervalAndMetadata(string name)
    {
        HttpDiagnostic? diagnostic = null;
        using var http = Http(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal($"/api/v1/reports/{name}", request.RequestUri!.AbsolutePath);
            Assert.Equal("?from=2026-12-01&to=2026-12-02" + (name == "garments" ? "&limit=25" : ""),
                request.RequestUri.Query);
            Assert.Equal("Bearer admin", request.Headers.Authorization?.ToString());
            Assert.Null(request.Content);
            return Response(FakeReportsClient.Json(name, Interval, 25));
        });
        var client = Client(http, diagnostic: item => diagnostic = item);
        if (name == "financial")
        {
            var report = await client.GetFinancialAsync(Interval);
            Assert.Equal(new BigInteger(-7655), report.Totals.NetCashFlowCents);
            Assert.Equal(2, report.Daily.Count);
            Assert.Equal(BigInteger.Zero, report.Daily[1].Flow.ConfirmedPaymentsCents);
            Assert.Null(report.Metadata.LastProcessedAt);
            Assert.Equal(Interval, report.Metadata.Interval);
        }
        else if (name == "orders")
        {
            var report = await client.GetOrdersAsync(Interval);
            Assert.Equal(6, report.TotalOrders);
            Assert.Equal(6, report.ByStatus.Count);
        }
        else
        {
            var report = await client.GetGarmentsAsync(Interval, 25);
            Assert.Equal(25, report.Limit);
            Assert.Equal(7, Assert.Single(report.Items).Quantity);
            Assert.Equal(3, report.Items[0].PaidOrderCount);
        }
        Assert.Equal($"/api/v1/reports/{name}", diagnostic!.Route);
        Assert.DoesNotContain("2026", diagnostic.Route);
    }

    [Fact]
    public async Task AggregateStringsBeyondInt64AndDecimalRemainExactAndTimestampsArePreserved()
    {
        const string huge = "81000000000000000000000000000001";
        var financial = JsonNode.Parse(FakeReportsClient.Json("financial", Interval))!;
        financial["totals"]!["confirmedPaymentsCents"] = huge;
        financial["totals"]!["completedRefundsCents"] = "0";
        financial["totals"]!["netCashFlowCents"] = huge;
        financial["daily"]![0]!["confirmedPaymentsCents"] = huge;
        financial["daily"]![0]!["completedRefundsCents"] = "0";
        financial["daily"]![0]!["netCashFlowCents"] = huge;
        financial["lastEventProcessedAt"] = "2026-12-09T20:00:00Z";
        var garments = JsonNode.Parse(FakeReportsClient.Json("garments", Interval))!;
        garments["items"]![0]!["quantity"] = huge;
        using var http = Http(request => Response(request.RequestUri!.AbsolutePath.EndsWith("financial",
            StringComparison.Ordinal) ? financial.ToJsonString() : garments.ToJsonString()));
        var client = Client(http);
        var money = await client.GetFinancialAsync(Interval);
        Assert.Equal(BigInteger.Parse(huge, CultureInfo.InvariantCulture), money.Totals.ConfirmedPaymentsCents);
        Assert.Equal(FakeReportsClient.Generated.AddMinutes(-15), money.Metadata.LastProcessedAt);
        var ranking = await client.GetGarmentsAsync(Interval, 10);
        Assert.Equal(money.Totals.ConfirmedPaymentsCents, ranking.Items[0].Quantity);
    }

    [Theory]
    [InlineData("financial", "/interval/from", "\"2026-11-30\"")]
    [InlineData("financial", "/interval/to", "null")]
    [InlineData("financial", "/interval/timeZone", "\"UTC\"")]
    [InlineData("financial", "/interval/currency", "\"USD\"")]
    [InlineData("financial", "/generatedAt", "null")]
    [InlineData("financial", "/lastEventProcessedAt", "123")]
    [InlineData("financial", "/lastEventProcessedAt", "\"not-a-date\"")]
    [InlineData("financial", "/consistency", "\"strong\"")]
    [InlineData("financial", "/dataScope", "\"allHistory\"")]
    [InlineData("financial", "/availability/orderMetrics", "false")]
    [InlineData("financial", "/availability/cancelledOrderFiltering", "true")]
    [InlineData("financial", "/totals", "null")]
    [InlineData("financial", "/totals/confirmedPaymentsCents", "12345")]
    [InlineData("financial", "/totals/confirmedPaymentsCents", "\"-1\"")]
    [InlineData("financial", "/totals/completedRefundsCents", "\"1.2\"")]
    [InlineData("financial", "/totals/netCashFlowCents", "\"+2\"")]
    [InlineData("financial", "/totals/netCashFlowCents", "\"-\"")]
    [InlineData("financial", "/totals/paymentCount", "-1")]
    [InlineData("financial", "/totals/refundCount", "9007199254740992")]
    [InlineData("financial", "/daily", "[]")]
    [InlineData("financial", "/daily/0", "null")]
    [InlineData("financial", "/daily/1/date", "\"2026-12-01\"")]
    [InlineData("orders", "/stateBasis", "\"asOf\"")]
    [InlineData("orders", "/dateBasis", "\"paymentConfirmedAt\"")]
    [InlineData("orders", "/byStatus", "[]")]
    [InlineData("orders", "/byStatus/0", "null")]
    [InlineData("orders", "/byStatus/0/status", "\"unknown\"")]
    [InlineData("orders", "/byStatus/1/status", "\"PENDIENTE_PAGO\"")]
    [InlineData("orders", "/byStatus/0/count", "null")]
    [InlineData("orders", "/totalOrders", "\"6\"")]
    [InlineData("garments", "/dateBasis", "\"orderCreatedAt\"")]
    [InlineData("garments", "/stateBasis", "\"asOf\"")]
    [InlineData("garments", "/rankingMetric", "\"revenue\"")]
    [InlineData("garments", "/completedRefunds", "\"included\"")]
    [InlineData("garments", "/includedStatuses", "[]")]
    [InlineData("garments", "/includedStatuses/0", "\"CANCELADO\"")]
    [InlineData("garments", "/limit", "25")]
    [InlineData("garments", "/items", "null")]
    [InlineData("garments", "/items/0", "null")]
    [InlineData("garments", "/items/0/productId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("garments", "/items/0/productName", "\" \"")]
    [InlineData("garments", "/items/0/garmentType", "null")]
    [InlineData("garments", "/items/0/quantity", "\"١\"")]
    [InlineData("garments", "/items/0/paidOrderCount", "0")]
    public async Task RejectsMalformedForeignOrSemanticallyDifferentResponses(
        string name, string path, string replacement)
    {
        var root = JsonNode.Parse(FakeReportsClient.Json(name, Interval))!;
        var parts = path.TrimStart('/').Split('/');
        var parent = root;
        foreach (var part in parts.SkipLast(1))
        {
            parent = parent is JsonArray ? parent[int.Parse(part, CultureInfo.InvariantCulture)]! : parent[part]!;
        }
        if (parent is JsonArray array)
        {
            array[int.Parse(parts[^1], CultureInfo.InvariantCulture)] = JsonNode.Parse(replacement);
        }
        else
        {
            parent[parts[^1]] = JsonNode.Parse(replacement);
        }
        using var http = Http(_ => Response(root.ToJsonString()));
        var error = await Assert.ThrowsAsync<ApiException>(() => Read(Client(http), name));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task MissingProcessingMetadataAndDuplicateOrExcessRankingRowsAreRejected()
    {
        foreach (var scenario in new[] { "missingStamp", "duplicate", "excess" })
        {
            var node = JsonNode.Parse(FakeReportsClient.Json("garments", Interval,
                scenario == "excess" ? 1 : 10))!.AsObject();
            if (scenario == "missingStamp")
            {
                node.Remove("lastOrderProcessedAt");
            }
            else
            {
                node["items"]!.AsArray().Add(node["items"]![0]!.DeepClone());
                if (scenario == "duplicate")
                {
                    node["limit"] = 10;
                }
            }
            using var http = Http(_ => Response(node.ToJsonString()));
            await Assert.ThrowsAsync<ApiException>(() => Client(http).GetGarmentsAsync(Interval,
                scenario == "excess" ? 1 : 10));
        }
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(422)]
    [InlineData(503)]
    public async Task ReportsProblemDetailsWithoutCodePreservesHttpStatusAndTrace(int status)
    {
        using var http = Http(_ =>
        {
            var response = Response($$"""{"status":{{status}},"traceId":"trace-reports"}""",
                (HttpStatusCode)status);
            response.Content.Headers.ContentType = new("application/problem+json");
            return response;
        });
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http).GetFinancialAsync(Interval));
        Assert.Equal(status, error.Status);
        Assert.Equal($"HTTP_{status}", error.Code);
        Assert.Equal("trace-reports", error.TraceId);
    }

    [Fact]
    public async Task AuthenticatedReadRenewsOnceAndEmptyRankingStaysValid()
    {
        var calls = 0;
        var tokens = new Tokens();
        var empty = JsonNode.Parse(FakeReportsClient.Json("garments", Interval))!;
        empty["items"] = new JsonArray();
        using var http = Http(request =>
        {
            calls++;
            if (calls == 1)
            {
                return Response("{}", HttpStatusCode.Unauthorized);
            }
            Assert.Equal("renewed", request.Headers.Authorization?.Parameter);
            return Response(empty.ToJsonString());
        });
        var ranking = await Client(http, tokens).GetGarmentsAsync(Interval, 10);
        Assert.Empty(ranking.Items);
        Assert.Equal(1, tokens.Refreshes);
    }

    private static async Task Read(ReportsHttpClient client, string name)
    {
        if (name == "financial")
        {
            await client.GetFinancialAsync(Interval);
        }
        else if (name == "orders")
        {
            await client.GetOrdersAsync(Interval);
        }
        else
        {
            await client.GetGarmentsAsync(Interval, 10);
        }
    }

    private static HttpResponseMessage Response(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static HttpClient Http(Func<HttpRequestMessage, HttpResponseMessage> handler) =>
        new(new Handler(handler))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

    private static ReportsHttpClient Client(HttpClient http, Tokens? tokens = null,
        Action<HttpDiagnostic>? diagnostic = null) =>
        new(new AuthenticatedApiExecutor(new ApiHttpTransport(http, diagnostics: diagnostic), tokens ?? new Tokens()));

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(handler(request));
    }

    private sealed class Tokens : ISessionTokenProvider
    {
        public int Refreshes
        {
            get; private set;
        }
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("admin");
        public Task<string> RefreshAccessTokenAsync(string failed, CancellationToken cancellationToken = default)
        {
            Refreshes++;
            return Task.FromResult("renewed");
        }
    }
}
