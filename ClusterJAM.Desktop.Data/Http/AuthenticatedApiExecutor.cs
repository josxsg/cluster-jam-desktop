using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Data.Http;

public sealed class AuthenticatedApiExecutor(ApiHttpTransport transport, ISessionTokenProvider tokenProvider)
{
    public async Task<ApiResponse<T>> SendAsync<T>(ApiRequest request, CancellationToken cancellationToken = default)
    {
        var accessToken = await tokenProvider.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await transport.SendAsync<T>(request, accessToken, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException error) when (error.Status == 401 && request.AllowUnauthorizedRetry)
        {
            var renewedToken = await tokenProvider.RefreshAccessTokenAsync(accessToken, cancellationToken)
                .ConfigureAwait(false);
            return await transport.SendAsync<T>(request, renewedToken, cancellationToken).ConfigureAwait(false);
        }
    }
}
