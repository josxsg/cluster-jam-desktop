using System.Net;
using System.Net.Http;
using System.Text;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Http;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class SessionSecurityTests
{
    [Fact]
    public async Task ClientRoleLoginRevokesSessionImmediatelyAndNeverRenewsInBackground()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        var fake = new FakeAuthClient(clock)
        {
            Role = "cliente",
            Expiration = clock.GetUtcNow().AddSeconds(10)
        };
        var service = new AuthenticationService(fake, clock);
        using var viewModel = new AuthenticationViewModel(service)
        {
            Email = "client@example.com",
            Password = "Password123!"
        };

        await viewModel.SubmitCommand.ExecuteAsync();

        Assert.Equal(AuthScreen.Restricted, viewModel.Screen);
        Assert.Equal("admin@example.com", viewModel.SignedInEmail);
        Assert.False(viewModel.IsError);
        Assert.Null(service.Identity);
        Assert.False(service.HasActiveSession);
        Assert.Equal(1, fake.LogoutCount);
        await Assert.ThrowsAsync<ApiException>(() => service.GetAccessTokenAsync());

        await viewModel.MaintainSessionAsync();
        Assert.Equal(0, fake.RenewalCount);
    }

    [Fact]
    public async Task UnknownRoleLoginAlsoRevokesRemoteSession()
    {
        var fake = new FakeAuthClient { Role = "owner" };
        var service = new AuthenticationService(fake);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            service.LoginAsync("owner@example.com", "Password123!"));

        Assert.Equal("INVALID_APP_ROLE", error.Code);
        Assert.Equal(1, fake.LogoutCount);
        Assert.Null(service.Identity);
    }

    [Fact]
    public async Task SessionRemainsActiveAfterExtendedInactivity()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        var fake = new FakeAuthClient(clock)
        {
            Expiration = clock.GetUtcNow().AddMinutes(45)
        };
        var service = new AuthenticationService(fake, clock);
        using var viewModel = new AuthenticationViewModel(service)
        {
            Email = "admin@example.com",
            Password = "Password123!"
        };

        await viewModel.SubmitCommand.ExecuteAsync();
        Assert.Equal(AuthScreen.Administration, viewModel.Screen);

        clock.Advance(TimeSpan.FromHours(8));
        await viewModel.MaintainSessionAsync();

        Assert.Equal(AuthScreen.Administration, viewModel.Screen);
        Assert.True(service.HasActiveSession);
        Assert.Equal(SessionEndReason.None, service.LastEndReason);
        Assert.Equal(0, fake.LogoutCount);
        Assert.Equal(1, fake.RenewalCount);
        Assert.Equal("rotated-access-token", await service.GetAccessTokenAsync());
    }

    [Fact]
    public async Task ProactiveRenewalWorksWithoutUserActivity()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        var fake = new FakeAuthClient(clock)
        {
            Expiration = clock.GetUtcNow().AddMinutes(40)
        };
        var service = new AuthenticationService(fake, clock);
        await service.LoginAsync("admin@example.com", "Password123!");

        clock.Advance(TimeSpan.FromMinutes(20));

        clock.Advance(TimeSpan.FromMinutes(20));
        await service.MaintainSessionAsync();

        Assert.True(service.HasActiveSession);
        Assert.Equal(1, fake.RenewalCount);
        Assert.Equal(0, fake.LogoutCount);
    }

    [Fact]
    public async Task ConcurrentUnauthorizedRetriesRotateRefreshTokenOnlyOnce()
    {
        var fake = new FakeAuthClient();
        var service = new AuthenticationService(fake);
        await service.LoginAsync("admin@example.com", "Password123!");

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.BeforeRenewal = () => release.Task;

        var initial401s = 0;
        var allInitialAttemptsArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requestsSeen = 0;
        var handler = new DelegateHandler(async (request, token) =>
        {
            Interlocked.Increment(ref requestsSeen);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(token);
            Assert.Contains("\"name\":\"Camiseta\"", body);

            if (request.Headers.Authorization?.Parameter == "access-token")
            {
                if (Interlocked.Increment(ref initial401s) == 10)
                {
                    allInitialAttemptsArrived.TrySetResult();
                }
                await allInitialAttemptsArrived.Task;
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent("""{"code":"UNAUTHORIZED"}""", Encoding.UTF8,
                        "application/problem+json")
                };
            }

            Assert.Equal("rotated-access-token", request.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://clusterjam.example/") };
        var transport = new ApiHttpTransport(http);
        var executor = new AuthenticatedApiExecutor(transport, service);

        var tasks = Enumerable.Range(0, 10).Select(_ => executor.SendAsync<OkPayload>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/products",
            RouteTemplate = "/api/v1/admin/products",
            ExpectedStatuses = [HttpStatusCode.OK],
            ContentFactory = ApiRequest.JsonBody(new
            {
                name = "Camiseta"
            })
        })).ToArray();

        await allInitialAttemptsArrived.Task;
        release.SetResult();
        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, response => Assert.True(response.Value.Ok));
        Assert.Equal(1, fake.RenewalCount);
        Assert.Equal(20, requestsSeen);
    }

    [Fact]
    public async Task ShutdownBestEffortLogoutRespectsShortTimeoutAndSwallowsErrors()
    {
        var fake = new FakeAuthClient
        {
            BeforeLogout = token => Task.Delay(Timeout.Infinite, token)
        };
        var service = new AuthenticationService(fake);
        await service.LoginAsync("admin@example.com", "Password123!");

        await service.LogoutBestEffortAsync(TimeSpan.FromMilliseconds(80));

        Assert.Null(service.Identity);
        Assert.False(service.HasActiveSession);
        Assert.Equal(1, fake.LogoutCount);
    }

    [Fact]
    public async Task NewProcessSessionStartsAtLoginAfterShutdown()
    {
        var fake = new FakeAuthClient();
        var original = new AuthenticationService(fake);
        await original.LoginAsync("admin@example.com", "Password123!");
        Assert.True(original.HasActiveSession);

        await original.LogoutBestEffortAsync(TimeSpan.FromSeconds(1));
        Assert.False(original.HasActiveSession);
        Assert.Null(original.Identity);

        var reopened = new AuthenticationService(fake);
        using var shell = new ShellViewModel(reopened);
        Assert.True(shell.ShowAuthentication);
        Assert.Equal(AuthScreen.Login, shell.Authentication.Screen);
        await Assert.ThrowsAsync<ApiException>(() => reopened.GetAccessTokenAsync());
        Assert.Equal(1, fake.LoginCount);
        Assert.Equal(1, fake.LogoutCount);
    }

    private sealed record OkPayload(bool Ok);

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
