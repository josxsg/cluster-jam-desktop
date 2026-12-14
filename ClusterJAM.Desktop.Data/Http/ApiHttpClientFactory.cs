using ClusterJAM.Desktop.Data.Configuration;

namespace ClusterJAM.Desktop.Data.Http;

public static class ApiHttpClientFactory
{
    public const long DefaultApiMaxResponseBufferBytes = 2 * 1024 * 1024;
    public const long DefaultMediaMaxResponseBufferBytes = SignedMediaHttpClient.MaxAllowedBytes;
    public const int MinimumUploadTimeoutSeconds = 60;

    public static HttpClient Create(ApiSettings settings)
    {
        var baseUri = settings.GetBaseUri();
        var sockets = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        // Use the operating system's TLS trust, including hostname and chain validation.
        return new HttpClient(sockets)
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromSeconds(Math.Max(settings.TimeoutSeconds, MinimumUploadTimeoutSeconds)),
            MaxResponseContentBufferSize = DefaultApiMaxResponseBufferBytes
        };
    }

    // Separate client for external signed storage URLs (*.supabase.co): uses Windows OS TLS trust
    // and never attaches API Bearer credentials.
    public static HttpClient CreateSignedMediaClient(int timeoutSeconds = 30)
    {
        var sockets = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        return new HttpClient(sockets)
        {
            Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 120)),
            MaxResponseContentBufferSize = DefaultMediaMaxResponseBufferBytes
        };
    }
}
