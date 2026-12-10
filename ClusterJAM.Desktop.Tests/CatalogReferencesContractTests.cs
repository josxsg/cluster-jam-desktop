using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Catalog;
using ClusterJAM.Desktop.Data.Http;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogReferencesContractTests
{
    [Theory]
    [InlineData("GetColor")]
    [InlineData("CreateColor")]
    [InlineData("EditColor")]
    [InlineData("GetType")]
    [InlineData("CreateType")]
    [InlineData("EditType")]
    public async Task ReadsRenewOnceButWritesAreNeverReplayedOnUnauthorized(string operation)
    {
        var tokens = new Tokens();
        var count = 0;
        using var http = Http((request, _) =>
        {
            count++;
            Assert.Equal(count == 1 ? "Bearer old-token" : "Bearer new-token",
                request.Headers.Authorization!.ToString());
            return Task.FromResult(count == 1 ? Problem(401)
                : Success(operation.EndsWith("Type", StringComparison.Ordinal)));
        });
        var client = Client(http, tokens);
        if (operation.StartsWith("Get", StringComparison.Ordinal))
        {
            await Invoke(client, operation);
            Assert.Equal(2, count);
            Assert.Equal(1, tokens.Refreshes);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ApiException>(() => Invoke(client, operation));
            Assert.Equal(401, error.Status);
            Assert.Equal(1, count);
            Assert.Equal(0, tokens.Refreshes);
        }
    }

    [Theory]
    [InlineData(false, 409)]
    [InlineData(false, 412)]
    [InlineData(false, 428)]
    [InlineData(false, 422)]
    [InlineData(false, 403)]
    [InlineData(false, 503)]
    [InlineData(true, 409)]
    [InlineData(true, 412)]
    [InlineData(true, 428)]
    [InlineData(true, 422)]
    [InlineData(true, 403)]
    [InlineData(true, 503)]
    public async Task ReferenceEditsPreserveRevisionAndSanitizedProblemDetailsWithoutRetry(bool type, int status)
    {
        var count = 0;
        using var http = Http((request, _) =>
        {
            count++;
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal("\"reference-1\"", request.Headers.IfMatch.Single().ToString());
            return Task.FromResult(Problem(status));
        });
        var error = await Assert.ThrowsAsync<ApiException>(() => Invoke(Client(http), type ? "EditType" : "EditColor"));
        Assert.Equal(status, error.Status);
        Assert.Equal("TEST_ERROR", error.Code);
        Assert.Single(error.ValidationErrors);
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", error.TraceId);
        Assert.DoesNotContain("private-database-detail", error.ToString());
        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData(false, "missingEtag")]
    [InlineData(false, "weakEtag")]
    [InlineData(false, "badId")]
    [InlineData(false, "emptyName")]
    [InlineData(false, "emptyHex")]
    [InlineData(false, "wrongStatus")]
    [InlineData(true, "missingEtag")]
    [InlineData(true, "weakEtag")]
    [InlineData(true, "badId")]
    [InlineData(true, "emptyName")]
    [InlineData(true, "wrongStatus")]
    public async Task IncompleteOrUnexpectedReferenceResponsesAreRejected(bool type, string scenario)
    {
        using var http = Http((_, _) =>
        {
            var response = Success(type);
            if (scenario == "missingEtag")
            {
                response.Headers.ETag = null;
            }
            if (scenario == "weakEtag")
            {
                response.Headers.ETag = new EntityTagHeaderValue("\"reference-1\"", true);
            }
            if (scenario == "badId")
            {
                response.Content = Json("""{"id":0,"name":"Azul","hex":"#AABBCC"}""");
            }
            if (scenario == "emptyName")
            {
                response.Content = Json("""{"id":1,"name":"","hex":"#AABBCC"}""");
            }
            if (scenario == "emptyHex")
            {
                response.Content = Json("""{"id":1,"name":"Azul","hex":""}""");
            }
            if (scenario == "wrongStatus")
            {
                response.StatusCode = HttpStatusCode.Created;
            }
            return Task.FromResult(response);
        });
        var error = await Assert.ThrowsAsync<ApiException>(() => Invoke(Client(http), type ? "GetType" : "GetColor"));
        Assert.Equal("INVALID_RESPONSE", error.Code);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 32768)]
    [InlineData(true, 0)]
    [InlineData(true, 32768)]
    public async Task InvalidReferenceIdsNeverReachHttp(bool type, int id)
    {
        using var http = Http((_, _) => throw new InvalidOperationException("HTTP must not be reached"));
        var service = new CatalogService(Client(http), new FakeMediaDownloader());
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            if (type)
            {
                await service.GetTypeAsync(id);
            }
            else
            {
                await service.GetColorAsync(id);
            }
        });
    }

    private static Task Invoke(CatalogHttpClient client, string operation) => operation switch
    {
        "GetColor" => client.GetColorAsync(1),
        "CreateColor" => client.CreateColorAsync(new ColorInput("Azul", "#AABBCC")),
        "EditColor" => client.EditColorAsync(1, "\"reference-1\"", new ColorInput("Azul", "#AABBCC")),
        "GetType" => client.GetTypeAsync(1),
        "CreateType" => client.CreateTypeAsync(new GarmentTypeInput("Playera")),
        "EditType" => client.EditTypeAsync(1, "\"reference-1\"", new GarmentTypeInput("Playera")),
        _ => throw new ArgumentException("Unknown reference operation")
    };

    private static HttpClient Http(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Handler(send))
        {
            BaseAddress = new Uri("https://clusterjam.example/")
        };

    private static CatalogHttpClient Client(HttpClient http, Tokens? tokens = null) =>
        new(new AuthenticatedApiExecutor(new ApiHttpTransport(http), tokens ?? new Tokens()));

    private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");

    private static HttpResponseMessage Success(bool type)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = Json(type ? """{"id":1,"name":"Playera"}""" : """{"id":1,"name":"Azul","hex":"#AABBCC"}""")
        };
        response.Headers.ETag = new EntityTagHeaderValue("\"reference-1\"");
        return response;
    }

    private static HttpResponseMessage Problem(int status) => new((HttpStatusCode)status)
    {
        Content = new StringContent($$"""
            {"title":"Error","status":{{status}},"code":"TEST_ERROR","detail":"private-database-detail",
             "traceId":"4bf92f3577b34da6a3ce929d0e0e4736","errors":["name: invalid value"]}
            """, Encoding.UTF8, "application/problem+json")
    };

    private sealed class Tokens : ISessionTokenProvider
    {
        public int Refreshes
        {
            get; private set;
        }
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("old-token");
        public Task<string> RefreshAccessTokenAsync(string rejectedAccessToken,
            CancellationToken cancellationToken = default)
        {
            Refreshes++;
            return Task.FromResult("new-token");
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            send(request, token);
    }
}
