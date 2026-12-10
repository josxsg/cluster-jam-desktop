using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;
using ClusterJAM.Desktop.Data.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class PersonalizationPrintsContractTests
{
    private static readonly Guid PrintId = FakePersonalizationPrintsClient.PrintId;
    private static readonly Guid VersionId = FakePersonalizationPrintsClient.Version1Id;
    private static readonly Guid FileId = FakePersonalizationPrintsClient.File1Id;
    private static readonly Guid OwnerId = FakePersonalizationPrintsClient.OwnerId;

    [Theory]
    [InlineData("uploadFile", "post", "/api/v1/files", 201)]
    [InlineData("listPrints", "get", "/api/v1/admin/prints", 200)]
    [InlineData("createPrint", "post", "/api/v1/admin/prints", 201)]
    [InlineData("getPrint", "get", "/api/v1/admin/prints/{printId}", 200)]
    [InlineData("updatePrint", "patch", "/api/v1/admin/prints/{printId}", 200)]
    [InlineData("listVersions", "get", "/api/v1/admin/prints/{printId}/versions", 200)]
    [InlineData("createVersion", "post", "/api/v1/admin/prints/{printId}/versions", 201)]
    [InlineData("getVersion", "get", "/api/v1/admin/prints/{printId}/versions/{versionId}", 200)]
    [InlineData("getThumbnail", "get", "/api/v1/admin/prints/{printId}/versions/{versionId}/thumbnail", 200)]
    [InlineData("createThumbnailLink", "post", "/api/v1/admin/prints/{printId}/versions/{versionId}/thumbnail/download-urls", 201)]
    public async Task AllPrintAdminAndFileOperationsMatchPinnedOpenApi(
        string scenario,
        string method,
        string openApiPath,
        int status)
    {
        using var spec = LoadSpec();
        var operation = spec.RootElement.GetProperty("paths").GetProperty(openApiPath).GetProperty(method);

        Assert.True(operation.TryGetProperty("security", out var security)
            && security.EnumerateArray().Any(item => item.TryGetProperty("supabase-jwt", out _)));
        Assert.True(operation.GetProperty("responses").TryGetProperty(status.ToString(), out _));

        HttpDiagnostic? recorded = null;
        var handler = new DelegateHandler(async (request, token) =>
        {
            Assert.Equal(method, request.Method.Method.ToLowerInvariant());
            Assert.Equal(ExpandPath(openApiPath), request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer admin-token", request.Headers.Authorization?.ToString());
            Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$",
                request.Headers.GetValues("traceparent").Single());

            if (scenario == "uploadFile")
            {
                Assert.Equal("multipart/form-data", request.Content!.Headers.ContentType?.MediaType);
                var bodyText = await request.Content.ReadAsStringAsync(token);
                Assert.Contains("name=file", bodyText, StringComparison.Ordinal);
                Assert.Contains("dragon.png", bodyText, StringComparison.Ordinal);
            }
            else if (scenario == "listPrints")
            {
                Assert.Equal("?limit=25&cursor=cur-1", request.RequestUri.Query);
            }
            else if (scenario == "listVersions")
            {
                Assert.Equal("?limit=10&cursor=vcur-1", request.RequestUri.Query);
            }
            else if (scenario == "createPrint")
            {
                using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                Assert.Equal("Dragón", doc.RootElement.GetProperty("name").GetString());
                Assert.Equal("Edición limitada", doc.RootElement.GetProperty("description").GetString());
                Assert.Equal(FileId, doc.RootElement.GetProperty("fileId").GetGuid());
                Assert.Equal(5500, doc.RootElement.GetProperty("surchargeCents").GetInt64());
            }
            else if (scenario == "updatePrint")
            {
                Assert.Equal("\"etag-v1\"", request.Headers.GetValues("If-Match").Single());
                using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                Assert.Equal("Dragón Nuevo", doc.RootElement.GetProperty("name").GetString());
                Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("description").ValueKind);
                Assert.False(doc.RootElement.GetProperty("active").GetBoolean());
            }
            else if (scenario == "createVersion")
            {
                using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                Assert.Equal(1, doc.RootElement.GetProperty("expectedVersion").GetInt32());
                Assert.Equal(FileId, doc.RootElement.GetProperty("fileId").GetGuid());
                Assert.Equal(7200, doc.RootElement.GetProperty("surchargeCents").GetInt64());
            }

            return BuildResponse(scenario);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var transport = new ApiHttpTransport(http, diagnostics: diagnostic => recorded = diagnostic);
        var executor = new AuthenticatedApiExecutor(transport, new StaticTokenProvider("admin-token"));
        var client = new PersonalizationPrintsHttpClient(executor);

        if (scenario == "uploadFile")
        {
            var uploaded = await client.UploadFileAsync(
                new ValidatedImageUpload("dragon.png", "image/png", FakePersonalizationPrintsClient.MinimalPngBytes));
            Assert.Equal(FileId, uploaded.Id);
            Assert.Equal("DISPONIBLE", uploaded.State);
        }
        else if (scenario == "listPrints")
        {
            var page = await client.ListPrintsAsync(25, "cur-1");
            Assert.Single(page.Items);
            Assert.Equal("next-2", page.NextCursor);
            Assert.True(page.HasMore);
        }
        else if (scenario == "createPrint")
        {
            var created = await client.CreatePrintAsync(new CreatePrintInput("Dragón", "Edición limitada", FileId, 5500));
            Assert.Equal("\"etag-v1\"", created.ETag);
            Assert.Equal("Dragón", created.Value.Name);
        }
        else if (scenario == "getPrint")
        {
            var resource = await client.GetPrintAsync(PrintId);
            Assert.Equal("\"etag-v1\"", resource.ETag);
            Assert.Equal(PrintId, resource.Value.Id);
        }
        else if (scenario == "updatePrint")
        {
            var updated = await client.UpdatePrintAsync(
                PrintId,
                "\"etag-v1\"",
                new UpdatePrintInput("Dragón Nuevo", HasDescription: true, Description: null, Active: false));
            Assert.Equal("\"etag-v2\"", updated.ETag);
            Assert.False(updated.Value.Active);
            Assert.Null(updated.Value.Description);
        }
        else if (scenario == "listVersions")
        {
            var page = await client.ListPrintVersionsAsync(PrintId, 10, "vcur-1");
            Assert.Single(page.Items);
            Assert.Equal("vnext-2", page.NextCursor);
        }
        else if (scenario == "createVersion")
        {
            var version = await client.CreatePrintVersionAsync(PrintId, new CreatePrintVersionInput(1, FileId, 7200));
            Assert.Equal(2, version.Number);
            Assert.Equal(7200, version.SurchargeCents);
        }
        else if (scenario == "getVersion")
        {
            var version = await client.GetPrintVersionAsync(PrintId, VersionId);
            Assert.Equal(VersionId, version.Id);
            Assert.Equal("MXN", version.Currency);
        }
        else if (scenario == "getThumbnail")
        {
            var thumb = await client.GetThumbnailMetadataAsync(PrintId, VersionId);
            Assert.Equal("image/png", thumb.MimeType);
            Assert.Equal(256, thumb.WidthPx);
        }
        else
        {
            var link = await client.CreateThumbnailDownloadLinkAsync(PrintId, VersionId);
            Assert.Equal(FileId, link.FileId);
            Assert.Equal("https", link.DownloadUrl.Scheme);
            Assert.DoesNotContain("secret-sig", link.ToString(), StringComparison.Ordinal);
        }

        Assert.NotNull(recorded);
        Assert.Equal(openApiPath, recorded!.Route);
    }

    [Fact]
    public async Task WriteMutationsDoNotAutomaticallyRetryAfter401()
    {
        var attempts = 0;
        var handler = new DelegateHandler((_, _) =>
        {
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("""{"code":"UNAUTHORIZED"}""", Encoding.UTF8, "application/problem+json")
            });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var transport = new ApiHttpTransport(http);
        var refreshCalls = 0;
        var executor = new AuthenticatedApiExecutor(
            transport,
            new CountingRefreshTokenProvider(() => refreshCalls++));
        var client = new PersonalizationPrintsHttpClient(executor);

        await Assert.ThrowsAsync<ApiException>(() => client.UploadFileAsync(
            new ValidatedImageUpload("a.png", "image/png", FakePersonalizationPrintsClient.MinimalPngBytes)));
        await Assert.ThrowsAsync<ApiException>(() => client.CreatePrintAsync(
            new CreatePrintInput("A", null, FileId, 0)));
        await Assert.ThrowsAsync<ApiException>(() => client.UpdatePrintAsync(
            PrintId, "\"e1\"", new UpdatePrintInput(Active: false)));
        await Assert.ThrowsAsync<ApiException>(() => client.CreatePrintVersionAsync(
            PrintId, new CreatePrintVersionInput(1, FileId, 100)));

        Assert.Equal(4, attempts);
        Assert.Equal(0, refreshCalls);
    }

    [Fact]
    public async Task UpdatePrintOmitsUnchangedFieldsFromJsonBody()
    {
        string? capturedBody = null;
        var handler = new DelegateHandler(async (request, token) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(token);
            return BuildResponse("updatePrint");
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var client = new PersonalizationPrintsHttpClient(
            new AuthenticatedApiExecutor(new ApiHttpTransport(http), new StaticTokenProvider("token")));

        await client.UpdatePrintAsync(PrintId, "\"e1\"", new UpdatePrintInput(Active: false));

        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Single(doc.RootElement.EnumerateObject());
        Assert.False(doc.RootElement.GetProperty("active").GetBoolean());
    }

    [Theory]
    [InlineData("missingEtag", """{"id":"aaaaaaaa-1111-2222-3333-444444444441","name":"A","description":null,"active":true,"latestVersion":{"id":"bbbbbbbb-1111-2222-3333-444444444441","printId":"aaaaaaaa-1111-2222-3333-444444444441","number":1,"fileId":"cccccccc-1111-2222-3333-444444444441","surchargeCents":100,"currency":"MXN"}}""")]
    [InlineData("missingActive", """{"id":"aaaaaaaa-1111-2222-3333-444444444441","name":"A","description":null,"latestVersion":{"id":"bbbbbbbb-1111-2222-3333-444444444441","printId":"aaaaaaaa-1111-2222-3333-444444444441","number":1,"fileId":"cccccccc-1111-2222-3333-444444444441","surchargeCents":100,"currency":"MXN"}}""")]
    [InlineData("negativeSurcharge", """{"id":"aaaaaaaa-1111-2222-3333-444444444441","name":"A","description":null,"active":true,"latestVersion":{"id":"bbbbbbbb-1111-2222-3333-444444444441","printId":"aaaaaaaa-1111-2222-3333-444444444441","number":1,"fileId":"cccccccc-1111-2222-3333-444444444441","surchargeCents":-1,"currency":"MXN"}}""")]
    [InlineData("emptyGuid", """{"id":"00000000-0000-0000-0000-000000000000","name":"A","description":null,"active":true,"latestVersion":{"id":"bbbbbbbb-1111-2222-3333-444444444441","printId":"aaaaaaaa-1111-2222-3333-444444444441","number":1,"fileId":"cccccccc-1111-2222-3333-444444444441","surchargeCents":0,"currency":"MXN"}}""")]
    [InlineData("missingLatestVersion", """{"id":"aaaaaaaa-1111-2222-3333-444444444441","name":"A","description":null,"active":true}""")]
    [InlineData("nonPositiveVersion", """{"id":"aaaaaaaa-1111-2222-3333-444444444441","name":"A","description":null,"active":true,"latestVersion":{"id":"bbbbbbbb-1111-2222-3333-444444444441","printId":"aaaaaaaa-1111-2222-3333-444444444441","number":0,"fileId":"cccccccc-1111-2222-3333-444444444441","surchargeCents":0,"currency":"MXN"}}""")]
    public async Task InvalidPrintPayloadsThrowInvalidResponse(string caseName, string json)
    {
        var handler = new DelegateHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            if (caseName != "missingEtag")
            {
                response.Headers.ETag = new EntityTagHeaderValue("\"etag-1\"");
            }
            return Task.FromResult(response);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var client = new PersonalizationPrintsHttpClient(
            new AuthenticatedApiExecutor(new ApiHttpTransport(http), new StaticTokenProvider("token")));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetPrintAsync(PrintId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Theory]
    [InlineData("http://insecure.example/t.png", true)]
    [InlineData("https://user:pass@storage.example/t.png", true)]
    [InlineData("https://storage.example/t.png#frag", true)]
    [InlineData("https://storage.example/t.png", false)]
    public async Task ThumbnailLinkRejectsUnsafeUrlsAndMissingTimestamp(string url, bool includeTimestamp)
    {
        var json = includeTimestamp
            ? $$"""{"fileId":"{{FileId}}","expiresAt":"2026-12-10T01:00:00Z","downloadUrl":"{{url}}"}"""
            : $$"""{"fileId":"{{FileId}}","downloadUrl":"{{url}}"}""";

        var handler = new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var client = new PersonalizationPrintsHttpClient(
            new AuthenticatedApiExecutor(new ApiHttpTransport(http), new StaticTokenProvider("token")));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.CreateThumbnailDownloadLinkAsync(PrintId, VersionId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task FileMappingRejectsZeroSizeBytes()
    {
        var json = $$"""{"id":"{{FileId}}","ownerId":"{{OwnerId}}","mimeType":"image/png","sizeBytes":0,"widthPx":10,"heightPx":10,"sha256":"abc","state":"DISPONIBLE"}""";
        var handler = new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var client = new PersonalizationPrintsHttpClient(
            new AuthenticatedApiExecutor(new ApiHttpTransport(http), new StaticTokenProvider("token")));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            client.GetThumbnailMetadataAsync(PrintId, VersionId));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    private static JsonDocument LoadSpec()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Contracts", "personalization.v1.json");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static string ExpandPath(string openApiPath) =>
        openApiPath
            .Replace("{printId}", PrintId.ToString("D"), StringComparison.Ordinal)
            .Replace("{versionId}", VersionId.ToString("D"), StringComparison.Ordinal);

    private static HttpResponseMessage BuildResponse(string scenario)
    {
        var versionJson = $$"""
            {
              "id": "{{VersionId}}",
              "printId": "{{PrintId}}",
              "number": {{(scenario == "createVersion" ? 2 : 1)}},
              "fileId": "{{FileId}}",
              "surchargeCents": {{(scenario == "createVersion" ? 7200 : 5500)}},
              "currency": "MXN"
            }
            """;

        var printJson = $$"""
            {
              "id": "{{PrintId}}",
              "name": "{{(scenario == "updatePrint" ? "Dragón Nuevo" : "Dragón")}}",
              "description": {{(scenario == "updatePrint" ? "null" : "\"Edición limitada\"")}},
              "active": {{(scenario == "updatePrint" ? "false" : "true")}},
              "latestVersion": {{versionJson}}
            }
            """;

        var (status, json, etag) = scenario switch
        {
            "uploadFile" => (HttpStatusCode.Created,
                $$"""{"id":"{{FileId}}","ownerId":"{{OwnerId}}","mimeType":"image/png","sizeBytes":1024,"widthPx":512,"heightPx":512,"sha256":"abcd","state":"DISPONIBLE"}""",
                null),
            "listPrints" => (HttpStatusCode.OK,
                $$"""{"items":[{{printJson}}],"nextCursor":"next-2"}""",
                null),
            "createPrint" => (HttpStatusCode.Created, printJson, "\"etag-v1\""),
            "getPrint" => (HttpStatusCode.OK, printJson, "\"etag-v1\""),
            "updatePrint" => (HttpStatusCode.OK, printJson, "\"etag-v2\""),
            "listVersions" => (HttpStatusCode.OK,
                $$"""{"items":[{{versionJson}}],"nextCursor":"vnext-2"}""",
                null),
            "createVersion" => (HttpStatusCode.Created, versionJson, null),
            "getVersion" => (HttpStatusCode.OK, versionJson, null),
            "getThumbnail" => (HttpStatusCode.OK,
                $$"""{"id":"{{FileId}}","ownerId":"{{OwnerId}}","mimeType":"image/png","sizeBytes":800,"widthPx":256,"heightPx":256,"sha256":"abcd","state":"DISPONIBLE"}""",
                null),
            _ => (HttpStatusCode.Created,
                $$"""{"fileId":"{{FileId}}","expiresAt":"2026-12-10T01:00:00Z","downloadUrl":"https://storage.clusterjam.example/thumbs/t.png?token=secret-sig"}""",
                null)
        };

        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        if (etag is not null)
        {
            response.Headers.ETag = new EntityTagHeaderValue(etag);
        }
        return response;
    }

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

        public Task<string> RefreshAccessTokenAsync(
            string failedAccessToken,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(accessToken);
    }

    private sealed class CountingRefreshTokenProvider(Action onRefresh) : ISessionTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("expired-token");

        public Task<string> RefreshAccessTokenAsync(
            string failedAccessToken,
            CancellationToken cancellationToken = default)
        {
            onRefresh();
            return Task.FromResult("new-token");
        }
    }
}
