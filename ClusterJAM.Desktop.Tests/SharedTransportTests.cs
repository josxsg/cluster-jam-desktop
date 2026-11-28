using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Configuration;
using ClusterJAM.Desktop.Data.Http;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class SharedTransportTests
{
    [Fact]
    public async Task ProblemDetailsCapturesAndSanitizesValidationErrorsWithoutLeakingDetail()
    {
        using var http = CreateHttp((_, _) => Task.FromResult(new HttpResponseMessage(
            HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent("""
                {
                    "code": "UNPROCESSABLE_ENTITY",
                    "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
                    "detail": "sensitive-server-detail",
                    "errors": ["  sku: invalid value  ", "", "basePriceCents: invalid value"]
                }
                """, Encoding.UTF8, "application/problem+json")
        }));
        var transport = new ApiHttpTransport(http);

        var error = await Assert.ThrowsAsync<ApiException>(() => transport.SendAsync<object>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/products",
            RouteTemplate = "/api/v1/admin/products",
            ExpectedStatuses = [HttpStatusCode.Created]
        }));

        Assert.Equal(422, error.Status);
        Assert.Equal("UNPROCESSABLE_ENTITY", error.Code);
        Assert.Equal(["sku: invalid value", "basePriceCents: invalid value"], error.ValidationErrors);
        Assert.DoesNotContain("sensitive", error.ToString());
    }

    [Fact]
    public async Task TransportSendsConditionalAndIdempotencyHeadersAndReadsResponseMetadata()
    {
        var idempotencyKey = Guid.Parse("22222222-2222-4222-8222-222222222222");
        using var http = CreateHttp((request, _) =>
        {
            Assert.Equal("\"p-11111111-1111-4111-8111-111111111111-3\"",
                request.Headers.GetValues("If-Match").Single());
            Assert.Equal("*", request.Headers.GetValues("If-None-Match").Single());
            Assert.Equal(idempotencyKey.ToString("D"), request.Headers.GetValues("Idempotency-Key").Single());
            Assert.Equal("Bearer admin-token", request.Headers.Authorization?.ToString());

            var response = new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"id":"ok"}""", Encoding.UTF8, "application/json")
            };
            response.Headers.ETag = new EntityTagHeaderValue("\"p-11111111-1111-4111-8111-111111111111-4\"");
            response.Headers.Location = new Uri("/api/v1/admin/products/11111111-1111-4111-8111-111111111111",
                UriKind.Relative);
            response.Headers.TryAddWithoutValidation("Idempotency-Replayed", "true");
            return Task.FromResult(response);
        });
        var transport = new ApiHttpTransport(http);

        var result = await transport.SendAsync<IdPayload>(new ApiRequest
        {
            Method = HttpMethod.Put,
            RelativeUri = "api/v1/admin/products/11111111-1111-4111-8111-111111111111",
            RouteTemplate = "/api/v1/admin/products/{productId}",
            ExpectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Created],
            IfMatch = "\"p-11111111-1111-4111-8111-111111111111-3\"",
            IfNoneMatch = "*",
            IdempotencyKey = idempotencyKey
        }, accessToken: "admin-token");

        Assert.Equal("ok", result.Value.Id);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.Equal("\"p-11111111-1111-4111-8111-111111111111-4\"", result.ETag);
        Assert.Equal("/api/v1/admin/products/11111111-1111-4111-8111-111111111111", result.Location?.OriginalString);
        Assert.True(result.IdempotencyReplayed);
    }

    [Fact]
    public async Task DiagnosticsRecordsSanitizedRouteTemplateInsteadOfResourceIdsOrQuery()
    {
        HttpDiagnostic? recorded = null;
        using var http = CreateHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"id":"ok"}""", Encoding.UTF8, "application/json")
        }));
        var transport = new ApiHttpTransport(http, diagnostics: diagnostic => recorded = diagnostic);

        await transport.SendAsync<IdPayload>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = "api/v1/admin/products/11111111-1111-4111-8111-111111111111?limit=20&after=secret",
            RouteTemplate = "/api/v1/admin/products/{productId}",
            ExpectedStatuses = [HttpStatusCode.OK]
        });

        Assert.NotNull(recorded);
        Assert.Equal("/api/v1/admin/products/{productId}", recorded!.Route);
        Assert.DoesNotContain("11111111", recorded.Route);
        Assert.DoesNotContain("secret", recorded.Route);
    }

    [Fact]
    public async Task SignedMediaClientDownloadsWithoutAuthorizationAndEnforcesLimits()
    {
        HttpDiagnostic? recorded = null;
        var payload = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        using var http = CreateHttp((request, _) =>
        {
            Assert.Null(request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(payload))
            });
        });
        var mediaClient = new SignedMediaHttpClient(http, diagnostic => recorded = diagnostic);
        var signedUrl = new Uri("https://demo.supabase.co/storage/v1/object/sign/catalog-photos/a.png?token=secret123");

        var bytes = await mediaClient.DownloadAsync(signedUrl, 1024);

        Assert.Equal(payload, bytes);
        Assert.NotNull(recorded);
        Assert.Equal("/storage/signed-media", recorded!.Route);
        Assert.DoesNotContain("secret123", recorded.Route);

        var tooLarge = await Assert.ThrowsAsync<ApiException>(() => mediaClient.DownloadAsync(signedUrl, 4));
        Assert.Equal(413, tooLarge.Status);
        Assert.Equal("PAYLOAD_TOO_LARGE", tooLarge.Code);

        var insecure = await Assert.ThrowsAsync<ApiException>(() =>
            mediaClient.DownloadAsync(new Uri("http://demo.supabase.co/a.png"), 1024));
        Assert.Equal("INVALID_RESPONSE", insecure.Code);
    }

    [Fact]
    public void ClientFactoryConfiguresCatalogBufferTimeoutAndIndependentSignedMediaClient()
    {
        using var apiClient = ApiHttpClientFactory.Create(new ApiSettings
        {
            BaseUrl = "https://localhost:8443/",
            TimeoutSeconds = 20
        });
        using var mediaClient = ApiHttpClientFactory.CreateSignedMediaClient();

        Assert.Equal(ApiHttpClientFactory.DefaultApiMaxResponseBufferBytes, apiClient.MaxResponseContentBufferSize);
        Assert.True(apiClient.Timeout >= TimeSpan.FromSeconds(ApiHttpClientFactory.MinimumUploadTimeoutSeconds));
        Assert.Equal(ApiHttpClientFactory.DefaultMediaMaxResponseBufferBytes,
            mediaClient.MaxResponseContentBufferSize);
        Assert.Null(mediaClient.BaseAddress);
    }

    private sealed record IdPayload(string Id);

    private static HttpClient CreateHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new DelegateHandler(send))
        {
            BaseAddress = new Uri("https://clusterjam.example/"),
            Timeout = TimeSpan.FromSeconds(5)
        };

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
