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

    [Fact]
    public async Task FixedTemplateOptionsEndpointReadsFourPresetsWithRealIdsPresetNamesAndSurcharges()
    {
        HttpDiagnostic? diagnostic = null;
        using var http = Http(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/template-options", request.RequestUri!.AbsolutePath);
            Assert.Equal($"?productId={ProductId:D}&sizeId=1", request.RequestUri.Query);
            Assert.Equal("Bearer initial", request.Headers.Authorization?.ToString());
            Assert.False(request.Headers.Contains("If-Match"));
            return Task.FromResult(Response(FixedOptionsJson()));
        });

        var options = await Client(http, diagnostics: item => diagnostic = item)
            .ListTemplateOptionsAsync(ProductId, 1);

        Assert.Equal(4, options.Count);
        Assert.Equal(["template-1", "template-2", "template-3", "template-4"],
            options.Select(item => item.Header.PresetCode));
        Assert.Equal(["Plantilla 1", "Plantilla 2", "Plantilla 3", "Plantilla 4"],
            options.Select(item => item.Header.PresetName));
        Assert.Equal(FakePersonalizationTemplatesClient.TemplateId, options[0].Header.Id);
        // Historical series number (e.g., 11) is distinct from presetName ("Plantilla 1").
        Assert.Equal(11, options[0].Header.Number);
        Assert.Equal(1, options[0].Header.PresetRevision);
        Assert.Equal(500m, options[0].Header.Front.WidthMm);
        Assert.Equal(700m, options[0].Header.Front.HeightMm);
        Assert.Equal([6, 3, 5, 4], options.Select(item => item.Zones.Count));
        Assert.Equal(1000, options[0].Zones[0].Sizes[0].SurchargeCents);
        Assert.Equal(8000, options[0].Zones[3].Sizes[0].SurchargeCents);
        Assert.Equal(2500, options[1].Zones[0].Sizes[0].SurchargeCents);
        Assert.Equal(10000, options[1].Zones[2].Sizes[0].SurchargeCents);
        Assert.Equal("/api/v1/template-options", diagnostic!.Route);
    }

    [Theory]
    [InlineData("threeOptions")]
    [InlineData("fiveOptions")]
    [InlineData("missingPresetCode")]
    [InlineData("missingPresetName")]
    [InlineData("invalidPresetRevision")]
    [InlineData("duplicateId")]
    [InlineData("duplicatePresetCode")]
    [InlineData("foreignProduct")]
    [InlineData("foreignSize")]
    public async Task FixedTemplateOptionsRejectMalformedOrIncompleteResponses(string scenario)
    {
        var array = JsonNode.Parse(FixedOptionsJson())!.AsArray();
        switch (scenario)
        {
            case "threeOptions":
                array.RemoveAt(3);
                break;
            case "fiveOptions":
                array.Add(array[0]!.DeepClone());
                break;
            case "missingPresetCode":
                array[0]!["presetCode"] = null;
                break;
            case "missingPresetName":
                array[0]!["presetName"] = " ";
                break;
            case "invalidPresetRevision":
                array[0]!["presetRevision"] = 0;
                break;
            case "duplicateId":
                array[1]!["id"] = array[0]!["id"]!.DeepClone();
                break;
            case "duplicatePresetCode":
                array[1]!["presetCode"] = array[0]!["presetCode"]!.DeepClone();
                break;
            case "foreignProduct":
                array[0]!["productId"] = Guid.NewGuid();
                break;
            case "foreignSize":
                array[0]!["sizeId"] = 2;
                break;
        }
        using var http = Http(_ => Task.FromResult(Response(array.ToJsonString())));
        var error = await Assert.ThrowsAsync<ApiException>(() => Client(http).ListTemplateOptionsAsync(ProductId, 1));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public void RetiredTemplateCreationAndActivationOperationsAreAbsentFromClientAndServiceContracts()
    {
        var clientMethods = typeof(IPersonalizationTemplatesClient).GetMethods().Select(m => m.Name).ToArray();
        var httpMethods = typeof(PersonalizationTemplatesHttpClient).GetMethods().Select(m => m.Name).ToArray();
        var serviceMethods = typeof(PersonalizationTemplatesService).GetMethods().Select(m => m.Name).ToArray();

        Assert.DoesNotContain("CreateTemplateAsync", clientMethods);
        Assert.DoesNotContain("SetTemplateActiveAsync", clientMethods);
        Assert.DoesNotContain("CreateTemplateAsync", httpMethods);
        Assert.DoesNotContain("SetTemplateActiveAsync", httpMethods);
        Assert.DoesNotContain("CreateTemplateAsync", serviceMethods);
        Assert.DoesNotContain("SetTemplateActiveAsync", serviceMethods);
        Assert.DoesNotContain("FindLatestNumberAsync", serviceMethods);
    }

    [Theory]
    [InlineData("get", "/api/v1/admin/template-versions")]
    [InlineData("get", "/api/v1/admin/template-versions/{templateId}")]
    public async Task HistoricalReadOperationsRemainAvailableWithAuthorizationExactDecimalsAndEscapedQueries(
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
        using var http = Http(request =>
        {
            Assert.Equal(method, request.Method.Method.ToLowerInvariant());
            Assert.Equal(route.Replace("{templateId}", Id.ToString("D"), StringComparison.Ordinal),
                request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer initial", request.Headers.Authorization?.ToString());
            Assert.False(request.Headers.Contains("If-Match"));
            if (route.EndsWith("versions", StringComparison.Ordinal))
            {
                Assert.Equal($"?productId={ProductId:D}&sizeId=1&limit=25&cursor=a%2B%2F%3D%3F%26",
                    request.RequestUri.Query);
                return Task.FromResult(Response(PageJson()));
            }
            return Task.FromResult(Response(DetailJson()));
        });
        var client = Client(http, diagnostics: item => diagnostic = item);
        if (route.EndsWith("versions", StringComparison.Ordinal))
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
    public async Task FixedOptionsAndHistoricalReadsRenewUnauthorizedTokenOnce()
    {
        var provider = new Tokens();
        using var http = Http(request => Task.FromResult(request.Headers.Authorization!.Parameter == "initial"
            ? Response("{}", HttpStatusCode.Unauthorized)
            : Response(request.RequestUri!.AbsolutePath.EndsWith("template-options", StringComparison.Ordinal)
                ? FixedOptionsJson()
                : DetailJson())));
        var client = Client(http, provider);
        var options = await client.ListTemplateOptionsAsync(ProductId, 1);
        Assert.Equal(4, options.Count);
        Assert.Equal(1, provider.Refreshes);

        var secondProvider = new Tokens();
        using var detailHttp = Http(request => Task.FromResult(request.Headers.Authorization!.Parameter == "initial"
            ? Response("{}", HttpStatusCode.Unauthorized)
            : Response(DetailJson())));
        Assert.False((await Client(detailHttp, secondProvider).GetTemplateAsync(Id)).Header.Active);
        Assert.Equal(1, secondProvider.Refreshes);
    }

    [Fact]
    public async Task ServiceValidatesSeriesAndIdsBeforeMakingRequestsAndNormalizesCursor()
    {
        var fake = new FakePersonalizationTemplatesClient();
        var service = new PersonalizationTemplatesService(fake);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListTemplateOptionsAsync(Guid.Empty, 1));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ListTemplatesAsync(Guid.Empty, 1));
        foreach (var size in new[] { 0, 32768 })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                service.ListTemplateOptionsAsync(ProductId, size));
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
        Assert.Empty(fake.OptionQueries);
        Assert.Empty(fake.Queries);

        var options = await service.ListTemplateOptionsAsync(ProductId, 1);
        Assert.Equal(4, options.Count);
        await service.ListTemplatesAsync(ProductId, 1, 100, " token ");
        await service.GetTemplateAsync(Id);
        Assert.Equal((ProductId, 1), Assert.Single(fake.OptionQueries));
        Assert.Equal((ProductId, 1, 100, "token"), Assert.Single(fake.Queries));
        Assert.Equal(1, fake.Reads);
    }

    private static string FixedOptionsJson()
    {
        object Zone(string code, string side, string x, string y, string w, string h, long cents) => new
        {
            id = Guid.NewGuid(),
            code,
            side,
            xMm = x,
            yMm = y,
            widthMm = w,
            heightMm = h,
            sizes = new[]
            {
                new
                {
                    id = Guid.NewGuid(),
                    label = "LARGE",
                    widthMm = w,
                    heightMm = h,
                    widthCm = (decimal.Parse(w, CultureInfo.InvariantCulture) / 10m).ToString("0.0000", CultureInfo.InvariantCulture),
                    heightCm = (decimal.Parse(h, CultureInfo.InvariantCulture) / 10m).ToString("0.0000", CultureInfo.InvariantCulture),
                    surchargeCents = cents,
                    currency = "MXN"
                }
            }
        };

        var front1 = new[]
        {
            Zone("front-upper-left", "FRONT", "90.000", "150.000", "100.000", "100.000", 1000),
            Zone("front-upper-center", "FRONT", "200.000", "150.000", "100.000", "100.000", 1000),
            Zone("front-upper-right", "FRONT", "310.000", "150.000", "100.000", "100.000", 1000),
            Zone("front-lower", "FRONT", "100.000", "280.000", "300.000", "300.000", 8000)
        };
        var front2 = new[]
        {
            Zone("front-upper", "FRONT", "100.000", "150.000", "300.000", "150.000", 2500),
            Zone("front-lower", "FRONT", "100.000", "330.000", "300.000", "300.000", 8000)
        };
        var back1 = new[]
        {
            Zone("back-upper", "BACK", "75.000", "100.000", "350.000", "150.000", 2500),
            Zone("back-lower", "BACK", "75.000", "280.000", "350.000", "300.000", 8000)
        };
        var back2 = new[]
        {
            Zone("back-large", "BACK", "75.000", "100.000", "350.000", "400.000", 10000)
        };

        object Option(Guid id, int number, string code, string name, object[] zones) => new
        {
            id,
            productId = ProductId,
            sizeId = 1,
            number,
            active = true,
            presetCode = code,
            presetName = name,
            presetRevision = 1,
            front = new
            {
                widthMm = "500.000",
                heightMm = "700.000"
            },
            back = new
            {
                widthMm = "500.000",
                heightMm = "700.000"
            },
            zones
        };

        return JsonSerializer.Serialize(new[]
        {
            Option(FakePersonalizationTemplatesClient.TemplateId, 11, "template-1", "Plantilla 1", [.. front1, .. back1]),
            Option(FakePersonalizationTemplatesClient.SecondOptionId, 12, "template-2", "Plantilla 2", [.. front2, .. back2]),
            Option(FakePersonalizationTemplatesClient.ThirdOptionId, 13, "template-3", "Plantilla 3", [.. front1, .. back2]),
            Option(FakePersonalizationTemplatesClient.FourthOptionId, 14, "template-4", "Plantilla 4", [.. front2, .. back1])
        });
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
