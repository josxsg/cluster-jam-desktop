using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Catalog;
using ClusterJAM.Desktop.Data.Http;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogContractTests
{
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid VariantId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid MovementId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid PhotoId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid ActorId = Guid.Parse("55555555-5555-4555-8555-555555555555");
    private static readonly Guid IdempotencyKey = Guid.Parse("66666666-6666-4666-8666-666666666666");
    private static readonly Guid CursorId = Guid.Parse("77777777-7777-4777-8777-777777777777");

    [Theory]
    [InlineData("references", "get", "/api/v1/catalog/references", 200)]
    [InlineData("getColor", "get", "/api/v1/admin/colors/{colorId}", 200)]
    [InlineData("createColor", "post", "/api/v1/admin/colors", 201)]
    [InlineData("editColor", "patch", "/api/v1/admin/colors/{colorId}", 200)]
    [InlineData("getType", "get", "/api/v1/admin/types/{typeId}", 200)]
    [InlineData("createType", "post", "/api/v1/admin/types", 201)]
    [InlineData("editType", "patch", "/api/v1/admin/types/{typeId}", 200)]
    [InlineData("listProducts", "get", "/api/v1/admin/products", 200)]
    [InlineData("createProduct", "post", "/api/v1/admin/products", 201)]
    [InlineData("getProduct", "get", "/api/v1/admin/products/{productId}", 200)]
    [InlineData("editProduct", "patch", "/api/v1/admin/products/{productId}", 200)]
    [InlineData("listVariants", "get", "/api/v1/admin/products/{productId}/variants", 200)]
    [InlineData("createVariant", "post", "/api/v1/admin/products/{productId}/variants", 201)]
    [InlineData("getVariant", "get", "/api/v1/admin/products/{productId}/variants/{variantId}", 200)]
    [InlineData("editVariant", "patch", "/api/v1/admin/products/{productId}/variants/{variantId}", 200)]
    [InlineData("getInventory", "get", "/api/v1/admin/variants/{variantId}/inventory", 200)]
    [InlineData("adjustInventory", "post", "/api/v1/admin/variants/{variantId}/inventory/adjustments", 201)]
    [InlineData("listMovements", "get", "/api/v1/admin/variants/{variantId}/inventory/movements", 200)]
    [InlineData("getMovement", "get", "/api/v1/admin/variants/{variantId}/inventory/movements/{movementId}", 200)]
    [InlineData("getPhoto", "get", "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}", 200)]
    [InlineData("createPhoto", "put", "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}", 201)]
    [InlineData("replacePhoto", "put", "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}", 200)]
    [InlineData("retirePhoto", "delete", "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}", 200)]
    [InlineData("photoLinks", "post", "/api/v1/admin/products/{productId}/colors/{colorId}/photos/{side}/links", 200)]
    public async Task EveryAdminCatalogOperationMatchesPinnedOpenApi(
        string scenario,
        string method,
        string openApiPath,
        int status)
    {
        using var spec = LoadSpec();
        var root = spec.RootElement;
        var operation = root.GetProperty("paths").GetProperty(openApiPath).GetProperty(method);

        // Enforce MVP admin-only scope: never touch customer or internal endpoints.
        Assert.True(openApiPath.StartsWith("/api/v1/admin/", StringComparison.Ordinal)
            || openApiPath == "/api/v1/catalog/references");
        Assert.True(operation.TryGetProperty("security", out var security)
            && security.EnumerateArray().Any(item => item.TryGetProperty("supabaseBearer", out _)));
        Assert.True(operation.GetProperty("responses").TryGetProperty(status.ToString(), out _));

        HttpDiagnostic? recordedDiagnostic = null;
        var handler = new DelegateHandler(async (request, token) =>
        {
            Assert.Equal(method, request.Method.Method.ToLowerInvariant());
            Assert.Equal(ExpandPath(openApiPath), request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer admin-access-token", request.Headers.Authorization?.ToString());
            Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$",
                request.Headers.GetValues("traceparent").Single());

            ValidateHeaders(scenario, request);
            await ValidateBodyAsync(root, operation, scenario, request, token);

            return BuildResponse(scenario, status);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var transport = new ApiHttpTransport(http, diagnostics: diagnostic => recordedDiagnostic = diagnostic);
        var executor = new AuthenticatedApiExecutor(transport, new StaticTokenProvider("admin-access-token"));
        var client = new CatalogHttpClient(executor);

        await ExecuteScenarioAsync(client, scenario);

        Assert.NotNull(recordedDiagnostic);
        Assert.Equal(openApiPath, recordedDiagnostic!.Route);
    }

    [Fact]
    public async Task GetPhotoReturnsNullOnNotFoundWithoutThrowing()
    {
        using var http = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""{"code":"NOT_FOUND","traceId":"4bf92f3577b34da6a3ce929d0e0e4736"}""",
                    Encoding.UTF8, "application/problem+json")
            })))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new CatalogHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var slot = await client.GetPhotoAsync(ProductId, 1, PhotoSide.Front);

        Assert.Null(slot);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "CONFLICT")]
    [InlineData(HttpStatusCode.PreconditionFailed, "PRECONDITION_FAILED")]
    [InlineData(HttpStatusCode.PreconditionRequired, "PRECONDITION_REQUIRED")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "UNPROCESSABLE_ENTITY")]
    public async Task CatalogErrorResponsesPreserveProblemDetailsCodeTraceAndFieldErrors(
        HttpStatusCode status,
        string code)
    {
        using var http = new HttpClient(new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent($$"""
                {
                    "type": "about:blank",
                    "title": "Error",
                    "status": {{(int)status}},
                    "detail": "internal-detail-must-not-leak",
                    "instance": "/api/v1/admin/products",
                    "code": "{{code}}",
                    "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
                    "errors": ["name: invalid value", "typeId: invalid value"]
                }
                """, Encoding.UTF8, "application/problem+json")
        })))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };
        var client = new CatalogHttpClient(new AuthenticatedApiExecutor(
            new ApiHttpTransport(http), new StaticTokenProvider("admin-access-token")));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.EditProductAsync(ProductId, "\"p-1\"", new EditProductInput(1, "Camiseta", null, CatalogStatus.Published)));

        Assert.Equal((int)status, error.Status);
        Assert.Equal(code, error.Code);
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", error.TraceId);
        Assert.Equal(["name: invalid value", "typeId: invalid value"], error.ValidationErrors);
        Assert.DoesNotContain("internal-detail", error.ToString());
    }

    [Fact]
    public void PinnedCatalogSpecContainsOnlyExpectedExcludedCustomerAndInternalPathsOutsideClientInterface()
    {
        using var spec = LoadSpec();
        var paths = spec.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToArray();

        Assert.Contains("/api/v1/products", paths);
        Assert.Contains("/api/v1/internal/variants/{variantId}", paths);

        var clientMethods = typeof(ICatalogClient).GetMethods().Select(m => m.Name).ToArray();
        Assert.DoesNotContain(clientMethods, name => name.Contains("Search", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(clientMethods, name => name.Contains("Compatibility", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task ExecuteScenarioAsync(CatalogHttpClient client, string scenario)
    {
        switch (scenario)
        {
            case "references":
                var refs = await client.GetReferencesAsync();
                Assert.Single(refs.Types);
                Assert.Equal(["S", "M"], refs.Sizes.Select(s => s.Code).ToArray());
                Assert.Single(refs.Colors);
                break;
            case "listProducts":
                var products = await client.ListProductsAsync(20, CursorId);
                Assert.Single(products.Items);
                Assert.Equal(CursorId, products.NextCursor);
                break;
            case "getColor":
                var color = await client.GetColorAsync(1);
                Assert.Equal(new CatalogColorRef(1, "Azul", "#2563EB"), color.Value);
                Assert.Equal("\"reference-1\"", color.ETag);
                break;
            case "createColor":
                var newColor = await client.CreateColorAsync(new ColorInput("Azul", "#2563EB"));
                Assert.Equal(new CatalogColorRef(1, "Azul", "#2563EB"), newColor.Value);
                Assert.Equal("\"reference-1\"", newColor.ETag);
                break;
            case "editColor":
                var editedColor = await client.EditColorAsync(1, "\"reference-1\"", new ColorInput("Azul", "#2563EB"));
                Assert.Equal(new CatalogColorRef(1, "Azul", "#2563EB"), editedColor.Value);
                Assert.Equal("\"reference-1\"", editedColor.ETag);
                break;
            case "getType":
                var type = await client.GetTypeAsync(1);
                Assert.Equal(new CatalogTypeRef(1, "Playera"), type.Value);
                Assert.Equal("\"reference-1\"", type.ETag);
                break;
            case "createType":
                var newType = await client.CreateTypeAsync(new GarmentTypeInput("Playera"));
                Assert.Equal(new CatalogTypeRef(1, "Playera"), newType.Value);
                Assert.Equal("\"reference-1\"", newType.ETag);
                break;
            case "editType":
                var editedType = await client.EditTypeAsync(1, "\"reference-1\"", new GarmentTypeInput("Playera"));
                Assert.Equal(new CatalogTypeRef(1, "Playera"), editedType.Value);
                Assert.Equal("\"reference-1\"", editedType.ETag);
                break;
            case "createProduct":
                var createdProduct = await client.CreateProductAsync(new CreateProductInput(1, "Playera", "Algodón"));
                Assert.Equal("\"p-etag-1\"", createdProduct.ETag);
                Assert.Equal(CatalogStatus.Draft, createdProduct.Value.Status);
                break;
            case "getProduct":
                var product = await client.GetProductAsync(ProductId);
                Assert.Equal("\"p-etag-1\"", product.ETag);
                break;
            case "editProduct":
                var editedProduct = await client.EditProductAsync(
                    ProductId, "\"p-etag-1\"", new EditProductInput(1, "Playera Pro", null, CatalogStatus.Published));
                Assert.Equal("\"p-etag-2\"", editedProduct.ETag);
                Assert.Equal(CatalogStatus.Published, editedProduct.Value.Status);
                break;
            case "listVariants":
                var variants = await client.ListVariantsAsync(ProductId, 20, CursorId);
                Assert.Single(variants.Items);
                break;
            case "createVariant":
                var createdVariant = await client.CreateVariantAsync(
                    ProductId, new CreateVariantInput(1, 1, "SKU-001", 24950));
                Assert.Equal("\"v-etag-1\"", createdVariant.ETag);
                break;
            case "getVariant":
                var variant = await client.GetVariantAsync(ProductId, VariantId);
                Assert.Equal("\"v-etag-1\"", variant.ETag);
                break;
            case "editVariant":
                var editedVariant = await client.EditVariantAsync(
                    ProductId, VariantId, "\"v-etag-1\"", new EditVariantInput(29900, CatalogStatus.Published));
                Assert.Equal("\"v-etag-2\"", editedVariant.ETag);
                break;
            case "getInventory":
                var balance = await client.GetInventoryBalanceAsync(VariantId);
                Assert.Equal(12, balance.AvailableQuantity);
                break;
            case "adjustInventory":
                var adjusted = await client.AdjustInventoryAsync(
                    VariantId, IdempotencyKey, new InventoryAdjustmentInput(5, "Reposición"));
                Assert.True(adjusted.IdempotencyReplayed);
                Assert.Equal(5, adjusted.Movement.QuantityDelta);
                break;
            case "listMovements":
                var history = await client.ListInventoryMovementsAsync(VariantId, 0, 20);
                Assert.Single(history.Items);
                Assert.Equal(2, history.NextAfterVersion);
                break;
            case "getMovement":
                var movement = await client.GetInventoryMovementAsync(VariantId, MovementId);
                Assert.Equal(MovementId, movement.Id);
                break;
            case "getPhoto":
                var photo = await client.GetPhotoAsync(ProductId, 1, PhotoSide.Front);
                Assert.NotNull(photo);
                Assert.Equal("\"ph-etag-1\"", photo!.ETag);
                break;
            case "createPhoto":
                var createdPhoto = await client.CreatePhotoAsync(
                    ProductId, 1, PhotoSide.Front, "front.png", "image/png", [0x89, 0x50, 0x4E, 0x47]);
                Assert.Equal("\"ph-etag-1\"", createdPhoto.ETag);
                break;
            case "replacePhoto":
                var replacedPhoto = await client.ReplacePhotoAsync(
                    ProductId, 1, PhotoSide.Front, "\"ph-etag-1\"", "front.jpg", "image/jpeg", [0xFF, 0xD8, 0xFF]);
                Assert.Equal("\"ph-etag-2\"", replacedPhoto.ETag);
                break;
            case "retirePhoto":
                var retiredPhoto = await client.RetirePhotoAsync(ProductId, 1, PhotoSide.Front, "\"ph-etag-2\"");
                Assert.False(retiredPhoto.Value.Active);
                Assert.Equal("\"ph-etag-3\"", retiredPhoto.ETag);
                break;
            case "photoLinks":
                var links = await client.CreatePhotoLinksAsync(ProductId, 1, PhotoSide.Front);
                Assert.Equal("https", links.ImageUrl.Scheme);
                Assert.Equal("https", links.ThumbnailUrl.Scheme);
                break;
            default:
                throw new InvalidOperationException($"Unknown scenario: {scenario}");
        }
    }

    private static void ValidateHeaders(string scenario, HttpRequestMessage request)
    {
        var hasIfMatch = request.Headers.TryGetValues("If-Match", out var ifMatch);
        var hasIfNoneMatch = request.Headers.TryGetValues("If-None-Match", out var ifNoneMatch);
        Assert.False(hasIfMatch && hasIfNoneMatch);

        switch (scenario)
        {
            case "editColor" or "editType":
                Assert.Equal("\"reference-1\"", ifMatch!.Single());
                break;
            case "editProduct":
                Assert.Equal("\"p-etag-1\"", ifMatch!.Single());
                break;
            case "editVariant":
                Assert.Equal("\"v-etag-1\"", ifMatch!.Single());
                break;
            case "createPhoto":
                Assert.Equal("*", ifNoneMatch!.Single());
                break;
            case "replacePhoto":
                Assert.Equal("\"ph-etag-1\"", ifMatch!.Single());
                break;
            case "retirePhoto":
                Assert.Equal("\"ph-etag-2\"", ifMatch!.Single());
                break;
            case "adjustInventory":
                Assert.Equal(IdempotencyKey.ToString("D"), request.Headers.GetValues("Idempotency-Key").Single());
                break;
        }
    }

    private static async Task ValidateBodyAsync(
        JsonElement root,
        JsonElement operation,
        string scenario,
        HttpRequestMessage request,
        CancellationToken token)
    {
        if (!operation.TryGetProperty("requestBody", out var requestBody))
        {
            Assert.Null(request.Content);
            return;
        }

        var content = requestBody.GetProperty("content");
        if (content.TryGetProperty("application/json", out var jsonContent))
        {
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            using var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync(token));
            var schema = ResolveSchema(root, jsonContent.GetProperty("schema"));
            var properties = body.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var required in schema.GetProperty("required").EnumerateArray().Select(v => v.GetString()!))
            {
                Assert.Contains(required, properties);
            }
            if (scenario is "createColor" or "editColor")
            {
                Assert.Equal("Azul", body.RootElement.GetProperty("name").GetString());
                Assert.Equal("#2563EB", body.RootElement.GetProperty("hex").GetString());
            }
            if (scenario is "createType" or "editType")
            {
                Assert.Equal("Playera", body.RootElement.GetProperty("name").GetString());
            }
            if (schema.TryGetProperty("additionalProperties", out var additional)
                && additional.ValueKind == JsonValueKind.False)
            {
                var allowed = schema.GetProperty("properties").EnumerateObject()
                    .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                Assert.All(properties, name => Assert.Contains(name, allowed));
            }
            return;
        }

        if (content.TryGetProperty("multipart/form-data", out _))
        {
            Assert.Equal("multipart/form-data", request.Content!.Headers.ContentType!.MediaType);
            var multipart = Assert.IsType<MultipartFormDataContent>(request.Content);
            var parts = multipart.ToArray();
            var filePart = Assert.Single(parts);
            Assert.Equal("file", filePart.Headers.ContentDisposition?.Name?.Trim('"'));
            Assert.False(string.IsNullOrWhiteSpace(filePart.Headers.ContentDisposition?.FileName?.Trim('"')));
            var expectedMedia = scenario == "createPhoto" ? "image/png" : "image/jpeg";
            Assert.Equal(expectedMedia, filePart.Headers.ContentType?.MediaType);
        }
    }

    private static HttpResponseMessage BuildResponse(string scenario, int status)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status);
        var json = scenario switch
        {
            "getColor" or "createColor" or "editColor" => """{"id":1,"name":"Azul","hex":"#2563EB"}""",
            "getType" or "createType" or "editType" => """{"id":1,"name":"Playera"}""",
            "references" => """
                {
                    "types":[{"id":1,"name":"Playera"}],
                    "sizes":[{"id":2,"code":"M","order":2},{"id":1,"code":"S","order":1}],
                    "colors":[{"id":1,"name":"Negro","hex":"#111111"}]
                }
                """,
            "listProducts" => $$"""
                {
                    "items":[{"id":"{{ProductId}}","typeId":1,"name":"Playera","description":"Algodón","status":"DRAFT"}],
                    "nextCursor":"{{CursorId}}"
                }
                """,
            "createProduct" or "getProduct" => $$"""
                {"id":"{{ProductId}}","typeId":1,"name":"Playera","description":"Algodón","status":"DRAFT"}
                """,
            "editProduct" => $$"""
                {"id":"{{ProductId}}","typeId":1,"name":"Playera Pro","description":null,"status":"PUBLISHED"}
                """,
            "listVariants" => $$"""
                {
                    "items":[{"id":"{{VariantId}}","productId":"{{ProductId}}","sizeId":1,"colorId":1,"sku":"SKU-001","basePriceCents":24950,"currency":"MXN","status":"DRAFT"}],
                    "nextCursor":null
                }
                """,
            "createVariant" or "getVariant" => $$"""
                {"id":"{{VariantId}}","productId":"{{ProductId}}","sizeId":1,"colorId":1,"sku":"SKU-001","basePriceCents":24950,"currency":"MXN","status":"DRAFT"}
                """,
            "editVariant" => $$"""
                {"id":"{{VariantId}}","productId":"{{ProductId}}","sizeId":1,"colorId":1,"sku":"SKU-001","basePriceCents":29900,"currency":"MXN","status":"PUBLISHED"}
                """,
            "getInventory" => $$"""
                {"variantId":"{{VariantId}}","physicalQuantity":15,"reservedQuantity":3,"availableQuantity":12,"version":2}
                """,
            "adjustInventory" or "getMovement" => $$"""
                {"id":"{{MovementId}}","variantId":"{{VariantId}}","inventoryVersion":3,"type":"ADMIN_ADJUSTMENT","quantityDelta":5,"physicalBefore":15,"physicalAfter":20,"reservedQuantity":3,"availableQuantity":17,"reason":"Reposición","actorRef":"{{ActorId}}","createdAt":"2026-11-28T12:00:00Z"}
                """,
            "listMovements" => $$"""
                {
                    "items":[{"id":"{{MovementId}}","variantId":"{{VariantId}}","inventoryVersion":1,"type":"ADMIN_ADJUSTMENT","quantityDelta":5,"physicalBefore":0,"physicalAfter":5,"reservedQuantity":0,"availableQuantity":5,"reason":"Carga","actorRef":"{{ActorId}}","createdAt":"2026-11-28T12:00:00Z"}],
                    "nextAfterVersion":2
                }
                """,
            "getPhoto" or "createPhoto" or "replacePhoto" => $$"""
                {"id":"{{PhotoId}}","productId":"{{ProductId}}","colorId":1,"side":"FRONT","active":true}
                """,
            "retirePhoto" => $$"""
                {"id":"{{PhotoId}}","productId":"{{ProductId}}","colorId":1,"side":"FRONT","active":false}
                """,
            "photoLinks" => """
                {
                    "imageUrl":"https://demo.supabase.co/storage/v1/object/sign/catalog-photos/a.png?token=abc",
                    "thumbnailUrl":"https://demo.supabase.co/storage/v1/object/sign/catalog-photos/a-thumb.png?token=xyz",
                    "expiresAt":"2026-11-28T12:01:00Z"
                }
                """,
            _ => "{}"
        };

        response.Content = new StringContent(json, Encoding.UTF8, "application/json");
        switch (scenario)
        {
            case "getColor" or "createColor" or "editColor" or "getType" or "createType" or "editType":
                response.Headers.ETag = new EntityTagHeaderValue("\"reference-1\"");
                break;
            case "createProduct" or "getProduct":
                response.Headers.ETag = new EntityTagHeaderValue("\"p-etag-1\"");
                break;
            case "editProduct":
                response.Headers.ETag = new EntityTagHeaderValue("\"p-etag-2\"");
                break;
            case "createVariant" or "getVariant":
                response.Headers.ETag = new EntityTagHeaderValue("\"v-etag-1\"");
                break;
            case "editVariant":
                response.Headers.ETag = new EntityTagHeaderValue("\"v-etag-2\"");
                break;
            case "getPhoto" or "createPhoto":
                response.Headers.ETag = new EntityTagHeaderValue("\"ph-etag-1\"");
                break;
            case "replacePhoto":
                response.Headers.ETag = new EntityTagHeaderValue("\"ph-etag-2\"");
                break;
            case "retirePhoto":
                response.Headers.ETag = new EntityTagHeaderValue("\"ph-etag-3\"");
                break;
            case "adjustInventory":
                response.Headers.Location = new Uri(
                    $"/api/v1/admin/variants/{VariantId:D}/inventory/movements/{MovementId:D}", UriKind.Relative);
                response.Headers.TryAddWithoutValidation("Idempotency-Replayed", "true");
                break;
        }
        return response;
    }

    private static string ExpandPath(string openApiPath) => openApiPath
        .Replace("{productId}", ProductId.ToString("D"), StringComparison.Ordinal)
        .Replace("{variantId}", VariantId.ToString("D"), StringComparison.Ordinal)
        .Replace("{movementId}", MovementId.ToString("D"), StringComparison.Ordinal)
        .Replace("{colorId}", "1", StringComparison.Ordinal)
        .Replace("{typeId}", "1", StringComparison.Ordinal)
        .Replace("{side}", "FRONT", StringComparison.Ordinal);

    private static JsonDocument LoadSpec() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", "catalog.v1.json")));

    private static JsonElement ResolveSchema(JsonElement root, JsonElement schema) =>
        root.GetProperty("components").GetProperty("schemas")
            .GetProperty(schema.GetProperty("$ref").GetString()!.Split('/').Last());

    private sealed class StaticTokenProvider(string token) : ISessionTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(token);

        public Task<string> RefreshAccessTokenAsync(string rejectedAccessToken,
            CancellationToken cancellationToken = default) => Task.FromResult(token);
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
