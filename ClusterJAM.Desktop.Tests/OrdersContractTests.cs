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
    [InlineData("getManufacturing", "get", "/api/v1/admin/orders/{orderId}/lines/{lineId}/manufacturing", 200)]
    [InlineData("getArtifactDownload", "get", "/api/v1/admin/orders/{orderId}/lines/{lineId}/artifacts/{artifactId}/download", 200)]
    [InlineData("requestProduction", "patch", "/api/v1/admin/orders/{orderId}/status", 202)]
    [InlineData("markReady", "patch", "/api/v1/admin/orders/{orderId}/status", 200)]
    [InlineData("dispatchShipment", "post", "/api/v1/admin/orders/{orderId}/shipment", 200)]
    [InlineData("confirmDelivery", "post", "/api/v1/admin/orders/{orderId}/shipment/delivery", 200)]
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
        var handler = new DelegateHandler(async (request, token) =>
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
            else if (scenario is "requestProduction" or "markReady" or "dispatchShipment" or "confirmDelivery")
            {
                Assert.Equal("\"order-v5\"", request.Headers.GetValues("If-Match").Single());
                var bodyText = await request.Content!.ReadAsStringAsync(token);
                using var doc = JsonDocument.Parse(bodyText);
                if (scenario == "requestProduction")
                {
                    Assert.Equal("PRODUCCION", doc.RootElement.GetProperty("status").GetString());
                }
                else if (scenario == "markReady")
                {
                    Assert.Equal("LISTO", doc.RootElement.GetProperty("status").GetString());
                }
                else if (scenario == "dispatchShipment")
                {
                    Assert.Equal("Estafeta", doc.RootElement.GetProperty("carrier").GetString());
                    Assert.Equal("EST-998877", doc.RootElement.GetProperty("trackingNumber").GetString());
                }
                else
                {
                    Assert.Empty(doc.RootElement.EnumerateObject());
                }
            }

            return BuildResponse(scenario);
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
        else if (scenario == "getOrder")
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
        else if (scenario == "getManufacturing")
        {
            var manifest = await client.GetLineManufacturingAsync(OrderId, FakeOrdersClient.LineId);
            Assert.Equal(OrderId, manifest.OrderId);
            Assert.Equal(FakeOrdersClient.LineId, manifest.LineId);
            Assert.Equal(FakeOrdersClient.DesignId, manifest.DesignId);
            Assert.Equal(2, manifest.DesignVersion);
            var app = Assert.Single(manifest.Applications);
            Assert.Equal(ManufacturingFace.Front, app.Face);
            Assert.Equal("pecho-centro", app.ZoneCode);
            Assert.Equal(80.5m, app.XMm);
            Assert.Equal(200m, app.WidthMm);
            Assert.Equal(-15.5m, app.RotationDegrees);
            Assert.Equal(180.5m, app.CenterXMm);
            Assert.Equal(200m, app.CenterYMm);
            var original = Assert.Single(manifest.Originals);
            Assert.Equal(FakeOrdersClient.OriginalArtifactId, original.ArtifactId);
            Assert.Equal("image/png", original.MimeType);
            var preview = Assert.Single(manifest.Previews);
            Assert.Equal(FakeOrdersClient.PreviewArtifactId, preview.ArtifactId);
            Assert.Equal(ManufacturingFace.Front, preview.Face);
        }
        else if (scenario == "getArtifactDownload")
        {
            var download = await client.GetArtifactDownloadAsync(
                OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId);
            Assert.Equal(FakeOrdersClient.OriginalArtifactId, download.ArtifactId);
            Assert.Equal(Uri.UriSchemeHttps, download.DownloadUrl.Scheme);
            Assert.DoesNotContain("secret-token", download.ToString(), StringComparison.Ordinal);
            Assert.Contains("[redacted]", download.ToString(), StringComparison.Ordinal);
        }
        else if (scenario == "requestProduction")
        {
            var result = await client.ChangeOrderStatusAsync(OrderId, "\"order-v5\"", OrderStatus.Production);
            Assert.True(result.AcceptedPending);
            Assert.Equal("\"order-v6\"", result.ETag);
            Assert.Equal(OrderId, result.Order.OrderId);
        }
        else if (scenario == "markReady")
        {
            var result = await client.ChangeOrderStatusAsync(OrderId, "\"order-v5\"", OrderStatus.Ready);
            Assert.False(result.AcceptedPending);
            Assert.Equal("\"order-v6\"", result.ETag);
            Assert.Equal(OrderStatus.Ready, result.Order.Status);
        }
        else if (scenario == "dispatchShipment")
        {
            var result = await client.DispatchShipmentAsync(
                OrderId, "\"order-v5\"", new ShipmentDispatchInput("Estafeta", "EST-998877"));
            Assert.Equal("\"order-v6\"", result.ETag);
            Assert.Equal(OrderShipmentState.Dispatched, result.Value.Shipment?.State);
        }
        else
        {
            var result = await client.ConfirmShipmentDeliveryAsync(OrderId, "\"order-v5\"");
            Assert.Equal("\"order-v6\"", result.ETag);
            Assert.Equal(OrderId, result.Value.OrderId);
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

    [Theory]
    [InlineData("http://storage.example/file.png")]
    [InlineData("https://user:pass@storage.example/file.png")]
    [InlineData("https://storage.example/file.png#fragment")]
    [InlineData("/relative/path.png")]
    public async Task ArtifactDownloadRejectsUnsafeDownloadUrls(string invalidUrl)
    {
        using var http = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, $$"""
            {
                "artifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                "downloadUrl": "{{invalidUrl}}",
                "expiresAt": "2026-12-10T10:00:00Z"
            }
            """))))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.GetArtifactDownloadAsync(OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task SignedArtifactDownloadNeverSendsBearerTokenToStorageOrLogsSignedUrl()
    {
        var diagnostics = new List<HttpDiagnostic>();
        AuthenticationHeaderValue? storageAuthorization = new AuthenticationHeaderValue("Bearer", "should-be-cleared");

        using var apiHttp = new HttpClient(new DelegateHandler((request, _) =>
        {
            Assert.Equal("Bearer admin-access-token", request.Headers.Authorization?.ToString());
            return Task.FromResult(BuildResponse("getArtifactDownload"));
        }))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

        using var mediaHttp = new HttpClient(new DelegateHandler((request, _) =>
        {
            storageAuthorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(FakeMediaDownloader.MinimalValidPng)
            });
        }));

        var ordersClient = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(apiHttp, diagnostics: diagnostics.Add),
            new StaticTokenProvider("admin-access-token")));
        var mediaClient = new SignedMediaHttpClient(mediaHttp, diagnostics.Add);
        var service = new OrdersService(ordersClient, mediaClient);

        var bytes = await service.DownloadArtifactAsync(
            OrderId, FakeOrdersClient.LineId, FakeOrdersClient.OriginalArtifactId);

        Assert.Equal(FakeMediaDownloader.MinimalValidPng, bytes);
        Assert.Null(storageAuthorization);
        Assert.Equal(2, diagnostics.Count);
        Assert.Equal("/api/v1/admin/orders/{orderId}/lines/{lineId}/artifacts/{artifactId}/download", diagnostics[0].Route);
        Assert.Equal("/storage/signed-media", diagnostics[1].Route);
        Assert.DoesNotContain(diagnostics, d => d.Route.Contains("secret-token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FulfillmentMutationsNeverAutoRetryOnUnauthorized()
    {
        var callCount = 0;
        using var http = new HttpClient(new DelegateHandler((_, _) =>
        {
            callCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("""{"code":"UNAUTHORIZED"}""",
                    Encoding.UTF8, "application/problem+json")
            });
        }))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

        var tokens = new RefreshingTokenProvider("expired-token", "fresh-token");
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(new ApiHttpTransport(http), tokens));

        await Assert.ThrowsAsync<ApiException>(() =>
            client.ChangeOrderStatusAsync(OrderId, "\"order-v5\"", OrderStatus.Ready));
        await Assert.ThrowsAsync<ApiException>(() =>
            client.DispatchShipmentAsync(OrderId, "\"order-v5\"", new ShipmentDispatchInput("DHL", "DHL-123")));
        await Assert.ThrowsAsync<ApiException>(() =>
            client.ConfirmShipmentDeliveryAsync(OrderId, "\"order-v5\""));

        Assert.Equal(3, callCount);
        Assert.Equal(0, tokens.RefreshCount);
    }

    [Theory]
    [InlineData("omitted", 0.0)]
    [InlineData("null", 0.0)]
    [InlineData("12.25", 12.25)]
    [InlineData("-15", -15.0)]
    [InlineData("180", 180.0)]
    [InlineData("-180", -180.0)]
    public async Task ManufacturingDeserializesRotationAndDefaultsHistoricalRecordsToZeroDegrees(
        string rotationToken,
        double expectedDegrees)
    {
        var rotationField = rotationToken == "omitted"
            ? ""
            : $", \"rotationDegrees\": {rotationToken}";
        var json = $$"""
            {
                "orderId": "{{OrderId:D}}",
                "lineId": "{{FakeOrdersClient.LineId:D}}",
                "designId": "{{FakeOrdersClient.DesignId:D}}",
                "designVersion": 2,
                "designRevision": "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
                "previews": [],
                "originals": [
                    {
                        "artifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                        "mimeType": "image/png",
                        "sizeBytes": 102400,
                        "widthPx": 1000,
                        "heightPx": 800
                    }
                ],
                "applications": [
                    {
                        "applicationId": "{{FakeOrdersClient.ApplicationId:D}}",
                        "face": "ESPALDA",
                        "zoneCode": "back-large",
                        "xMm": 190,
                        "yMm": 370,
                        "widthMm": 120,
                        "heightMm": 96,
                        "originalArtifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}"{{rotationField}}
                    }
                ]
            }
            """;

        using var http = new HttpClient(new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, json))))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var manifest = await client.GetLineManufacturingAsync(OrderId, FakeOrdersClient.LineId);
        var app = Assert.Single(manifest.Applications);
        Assert.Equal(ManufacturingFace.Back, app.Face);
        Assert.Equal("back-large", app.ZoneCode);
        Assert.Equal(190m, app.XMm);
        Assert.Equal(370m, app.YMm);
        Assert.Equal(120m, app.WidthMm);
        Assert.Equal(96m, app.HeightMm);
        Assert.Equal(250m, app.CenterXMm);
        Assert.Equal(418m, app.CenterYMm);
        Assert.Equal((decimal)expectedDegrees, app.RotationDegrees);
    }

    [Theory]
    [InlineData("180.001")]
    [InlineData("-180.5")]
    [InlineData("360")]
    public async Task ManufacturingRejectsOutOfRangeRotationDegrees(string invalidRotation)
    {
        var json = $$"""
            {
                "orderId": "{{OrderId:D}}",
                "lineId": "{{FakeOrdersClient.LineId:D}}",
                "designId": "{{FakeOrdersClient.DesignId:D}}",
                "designVersion": 2,
                "designRevision": "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
                "previews": [],
                "originals": [],
                "applications": [
                    {
                        "applicationId": "{{FakeOrdersClient.ApplicationId:D}}",
                        "face": "FRENTE",
                        "zoneCode": "front-lower",
                        "xMm": 190,
                        "yMm": 370,
                        "widthMm": 120,
                        "heightMm": 120,
                        "originalArtifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                        "rotationDegrees": {{invalidRotation}}
                    }
                ]
            }
            """;

        using var http = new HttpClient(new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, json))))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.GetLineManufacturingAsync(OrderId, FakeOrdersClient.LineId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task ListAndDetailDeserializeOptionalCancellationReasonAndStayBackwardsCompatible()
    {
        var secondId = FakeOrdersClient.SecondOrderId;
        var listPayload = $$"""
            {
                "orders": [
                    {
                        "orderId": "{{OrderId:D}}",
                        "folio": "JAM-000301",
                        "status": "CANCELADO",
                        "totalCents": 22000,
                        "currency": "MXN",
                        "createdAt": "2026-12-10T10:00:00Z",
                        "version": 2,
                        "productionPending": false,
                        "cancellationReason": "OUT_OF_STOCK"
                    },
                    {
                        "orderId": "{{secondId:D}}",
                        "folio": "JAM-000302",
                        "status": "CONFIRMADO",
                        "totalCents": 25000,
                        "currency": "MXN",
                        "createdAt": "2026-12-10T11:00:00Z",
                        "version": 3,
                        "productionPending": false
                    }
                ],
                "page": 0,
                "size": 20,
                "total": 2
            }
            """;

        var detailResponse = JsonResponse(HttpStatusCode.OK, $$"""
            {
                "orderId": "{{OrderId:D}}",
                "folio": "JAM-000301",
                "status": "CANCELADO",
                "paymentStatus": null,
                "sagaStep": "COMPENSADA",
                "cancellationPending": false,
                "productionPending": false,
                "version": 2,
                "merchandiseCents": 22000,
                "totalCents": 22000,
                "currency": "MXN",
                "createdAt": "2026-12-10T10:00:00Z",
                "cancellationReason": "OUT_OF_STOCK",
                "contact": {
                    "name": "Ana López",
                    "phone": "2281234567",
                    "email": "ana@example.com"
                },
                "delivery": {
                    "mode": "RECOLECCION",
                    "shippingCents": 0,
                    "address": null
                },
                "production": null,
                "shipment": null,
                "paymentId": null,
                "lines": []
            }
            """);
        detailResponse.Headers.ETag = new EntityTagHeaderValue("\"order-v2\"");

        using var http = new HttpClient(new DelegateHandler((request, _) =>
            Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("/orders", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, listPayload)
                : detailResponse)))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new OrdersHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var page = await client.ListOrdersAsync();
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(OrderCancellationReason.OutOfStock, page.Items[0].CancellationReason);
        Assert.Null(page.Items[1].CancellationReason);

        var detail = await client.GetOrderAsync(OrderId);
        Assert.Equal(OrderCancellationReason.OutOfStock, detail.Value.CancellationReason);
    }

    private static JsonDocument LoadSpec()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Contracts", "orders.v1.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static string ExpandPath(string openApiPath) =>
        openApiPath
            .Replace("{orderId}", OrderId.ToString("D"), StringComparison.Ordinal)
            .Replace("{lineId}", FakeOrdersClient.LineId.ToString("D"), StringComparison.Ordinal)
            .Replace("{artifactId}", FakeOrdersClient.OriginalArtifactId.ToString("D"), StringComparison.Ordinal);

    private static HttpResponseMessage BuildResponse(string scenario, bool includeETag = true)
    {
        if (scenario == "getManufacturing")
        {
            return JsonResponse(HttpStatusCode.OK, $$"""
                {
                    "orderId": "{{OrderId:D}}",
                    "lineId": "{{FakeOrdersClient.LineId:D}}",
                    "designId": "{{FakeOrdersClient.DesignId:D}}",
                    "designVersion": 2,
                    "designRevision": "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789",
                    "previews": [
                        {
                            "artifactId": "{{FakeOrdersClient.PreviewArtifactId:D}}",
                            "face": "FRENTE",
                            "mimeType": "image/png",
                            "sizeBytes": 245000,
                            "widthPx": 1200,
                            "heightPx": 1400
                        }
                    ],
                    "originals": [
                        {
                            "artifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                            "mimeType": "image/png",
                            "sizeBytes": 2150000,
                            "widthPx": 1800,
                            "heightPx": 1800
                        }
                    ],
                    "applications": [
                        {
                            "applicationId": "{{FakeOrdersClient.ApplicationId:D}}",
                            "face": "FRENTE",
                            "zoneCode": "pecho-centro",
                            "xMm": 80.5,
                            "yMm": 100,
                            "widthMm": 200,
                            "heightMm": 200,
                            "originalArtifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                            "rotationDegrees": -15.5
                        }
                    ]
                }
                """);
        }

        if (scenario == "getArtifactDownload")
        {
            return JsonResponse(HttpStatusCode.OK, $$"""
                {
                    "artifactId": "{{FakeOrdersClient.OriginalArtifactId:D}}",
                    "downloadUrl": "https://storage.clusterjam.example/signed/original?token=secret-token",
                    "expiresAt": "{{DateTimeOffset.UtcNow.AddMinutes(5):O}}"
                }
                """);
        }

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

        var responseStatus = scenario == "requestProduction" ? HttpStatusCode.Accepted : HttpStatusCode.OK;
        var response = JsonResponse(responseStatus, $$"""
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
