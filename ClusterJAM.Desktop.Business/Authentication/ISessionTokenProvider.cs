namespace ClusterJAM.Desktop.Business.Authentication;

public interface ISessionTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
    Task<string> RefreshAccessTokenAsync(string rejectedAccessToken, CancellationToken cancellationToken = default);
}
