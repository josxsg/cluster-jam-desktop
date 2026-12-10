using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;
using ClusterJAM.Desktop.Data.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class PersonalizationTemplatesContractTests
{
    private static readonly Guid Id = FakePersonalizationTemplatesClient.TemplateId;
    private static readonly Guid ProductId = FakeCatalogClient.ProductId;

    [Theory]
    [InlineData("get", "/api/v1/admin/template-versions")]
    [InlineData("get", "/api/v1/admin/template-versions/{templateId}")]
    [InlineData("put", "/api/v1/admin/template-versions/{templateId}/activation")]
    public async Task OperationsUsePinnedContractAuthorizationExactDecimalsAndScopedEscapedQueries(
        string method, string route)
    {
        using var spec = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Contracts", "personalization.v1.json")));
        var operation = spec.RootElement.GetProperty("paths").GetProperty(route).GetProperty(method);
        Assert.True(operation.GetProperty("responses").TryGetProperty("200", out _));
        Assert.Contains("supabase-jwt", operation.GetProperty("security").ToString());
        if (route.EndsWith("versions", StringComparison.Ordinal))
        {
            var required = operation.GetProperty("parameters").EnumerateArray()
                .Where(parameter => parameter.GetProperty("required").GetBoolean())
                .Select(parameter => parameter.GetProperty("name").GetString());
            Assert.Equal(["productId", "sizeId"], required);
        }
        HttpDiagnostic? diagnostic = null;
        using var http = Http(async request =>
        {
            Assert.Equal(method, request.Method.Method.ToLowerInvariant());
            Assert.Equal(route.Replace("{templateId}", Id.ToString("D"), StringComparison.Ordinal),
                request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer initial", request.Headers.Authorization?.ToString());
            Assert.False(request.Headers.Contains("If-Match"));
            if (method == "put")
            {
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                Assert.Single(body.RootElement.EnumerateObject());
                Assert.True(body.RootElement.GetProperty("active").GetBoolean());
            }
            if (route.EndsWith("versions", StringComparison.Ordinal))
            {
                Assert.Equal($"?productId={ProductId:D}&sizeId=1&limit=25&cursor=a%2B%2F%3D%3F%26",
                    request.RequestUri.Query);
                return Response(PageJson());
            }
            return Response(DetailJson(active: method == "put"));
        });
        var client = Client(http, diagnostics: item => diagnostic = item);
        if (method == "put")
        {
            Assert.True((await client.SetTemplateActiveAsync(Id, true)).Header.Active);
        }
        else if (route.EndsWith("versions", StringComparison.Ordinal))
        {
            var result = await client.ListTemplatesAsync(ProductId, 1, 25, "a+/=?&");
            Assert.Equal("next", result.NextCursor);
            Assert.True(result.HasMore);
            Assert.Equal(300.125m, Assert.Single(result.Items).Front.WidthMm);
        }
        else
        {
            var result = await client.GetTemplateAsync(Id);
            Assert.Equal(300.125m, result.Header.Front.WidthMm);
            Assert.Equal(1.125m, result.Zones[0].YMm);
            Assert.Equal(TemplateSide.Back, result.Zones[1].Side);
            Assert.Equal(TemplateSizeLabel.Large, result.Zones[0].Sizes[2].Label);
            Assert.Equal(2000, result.Zones[0].Sizes[2].SurchargeCents);
        }
        Assert.Equal(route, diagnostic!.Route);
        Assert.DoesNotContain("a+", diagnostic.ToString());
    }

    [Theory]
    [InlineData("/id", "null")]
    [InlineData("/id", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("/id", "\"22222222-2222-4222-8222-222222222222\"")]
    [InlineData("/productId", "null")]
    [InlineData("/sizeId", "0")]
    [InlineData("/sizeId", "32768")]
    [InlineData("/number", "0")]
    [InlineData("/active", "null")]
    [InlineData("/front", "null")]
    [InlineData("/back", "null")]
    [InlineData("/front/widthMm", "\"0\"")]
    [InlineData("/front/widthMm", "300.125")]
    [InlineData("/front/widthMm", "\"1e3\"")]
    [InlineData("/front/widthMm", "\"NaN\"")]
    [InlineData("/front/widthMm", "\"-1\"")]
    [InlineData("/front/widthMm", "\"10000.001\"")]
    [InlineData("/front/widthMm", "\"1.2345\"")]
    [InlineData("/zones", "null")]
    [InlineData("/zones", "[]")]
    [InlineData("/zones/0", "null")]
    [InlineData("/zones/0/code", "\" \"")]
    [InlineData("/zones/0/side", "\"LEFT\"")]
    [InlineData("/zones/0/xMm", "\"-1\"")]
    [InlineData("/zones/0/sizes", "null")]
    [InlineData("/zones/0/sizes", "[]")]
    [InlineData("/zones/0/sizes/0", "null")]
    [InlineData("/zones/0/sizes/0/label", "\"XL\"")]
    [InlineData("/zones/0/sizes/0/surchargeCents", "-1")]
    [InlineData("/zones/0/sizes/0/surchargeCents", "9007199254740992")]
    [InlineData("/zones/0/sizes/0/currency", "\"USD\"")]
    public async Task InvalidResponsesNeverBecomeUsableTemplates(string path, string replacement)
    {
        var node = JsonNode.Parse(DetailJson())!;
        var parts = path.TrimStart('/').Split('/');
        var parent = node;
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
        using var http = Http(_ => Task.FromResult(Response(node.ToJsonString())));
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http).GetTemplateAsync(Id));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("scope")]
    [InlineData("size")]
    [InlineData("cursor")]
    [InlineData("blankCursor")]
    [InlineData("tooMany")]
    public async Task ListRejectsMissingItemsForeignSeriesAndInvalidPagination(string scenario)
    {
        var node = JsonNode.Parse(PageJson())!;
        switch (scenario)
        {
            case "missing":
                node["items"] = null;
                break;
            case "scope":
                node["items"]![0]!["productId"] = Guid.NewGuid();
                break;
            case "size":
                node["items"]![0]!["sizeId"] = 2;
                break;
            case "cursor":
                node["nextCursor"] = new string('x', 257);
                break;
            case "blankCursor":
                node["nextCursor"] = " ";
                break;
            case "tooMany":
                node["items"]!.AsArray().Add(node["items"]![0]!.DeepClone());
                break;
        }
        using var http = Http(_ => Task.FromResult(Response(node.ToJsonString())));
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http).ListTemplatesAsync(ProductId, 1, 1));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task EmptyListAndExactUpperMeasurementBoundAreSupported()
    {
        using var http = Http(request => Task.FromResult(Response(request.RequestUri!.Query.Length > 0
            ? "{\"items\":[],\"nextCursor\":null}"
            : DetailJson().Replace("300.125", "10000.000", StringComparison.Ordinal))));
        var client = Client(http);
        var empty = await client.ListTemplatesAsync(ProductId, 1);
        Assert.Empty(empty.Items);
        Assert.False(empty.HasMore);
        Assert.Equal(10000m, (await client.GetTemplateAsync(Id)).Header.Front.WidthMm);
    }

    [Fact]
    public async Task ActivationDoesNotRefreshAndReplayUnauthorizedWrites()
    {
        var calls = 0;
        var provider = new Tokens();
        using var http = Http(_ =>
        {
            calls++;
            return Task.FromResult(Response("{}", HttpStatusCode.Unauthorized));
        });
        await Assert.ThrowsAsync<ApiException>(() => Client(http, provider).SetTemplateActiveAsync(Id, true));
        Assert.Equal(1, calls);
        Assert.Equal(0, provider.Refreshes);
    }

    [Fact]
    public async Task ReadsRenewOnceAndDeactivationRequiresTheConfirmedTargetState()
    {
        var provider = new Tokens();
        using var http = Http(request => Task.FromResult(request.Headers.Authorization!.Parameter == "initial"
            ? Response("{}", HttpStatusCode.Unauthorized)
            : Response(DetailJson())));
        var client = Client(http, provider);
        Assert.False((await client.GetTemplateAsync(Id)).Header.Active);
        Assert.Equal(1, provider.Refreshes);
        using var other = Http(_ => Task.FromResult(Response(DetailJson())));
        Assert.False((await Client(other).SetTemplateActiveAsync(Id, false)).Header.Active);
        await Assert.ThrowsAsync<ApiException>(() => Client(other).SetTemplateActiveAsync(Id, true));
    }

    [Fact]
    public async Task ServiceValidatesSeriesAndIdsBeforeMakingRequestsAndNormalizesCursor()
    {
        var fake = new FakePersonalizationTemplatesClient();
        var service = new PersonalizationTemplatesService(fake);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListTemplatesAsync(Guid.Empty, 1));
        foreach (var size in new[] { 0, 32768 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ListTemplatesAsync(ProductId, size));
        }
        foreach (var limit in new[] { 0, 101 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                service.ListTemplatesAsync(ProductId, 1, limit));
        }
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ListTemplatesAsync(ProductId, 1, cursor: new('x', 257)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetTemplateAsync(Guid.Empty));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SetTemplateActiveAsync(Guid.Empty, true));
        Assert.Empty(fake.Queries);
        await service.ListTemplatesAsync(ProductId, 1, 100, " token ");
        await service.GetTemplateAsync(Id);
        await service.SetTemplateActiveAsync(Id, false);
        Assert.Equal((ProductId, 1, 100, "token"), Assert.Single(fake.Queries));
        Assert.Equal(1, fake.Reads);
        Assert.Equal(1, fake.Writes);
    }

    [Theory]
    [InlineData(0, "fr-FR")]
    [InlineData(7, "es-MX")]
    public async Task CreationUsesPinned201ContractExactCanonicalStringsAndNoAutomaticWriteReplay(
        int expected, string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var input = TemplateCreationFixture.Input(expected);
            using var spec = JsonDocument.Parse(File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Contracts", "personalization.v1.json")));
            var operation = spec.RootElement.GetProperty("paths").GetProperty("/api/v1/admin/template-versions")
                .GetProperty("post");
            Assert.Contains("supabase-jwt", operation.GetProperty("security").ToString());
            Assert.Equal("#/components/schemas/TemplateResponse", operation.GetProperty("responses")
                .GetProperty("201").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString());
            var properties = spec.RootElement.GetProperty("components").GetProperty("schemas")
                .GetProperty("CreateTemplateRequest").GetProperty("required").EnumerateArray()
                .Select(item => item.GetString()).Order().ToArray();
            var response = JsonNode.Parse(DetailJson())!;
            response["number"] = expected + 1;
            HttpDiagnostic? diagnostic = null;
            using var http = Http(async request =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("/api/v1/admin/template-versions", request.RequestUri!.AbsolutePath);
                Assert.Equal("Bearer initial", request.Headers.Authorization?.ToString());
                Assert.False(request.Headers.Contains("If-Match"));
                Assert.False(request.Headers.Contains("Idempotency-Key"));
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var body = document.RootElement;
                Assert.Equal(properties, body.EnumerateObject().Select(item => item.Name).Order());
                Assert.Equal(ProductId, body.GetProperty("productId").GetGuid());
                Assert.Equal(1, body.GetProperty("sizeId").GetInt32());
                Assert.Equal(expected, body.GetProperty("expectedVersion").GetInt32());
                Assert.Equal("300.125", body.GetProperty("front").GetProperty("widthMm").GetString());
                Assert.Equal("400", body.GetProperty("back").GetProperty("heightMm").GetString());
                var zone = body.GetProperty("zones")[0];
                Assert.Equal("FRONT", zone.GetProperty("side").GetString());
                Assert.Equal("BACK", body.GetProperty("zones")[1].GetProperty("side").GetString());
                Assert.Equal("0", zone.GetProperty("xMm").GetString());
                Assert.Equal("1.125", zone.GetProperty("yMm").GetString());
                Assert.False(zone.TryGetProperty("id", out _));
                Assert.Equal("LARGE", zone.GetProperty("sizes")[2].GetProperty("label").GetString());
                Assert.Equal(2000, zone.GetProperty("sizes")[2].GetProperty("surchargeCents").GetInt64());
                Assert.Equal(JsonValueKind.String, zone.GetProperty("sizes")[0].GetProperty("widthMm").ValueKind);
                return Response(response.ToJsonString(), HttpStatusCode.Created);
            });
            var result = await Client(http, diagnostics: item => diagnostic = item).CreateTemplateAsync(input);
            Assert.False(result.Header.Active);
            Assert.Equal(expected + 1, result.Header.Number);
            Assert.Equal("/api/v1/admin/template-versions", diagnostic!.Route);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("productId")]
    [InlineData("sizeId")]
    [InlineData("number")]
    [InlineData("active")]
    [InlineData("zones")]
    public async Task CreationRejectsForeignWrongVersionActiveOrMalformedResponses(string field)
    {
        var response = JsonNode.Parse(DetailJson())!;
        response[field] = field switch
        {
            "productId" => JsonValue.Create(Guid.NewGuid()),
            "sizeId" => JsonValue.Create(2),
            "number" => JsonValue.Create(9),
            "active" => JsonValue.Create(true),
            _ => null
        };
        using var http = Http(_ => Task.FromResult(Response(response.ToJsonString(), HttpStatusCode.Created)));
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http).CreateTemplateAsync(
            TemplateCreationFixture.Input()));
        Assert.Equal("INVALID_RESPONSE", error.Code);
        Assert.Equal(201, error.Status);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(409)]
    [InlineData(422)]
    [InlineData(503)]
    [InlineData(200)]
    public async Task CreationPreservesFailuresAndNeverRefreshesOrReplays(int status)
    {
        var calls = 0;
        var tokens = new Tokens();
        using var http = Http(_ =>
        {
            calls++;
            return Task.FromResult(Response("{}", (HttpStatusCode)status));
        });
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http, tokens).CreateTemplateAsync(
            TemplateCreationFixture.Input()));
        Assert.Equal(status, error.Status);
        Assert.Equal(1, calls);
        Assert.Equal(0, tokens.Refreshes);
    }

    private static string DetailJson(bool active = false)
    {
        var size = new
        {
            id = Guid.NewGuid(),
            label = "SMALL",
            widthMm = "20.125",
            heightMm = "30.000",
            widthCm = "2.0125",
            heightCm = "3.0000",
            surchargeCents = 0,
            currency = "MXN"
        };
        object Zone(string side) => new
        {
            id = Guid.NewGuid(),
            code = "pecho",
            side,
            xMm = "0.000",
            yMm = "1.125",
            widthMm = "100.000",
            heightMm = "100.000",
            sizes = new[]
            {
                size,
                size with { id = Guid.NewGuid(), label = "MEDIUM", surchargeCents = 1000 },
                size with { id = Guid.NewGuid(), label = "LARGE", surchargeCents = 2000 }
            }
        };
        return JsonSerializer.Serialize(new
        {
            id = Id,
            productId = ProductId,
            sizeId = 1,
            number = 1,
            active,
            front = new
            {
                widthMm = "300.125",
                heightMm = "400.000"
            },
            back = new
            {
                widthMm = "300.125",
                heightMm = "400.000"
            },
            zones = new[] { Zone("FRONT"), Zone("BACK") }
        });
    }

    private static string PageJson()
    {
        var header = JsonNode.Parse(DetailJson())!.AsObject();
        header.Remove("zones");
        return new JsonObject { ["items"] = new JsonArray(header), ["nextCursor"] = "next" }.ToJsonString();
    }

    private static HttpResponseMessage Response(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static HttpClient Http(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) =>
        new(new Handler(handler))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

    private static PersonalizationTemplatesHttpClient Client(HttpClient http, Tokens? tokens = null,
        Action<HttpDiagnostic>? diagnostics = null) =>
        new(new AuthenticatedApiExecutor(new ApiHttpTransport(http, diagnostics: diagnostics), tokens ?? new Tokens()));

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            handler(request);
    }

    private sealed class Tokens : ISessionTokenProvider
    {
        public int Refreshes
        {
            get; private set;
        }
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("initial");
        public Task<string> RefreshAccessTokenAsync(string failed, CancellationToken cancellationToken = default)
        {
            Refreshes++;
            return Task.FromResult("refreshed");
        }
    }
}
