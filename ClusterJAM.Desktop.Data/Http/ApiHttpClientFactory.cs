using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
        HttpMessageHandler handler = sockets;
        try
        {
            var root = LoadTrustedRoot(settings, baseUri);
            if (root is not null)
            {
                handler = new CertificateOwnerHandler(sockets, root);
                var now = DateTime.UtcNow;
                if (!root.Extensions.OfType<X509BasicConstraintsExtension>().Any(extension =>
                    extension.CertificateAuthority) || root.NotBefore.ToUniversalTime() > now
                    || root.NotAfter.ToUniversalTime() <= now
                    || !root.SubjectName.RawData.SequenceEqual(root.IssuerName.RawData))
                {
                    throw new InvalidDataException("La CA del servidor debe ser una raíz de confianza válida y vigente.");
                }
                // Trust is limited to this API client's configured CA. TLS still verifies
                // the server name, signatures, certificate usages and validity dates normally.
                // There is no RemoteCertificateValidationCallback and no Windows store modification.
                var chainPolicy = new X509ChainPolicy
                {
                    TrustMode = X509ChainTrustMode.CustomRootTrust,
                    VerificationFlags = X509VerificationFlags.NoFlag,
                    RevocationMode = X509RevocationMode.NoCheck
                };
                chainPolicy.CustomTrustStore.Add(root);
                sockets.SslOptions.CertificateChainPolicy = chainPolicy;
            }
            return new HttpClient(handler)
            {
                BaseAddress = baseUri,
                Timeout = TimeSpan.FromSeconds(Math.Max(settings.TimeoutSeconds, MinimumUploadTimeoutSeconds)),
                MaxResponseContentBufferSize = DefaultApiMaxResponseBufferBytes
            };
        }
        catch (Exception error) when (error is IOException or CryptographicException)
        {
            handler.Dispose();
            throw new InvalidDataException("No se pudo cargar la CA del servidor.", error);
        }
        catch
        {
            handler.Dispose();
            throw;
        }
    }

    private static X509Certificate2? LoadTrustedRoot(ApiSettings settings, Uri baseUri)
    {
        if (!string.IsNullOrWhiteSpace(settings.TrustedRootCertificatePath))
        {
            return X509Certificate2.CreateFromPem(File.ReadAllText(settings.TrustedRootCertificatePath));
        }
        if (baseUri != new Uri(ApiSettings.DefaultBaseUrl))
        {
            return null;
        }
        using var certificate = typeof(ApiHttpClientFactory).Assembly.GetManifestResourceStream(
            "ClusterJAM.Desktop.Data.GatewayRootCertificate")
            ?? throw new InvalidDataException("No se encontró la CA pública del gateway.");
        using var reader = new StreamReader(certificate);
        return X509Certificate2.CreateFromPem(reader.ReadToEnd());
    }

    // Separate client for external signed storage URLs (*.supabase.co): uses Windows OS TLS trust
    // (never CustomRootTrust) and never attaches API Bearer credentials.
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

    private sealed class CertificateOwnerHandler(HttpMessageHandler innerHandler, X509Certificate2 root)
        : DelegatingHandler(innerHandler)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                root.Dispose();
            }
        }
    }
}
