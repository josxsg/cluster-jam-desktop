using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Data.Http;
using ClusterJAM.Desktop.Data.Orders;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class OrdersContractTests
{
    private static readonly Guid OrderId = FakeOrdersClient.OrderId;

    [Theory]
    [InlineData("listOrders", "get", "/api/v1/admin/orders", 200)]
    [InlineData("getOrder", "get", "/api/v1/admin/orders/{orderId}", 200)]
    public async Task AdminOrdersReadOperationsMatchPinnedOpenApi(
        string scenario,
        string method,
        string openApiPath,
        int status)
    {
        using var spec = LoadSpec();
        var root = spec.RootElement;
        var operation = root.GetProperty("paths").GetProperty(openApiPath).GetProperty(method);

        Assert.StartsWith("/api/v1/admin/orders", openApiPath, StringComparison.Ordinal);
        Assert.True(operation.TryGetProperty("security", out var security)
            && security.EnumerateArray().Any(item => item.TryGetProperty("bearerAuth", out _)));
        Assert.True(operation.GetProperty("responses").TryGetProperty(status.ToString(), out _));

        HttpDiagnostic? recordedDiagnostic = null;
        var handler = new DelegateHandler((request, _) =>
        {
            Assert.Equal(method, request.Method.Method.ToLowerInvariant());
            Assert.Equal(ExpandPath(openApiPath), request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer admin-access-token", request.Headers.Authorization?.ToString());
            Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$",
                request.Headers.GetValues("traceparent").Single());

            if (scenario == "listOrders")
            {
                Assert.Equal("?page=1&size=25&status=CONFIRMADO", request.RequestUri.Query);
            }

            return Task.FromResult(BuildResponse(scenario));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var transport = new ApiHttpTransport(http, diagnostics: diagnostic => recordedDiagnostic = diagnostic);
        var executor = new AuthenticatedApiExecutor(transport, new StaticTokenProvider("admin-access-token"));
        var client = new OrdersHttpClient(executor);

        if (scenario == "listOrders")
        {
            var page = await client.ListOrdersAsync(OrderStatus.Confirmed, page: 1, size: 25);
            Assert.Equal(1, page.Page);
            Assert.Equal(25, page.Size);
            Assert.Equal(42, page.Total);
            Assert.Equal(2, page.TotalPages);
            Assert.True(page.HasPreviousPage);
            Assert.False(page.HasNextPage);
            var summary = Assert.Single(page.Items);
            Assert.Equal(OrderId, summary.OrderId);
            Assert.Equal("JAM-000124", summary.Folio);
            Assert.Equal(OrderStatus.Confirmed, summary.Status);
            Assert.Equal(58000, summary.TotalCents);
            Assert.Equal("MXN", summary.Currency);
            Assert.True(summary.ProductionPending);
        }
        else
        {
            var resource = await client.GetOrderAsync(OrderId);
            Assert.Equal("\"order-v6\"", resource.ETag);
            var order = resource.Value;
            Assert.Equal(OrderId, order.OrderId);
            Assert.Equal("JAM-000125", order.Folio);
            Assert.Equal(OrderStatus.Ready, order.Status);
            Assert.Equal("CONFIRMADO", order.PaymentStatus);
            Assert.Equal(OrderDeliveryMode.Shipping, order.Delivery.Mode);
            Assert.Equal(10000, order.Delivery.ShippingCents);
            Assert.NotNull(order.Delivery.Address);
            Assert.Equal("Av. Xalapa", order.Delivery.Address!.Street);
            Assert.NotNull(order.Shipment);
            Assert.Equal(OrderShipmentState.Dispatched, order.Shipment!.State);
            Assert.Equal("Estafeta", order.Shipment.Carrier);
            Assert.Equal("EST-998877", order.Shipment.TrackingNumber);
            var line = Assert.Single(order.Lines);
            Assert.Equal("Playera Core", line.ProductName);
            Assert.Equal(2, line.Quantity);
            Assert.Equal(22000, line.BaseUnitPriceCents);
            Assert.Equal(7000, line.CustomizationUnitPriceCents);
            Assert.Equal(58000, line.LineTotalCents);
        }

        Assert.NotNull(recordedDiagnostic);
        Assert.Equal(openApiPath, recordedDiagnostic!.Route);
    }

    [Fact]
    public async Task ListOrdersOmitsStatusQueryWhenUnfiltered()
    {
        string? observedQuery = null;
        using var http = new HttpClient(new DelegateHandler((request, _) =>
        {
            observedQuery = request.RequestUri!.Query;
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """
                {
                    "orders": [],
                    "page": 0,
                    "size": 20,
                    "total": 0
                }
                """));
        }))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var result = await client.ListOrdersAsync();
        Assert.Equal("?page=0&size=20", observedQuery);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalPages);
        Assert.False(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public async Task GetOrderThrowsInvalidResponseWhenETagHeaderIsMissing()
    {
        using var http = new HttpClient(new DelegateHandler((_, _) =>
            Task.FromResult(BuildResponse("getOrder", includeETag: false))))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetOrderAsync(OrderId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
        Assert.Equal(200, error.Status);
    }

    [Theory]
    [InlineData("""{"page":0,"size":20,"total":0}""")]
    [InlineData("""{"orders":[],"page":-1,"size":20,"total":0}""")]
    [InlineData("""{"orders":[],"page":0,"size":0,"total":0}""")]
    [InlineData("""{"orders":[],"page":0,"size":20,"total":-1}""")]
    [InlineData("""{"orders":[{"orderId":"00000000-0000-0000-0000-000000000000","folio":"F-1","status":"CONFIRMADO","totalCents":100,"currency":"MXN","createdAt":"2026-12-01T10:00:00Z","version":1,"productionPending":false}],"page":0,"size":20,"total":1}""")]
    [InlineData("""{"orders":[{"orderId":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","folio":" ","status":"CONFIRMADO","totalCents":100,"currency":"MXN","createdAt":"2026-12-01T10:00:00Z","version":1,"productionPending":false}],"page":0,"size":20,"total":1}""")]
    [InlineData("""{"orders":[{"orderId":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","folio":"F-1","status":"CONFIRMADO","totalCents":100,"currency":"MXN","version":1,"productionPending":false}],"page":0,"size":20,"total":1}""")]
    public async Task ListOrdersThrowsInvalidResponseWhenRequiredFieldsAreMissingOrInvalid(string payload)
    {
        using var http = new HttpClient(new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, payload))))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.ListOrdersAsync());
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task GetOrderDeserializesPickupOrderWithNullableOptionalFields()
    {
        var response = JsonResponse(HttpStatusCode.OK, $$"""
            {
                "orderId": "{{OrderId:D}}",
                "folio": "JAM-000200",
                "status": "PENDIENTE_PAGO",
                "paymentStatus": null,
                "sagaStep": "RESERVADO",
                "cancellationPending": false,
                "productionPending": false,
                "version": 1,
                "merchandiseCents": 22000,
                "totalCents": 22000,
                "currency": "MXN",
                "createdAt": "2026-12-05T10:00:00Z",
                "contact": {
                    "name": "María Pérez",
                    "phone": "2280000000",
                    "email": "maria@example.com"
                },
                "delivery": {
                    "mode": "RECOLECCION",
                    "shippingCents": 0,
                    "address": null
                },
                "production": null,
                "shipment": null,
                "paymentId": null,
                "lines": [
                    {
                        "lineId": "{{FakeOrdersClient.LineId:D}}",
                        "productId": "{{FakeOrdersClient.ProductId:D}}",
                        "variantId": "{{FakeOrdersClient.VariantId:D}}",
                        "sourceDesignId": null,
                        "frozenDesignId": null,
                        "designVersion": null,
                        "productName": "Playera Básica",
                        "type": "Playera",
                        "size": "S",
                        "color": "Negro",
                        "quantity": 1,
                        "baseUnitPriceCents": 22000,
                        "customizationUnitPriceCents": 0,
                        "lineTotalCents": 22000
                    }
                ]
            }
            """);
        response.Headers.ETag = new EntityTagHeaderValue("\"order-v1\"");

        using var http = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(response)))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var resource = await client.GetOrderAsync(OrderId);
        Assert.Equal("\"order-v1\"", resource.ETag);
        Assert.Null(resource.Value.PaymentStatus);
        Assert.Null(resource.Value.Delivery.Address);
        Assert.Null(resource.Value.Shipment);
        Assert.Null(resource.Value.Production.RequestedAt);
        Assert.Single(resource.Value.Lines);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "BAD_REQUEST")]
    [InlineData(HttpStatusCode.Forbidden, "FORBIDDEN")]
    [InlineData(HttpStatusCode.NotFound, "NOT_FOUND")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "SERVICE_UNAVAILABLE")]
    public async Task OrdersErrorResponsesPreserveProblemDetailsCodeAndTrace(HttpStatusCode status, string code)
    {
        using var http = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent($$"""
                {
                    "type": "about:blank",
                    "title": "Error",
                    "status": {{(int)status}},
                    "detail": "Failure",
                    "code": "{{code}}",
                    "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
                }
                """, Encoding.UTF8, "application/problem+json")
        })))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetOrderAsync(OrderId));
        Assert.Equal(code, error.Code);
        Assert.Equal((int)status, error.Status);
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", error.TraceId);
    }

    [Fact]
    public async Task UnauthorizedOrdersRequestRefreshesTokenOnceAndRetries()
    {
        var seenTokens = new List<string?>();
        using var http = new HttpClient(new DelegateHandler((request, _) =>
        {
            var token = request.Headers.Authorization?.Parameter;
            seenTokens.Add(token);
            if (token == "expired-token")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent("""{"code":"UNAUTHORIZED"}""",
                        Encoding.UTF8, "application/problem+json")
                });
            }
            return Task.FromResult(BuildResponse("listOrders"));
        }))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

        var tokens = new RefreshingTokenProvider("expired-token", "fresh-token");
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(new ApiHttpTransport(http), tokens));

        var page = await client.ListOrdersAsync(OrderStatus.Confirmed, page: 1, size: 25);

        Assert.Single(page.Items);
        Assert.Equal(["expired-token", "fresh-token"], seenTokens);
        Assert.Equal(1, tokens.RefreshCount);
    }

    private static JsonDocument LoadSpec()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Contracts", "orders.v1.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static string ExpandPath(string openApiPath) =>
        openApiPath.Replace("{orderId}", OrderId.ToString("D"), StringComparison.Ordinal);

    private static HttpResponseMessage BuildResponse(string scenario, bool includeETag = true)
    {
        if (scenario == "listOrders")
        {
            return JsonResponse(HttpStatusCode.OK, $$"""
                {
                    "orders": [
                        {
                            "orderId": "{{OrderId:D}}",
                            "folio": "JAM-000124",
                            "status": "CONFIRMADO",
                            "totalCents": 58000,
                            "currency": "MXN",
                            "createdAt": "2026-12-01T15:30:00Z",
                            "version": 3,
                            "productionPending": true
                        }
                    ],
                    "page": 1,
                    "size": 25,
                    "total": 42
                }
                """);
        }

        var response = JsonResponse(HttpStatusCode.OK, $$"""
            {
                "orderId": "{{OrderId:D}}",
                "folio": "JAM-000125",
                "status": "LISTO",
                "paymentStatus": "CONFIRMADO",
                "sagaStep": "COMPLETADA",
                "cancellationPending": false,
                "productionPending": false,
                "version": 6,
                "merchandiseCents": 58000,
                "totalCents": 68000,
                "currency": "MXN",
                "createdAt": "2026-12-02T18:00:00Z",
                "contact": {
                    "name": "Carlos Ruiz",
                    "phone": "2289876543",
                    "email": "carlos@example.com"
                },
                "delivery": {
                    "mode": "ENVIO",
                    "shippingCents": 10000,
                    "address": {
                        "addressId": "{{FakeOrdersClient.AddressId:D}}",
                        "recipient": "Carlos Ruiz",
                        "street": "Av. Xalapa",
                        "exteriorNumber": "120",
                        "interiorNumber": "3B",
                        "neighborhood": "Centro",
                        "municipality": "Xalapa",
                        "state": "Veracruz",
                        "postalCode": "91000",
                        "country": "MX",
                        "revision": "rev-1"
                    }
                },
                "production": {
                    "requestedAt": "2026-12-02T19:00:00Z",
                    "startedAt": "2026-12-02T19:05:00Z",
                    "readyAt": "2026-12-03T12:00:00Z",
                    "deliveredAt": null
                },
                "shipment": {
                    "state": "ENVIADO",
                    "carrier": "Estafeta",
                    "trackingNumber": "EST-998877",
                    "dispatchedAt": "2026-12-03T16:00:00Z",
                    "deliveredAt": null
                },
                "paymentId": "eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee",
                "lines": [
                    {
                        "lineId": "{{FakeOrdersClient.LineId:D}}",
                        "productId": "{{FakeOrdersClient.ProductId:D}}",
                        "variantId": "{{FakeOrdersClient.VariantId:D}}",
                        "sourceDesignId": "99999999-9999-4999-8999-999999999991",
                        "frozenDesignId": "99999999-9999-4999-8999-999999999992",
                        "designVersion": 2,
                        "productName": "Playera Core",
                        "type": "Playera",
                        "size": "M",
                        "color": "Blanco",
                        "quantity": 2,
                        "baseUnitPriceCents": 22000,
                        "customizationUnitPriceCents": 7000,
                        "lineTotalCents": 58000
                    }
                ]
            }
            """);
        if (includeETag)
        {
            response.Headers.ETag = new EntityTagHeaderValue("\"order-v6\"");
        }
        return response;
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class DelegateHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    private sealed class StaticTokenProvider(string accessToken) : ISessionTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(accessToken);

        public Task<string> RefreshAccessTokenAsync(string failedAccessToken,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(accessToken);
    }

    private sealed class RefreshingTokenProvider(string initialToken, string refreshedToken) : ISessionTokenProvider
    {
        private string _current = initialToken;

        public int RefreshCount
        {
            get; private set;
        }

        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_current);

        public Task<string> RefreshAccessTokenAsync(string failedAccessToken,
            CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            _current = refreshedToken;
            return Task.FromResult(_current);
        }
    }
}
