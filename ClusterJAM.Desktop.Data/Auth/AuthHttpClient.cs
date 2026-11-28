using System.Net;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Auth;

public sealed class AuthHttpClient(ApiHttpTransport transport, TimeProvider? timeProvider = null) : IAuthClient
{
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];
    private static readonly HttpStatusCode[] NoContentOnly = [HttpStatusCode.NoContent];

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public AuthHttpClient(
        HttpClient httpClient,
        TimeProvider? timeProvider = null,
        Action<HttpDiagnostic>? diagnostics = null)
        : this(new ApiHttpTransport(httpClient, defaultTimeout: null, timeProvider: timeProvider,
            diagnostics: diagnostics), timeProvider)
    {
    }

    public Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellationToken) =>
        SendSessionAsync("api/v1/sessions", new LoginRequestDto(email, password), cancellationToken);

    public async Task RequestPasswordRecoveryAsync(string email, CancellationToken cancellationToken) =>
        _ = await transport.SendAsync<MessageResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/password-recovery-requests",
            RouteTemplate = "/api/v1/password-recovery-requests",
            ExpectedStatuses = OkOnly,
            ContentFactory = ApiRequest.JsonBody(new PasswordRecoveryRequestDto(email)),
            AllowUnauthorizedRetry = false
        }, cancellationToken: cancellationToken).ConfigureAwait(false);

    public async Task RecoverPasswordAsync(string email, string code, string newPassword,
        CancellationToken cancellationToken) =>
        _ = await transport.SendAsync<object>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/password-recoveries",
            RouteTemplate = "/api/v1/password-recoveries",
            ExpectedStatuses = NoContentOnly,
            ContentFactory = ApiRequest.JsonBody(new RecoverPasswordRequestDto(email, code, newPassword)),
            AllowUnauthorizedRetry = false
        }, cancellationToken: cancellationToken).ConfigureAwait(false);

    public Task<AuthSession> RenewAsync(string refreshToken, CancellationToken cancellationToken) =>
        SendSessionAsync("api/v1/session-renewals", new RefreshSessionRequestDto(refreshToken), cancellationToken);

    public async Task<AuthIdentity> GetIdentityAsync(string accessToken, CancellationToken cancellationToken)
    {
        var response = await transport.SendAsync<IdentityResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = "api/v1/sessions/current",
            RouteTemplate = "/api/v1/sessions/current",
            ExpectedStatuses = OkOnly,
            AllowUnauthorizedRetry = false
        }, accessToken, cancellationToken).ConfigureAwait(false);

        var dto = response.Value;
        if (dto.UserId == Guid.Empty || string.IsNullOrWhiteSpace(dto.Email))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        if (dto.AppRole is not ("cliente" or "administrador"))
        {
            throw new ApiException("INVALID_APP_ROLE", 403);
        }
        return new AuthIdentity(dto.UserId, dto.Email, dto.AppRole);
    }

    public async Task LogoutAsync(string accessToken, CancellationToken cancellationToken) =>
        _ = await transport.SendAsync<object>(new ApiRequest
        {
            Method = HttpMethod.Delete,
            RelativeUri = "api/v1/sessions/current",
            RouteTemplate = "/api/v1/sessions/current",
            ExpectedStatuses = NoContentOnly,
            AllowUnauthorizedRetry = false
        }, accessToken, cancellationToken).ConfigureAwait(false);

    private async Task<AuthSession> SendSessionAsync<TBody>(string route, TBody body,
        CancellationToken cancellationToken)
    {
        var response = await transport.SendAsync<SessionResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = route,
            RouteTemplate = "/" + route,
            ExpectedStatuses = OkOnly,
            ContentFactory = ApiRequest.JsonBody(body),
            AllowUnauthorizedRetry = false
        }, cancellationToken: cancellationToken).ConfigureAwait(false);

        var payload = response.Value;
        if (payload.UserId == Guid.Empty || string.IsNullOrWhiteSpace(payload.Email)
            || string.IsNullOrWhiteSpace(payload.AccessToken) || string.IsNullOrWhiteSpace(payload.RefreshToken)
            || payload.RefreshToken.Length > 4096 || !double.IsFinite(payload.ExpiresIn)
            || payload.ExpiresIn is <= 0 or > 31536000
            || !string.Equals(payload.TokenType, "bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new ApiException("INVALID_RESPONSE");
        }
        return new AuthSession
        {
            UserId = payload.UserId,
            Email = payload.Email,
            AccessToken = payload.AccessToken,
            RefreshToken = payload.RefreshToken,
            ExpiresAt = _timeProvider.GetUtcNow().AddSeconds(payload.ExpiresIn)
        };
    }
}
