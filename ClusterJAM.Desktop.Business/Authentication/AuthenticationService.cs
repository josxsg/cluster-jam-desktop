using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Business.Authentication;

public sealed class AuthenticationService(
    IAuthClient client,
    TimeProvider? timeProvider = null,
    TimeSpan? idleTimeout = null) : ISessionTokenProvider
{
    public static readonly TimeSpan DefaultIdleTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan BestEffortRevocationTimeout = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly TimeSpan _idleTimeout = ValidateIdleTimeout(idleTimeout ?? DefaultIdleTimeout);
    private readonly SemaphoreSlim _sessionGate = new(1, 1);
    private AuthSession? _session;
    private ApiException? _renewalFailure;
    private long _lastActivityUtcTicks;

    public AuthIdentity? Identity
    {
        get; private set;
    }

    public string? RestrictedEmail
    {
        get; private set;
    }

    public SessionEndReason LastEndReason
    {
        get; private set;
    }

    public bool HasActiveSession => _session is not null && Identity?.IsAdministrator == true;

    public event EventHandler? SessionChanged;

    public void RecordActivity()
    {
        if (HasActiveSession)
        {
            Volatile.Write(ref _lastActivityUtcTicks, _timeProvider.GetUtcNow().UtcTicks);
        }
    }

    public Task LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        AuthValidation.Password(password, false);
        var normalizedEmail = AuthValidation.Email(email);
        return StartSessionAsync(token => client.LoginAsync(normalizedEmail, password, token), cancellationToken);
    }

    public Task RequestRecoveryAsync(string email, CancellationToken cancellationToken = default) =>
        client.RequestPasswordRecoveryAsync(AuthValidation.Email(email), cancellationToken);

    public async Task RecoverPasswordAsync(string email, string code, string password,
        CancellationToken cancellationToken = default)
    {
        AuthValidation.Password(password, true);
        await client.RecoverPasswordAsync(AuthValidation.Email(email), AuthValidation.Code(code), password,
            cancellationToken);
        await ForgetSessionAsync(cancellationToken);
    }

    private async Task StartSessionAsync(Func<CancellationToken, Task<AuthSession>> authenticate,
        CancellationToken cancellationToken)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            ClearSession(SessionEndReason.None);
            var session = await authenticate(cancellationToken);
            AuthIdentity identity;
            try
            {
                // Authorization comes from the current server identity, never an unverified JWT claim.
                identity = await client.GetIdentityAsync(session.AccessToken, cancellationToken);
            }
            catch
            {
                await RevokeBestEffortAsync(session.AccessToken, cancellationToken);
                throw;
            }
            await EnsureAdministratorOrRevokeAsync(session, identity, cancellationToken);
            _session = session;
            Identity = identity;
            RestrictedEmail = null;
            LastEndReason = SessionEndReason.None;
            Volatile.Write(ref _lastActivityUtcTicks, _timeProvider.GetUtcNow().UtcTicks);
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task<AuthIdentity> CheckIdentityAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            await EnsureNotIdleExpiredAsync(cancellationToken);
            // This explicit user action allows one new attempt after a transient renewal failure.
            _renewalFailure = null;
            await EnsureSessionAsync(cancellationToken);
            AuthIdentity identity;
            try
            {
                identity = await client.GetIdentityAsync(_session!.AccessToken, cancellationToken);
            }
            catch (ApiException error) when (error.Status == 401)
            {
                await RenewCoreAsync(cancellationToken);
                identity = await client.GetIdentityAsync(_session!.AccessToken, cancellationToken);
            }
            await EnsureAdministratorOrRevokeAsync(_session!, identity, cancellationToken);
            Identity = identity;
            RestrictedEmail = null;
            LastEndReason = SessionEndReason.None;
            Volatile.Write(ref _lastActivityUtcTicks, _timeProvider.GetUtcNow().UtcTicks);
            SessionChanged?.Invoke(this, EventArgs.Empty);
            return identity;
        }
        catch (ApiException error) when (error.Status is 401 or 403 && error.Code != "ADMIN_ROLE_REQUIRED"
            && error.Code != "SESSION_IDLE_TIMEOUT")
        {
            ClearSession(SessionEndReason.SessionExpired);
            throw;
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            await EnsureNotIdleExpiredAsync(cancellationToken);
            await EnsureSessionAsync(cancellationToken);
            EnsureActiveAdministrator();
            Volatile.Write(ref _lastActivityUtcTicks, _timeProvider.GetUtcNow().UtcTicks);
            return _session!.AccessToken;
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task<string> RefreshAccessTokenAsync(string rejectedAccessToken,
        CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            await EnsureNotIdleExpiredAsync(cancellationToken);
            if (_session is null)
            {
                throw new ApiException("SESSION_EXPIRED", 401);
            }
            EnsureActiveAdministrator();
            if (_renewalFailure is not null)
            {
                throw _renewalFailure;
            }
            if (string.Equals(_session.AccessToken, rejectedAccessToken, StringComparison.Ordinal))
            {
                await RenewCoreAsync(cancellationToken);
            }
            EnsureActiveAdministrator();
            Volatile.Write(ref _lastActivityUtcTicks, _timeProvider.GetUtcNow().UtcTicks);
            return _session!.AccessToken;
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task MaintainSessionAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            if (_session is null)
            {
                return;
            }
            await EnsureNotIdleExpiredAsync(cancellationToken);
            EnsureActiveAdministrator();
            // Background ticks do not count as user activity and do not auto-retry transient renewal errors.
            await EnsureSessionAsync(cancellationToken);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public void ClearTransientRenewalFailure()
    {
        _sessionGate.Wait();
        try
        {
            _renewalFailure = null;
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    private async Task EnsureSessionAsync(CancellationToken cancellationToken)
    {
        if (_session is null)
        {
            throw new ApiException("SESSION_EXPIRED", 401);
        }
        if (_renewalFailure is not null)
        {
            throw _renewalFailure;
        }
        if (_session.ExpiresAt <= _timeProvider.GetUtcNow().AddSeconds(60))
        {
            await RenewCoreAsync(cancellationToken);
        }
    }

    private async Task EnsureNotIdleExpiredAsync(CancellationToken cancellationToken)
    {
        if (_session is null)
        {
            return;
        }
        var lastActivityTicks = Volatile.Read(ref _lastActivityUtcTicks);
        var elapsed = _timeProvider.GetUtcNow().UtcTicks - lastActivityTicks;
        if (elapsed >= _idleTimeout.Ticks)
        {
            var accessToken = _session.AccessToken;
            ClearSession(SessionEndReason.IdleTimeout);
            await RevokeBestEffortAsync(accessToken, cancellationToken);
            throw new ApiException("SESSION_IDLE_TIMEOUT", 401);
        }
    }

    private async Task RenewCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            var renewed = await client.RenewAsync(_session!.RefreshToken, cancellationToken);
            if (renewed.UserId != _session.UserId)
            {
                await RevokeBestEffortAsync(renewed.AccessToken, cancellationToken);
                throw new ApiException("INVALID_RESPONSE", 401);
            }
            _session = renewed;
            var identity = await client.GetIdentityAsync(renewed.AccessToken, cancellationToken);
            await EnsureAdministratorOrRevokeAsync(renewed, identity, cancellationToken);
            Identity = identity;
            RestrictedEmail = null;
            LastEndReason = SessionEndReason.None;
            SessionChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (ApiException error) when (error.Code is "ADMIN_ROLE_REQUIRED" or "SESSION_IDLE_TIMEOUT")
        {
            throw;
        }
        catch (ApiException error) when (error.Status is 401 or 403)
        {
            ClearSession(SessionEndReason.SessionExpired);
            throw;
        }
        catch (ApiException error)
        {
            _renewalFailure = error;
            throw;
        }
        // No automatic POST retries: the provider may already have consumed the refresh token.
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            var session = _session;
            ClearSession(SessionEndReason.ManualLogout);
            if (session is not null)
            {
                // Even a 401 cannot prove remote revocation: an expired access token may have
                // an active refresh token. Let presentation distinguish local close from revocation.
                await client.LogoutAsync(session.AccessToken, cancellationToken);
            }
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    public async Task LogoutBestEffortAsync(TimeSpan timeout)
    {
        AuthSession? session;
        await _sessionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            session = _session;
            ClearSession(SessionEndReason.ManualLogout);
        }
        finally
        {
            _sessionGate.Release();
        }

        if (session is null)
        {
            return;
        }

        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await client.LogoutAsync(session.AccessToken, cts.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ApiException or OperationCanceledException)
        {
            // Best-effort revocation when closing the desktop window.
        }
    }

    public async Task ForgetSessionAsync(CancellationToken cancellationToken = default)
    {
        await _sessionGate.WaitAsync(cancellationToken);
        try
        {
            ClearSession(SessionEndReason.None);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    private async Task EnsureAdministratorOrRevokeAsync(AuthSession session, AuthIdentity identity,
        CancellationToken cancellationToken)
    {
        if (identity.UserId != session.UserId || identity.AppRole is not ("cliente" or "administrador"))
        {
            ClearSession(SessionEndReason.SessionExpired);
            await RevokeBestEffortAsync(session.AccessToken, cancellationToken);
            throw new ApiException("INVALID_APP_ROLE", 403);
        }

        if (!identity.IsAdministrator)
        {
            ClearSession(SessionEndReason.RoleRestricted, restrictedEmail: identity.Email);
            await RevokeBestEffortAsync(session.AccessToken, cancellationToken);
            throw new ApiException("ADMIN_ROLE_REQUIRED", 403);
        }
    }

    private void EnsureActiveAdministrator()
    {
        if (_session is null || Identity is null)
        {
            throw new ApiException("SESSION_EXPIRED", 401);
        }
        if (!Identity.IsAdministrator)
        {
            ClearSession(SessionEndReason.RoleRestricted, restrictedEmail: Identity.Email);
            throw new ApiException("ADMIN_ROLE_REQUIRED", 403);
        }
    }

    private async Task RevokeBestEffortAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(BestEffortRevocationTimeout);
        try
        {
            await client.LogoutAsync(accessToken, cts.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ApiException or OperationCanceledException)
        {
            // Best-effort revocation must not leave non-admin or expired tokens in memory.
        }
    }

    private void ClearSession(SessionEndReason reason, string? restrictedEmail = null)
    {
        _session = null;
        _renewalFailure = null;
        Identity = null;
        RestrictedEmail = restrictedEmail;
        LastEndReason = reason;
        Volatile.Write(ref _lastActivityUtcTicks, 0);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    private static TimeSpan ValidateIdleTimeout(TimeSpan timeout) =>
        timeout > TimeSpan.Zero ? timeout : throw new ArgumentOutOfRangeException(nameof(timeout));
}
