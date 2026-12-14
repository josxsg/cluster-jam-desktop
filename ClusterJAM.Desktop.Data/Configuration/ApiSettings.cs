using System.Text.Json;

namespace ClusterJAM.Desktop.Data.Configuration;

public sealed class ApiSettings
{
    public const string DefaultBaseUrl = "https://api.clusterjam.tech/";

    public string BaseUrl { get; set; } = DefaultBaseUrl;
    public int TimeoutSeconds { get; set; } = 20;
    public bool AllowInsecureLoopbackHttp
    {
        get; set;
    }

    public static ApiSettings Load(string path)
    {
        var localPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "appsettings.local.json");
        var selectedPath = File.Exists(localPath) ? localPath : path;
        var settings = File.Exists(selectedPath)
            ? JsonSerializer.Deserialize<ApiSettings>(File.ReadAllText(selectedPath), JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("La configuración está vacía.")
            : new ApiSettings();
        settings.BaseUrl = Environment.GetEnvironmentVariable("CLUSTERJAM_API_BASE_URL") ?? settings.BaseUrl;
        settings.Validate();
        return settings;
    }

    public Uri GetBaseUri()
    {
        Validate();
        return new Uri(BaseUrl);
    }

    private void Validate()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || !IsAllowedScheme(uri)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/")
        {
            throw new InvalidDataException(
                "Configura la URL HTTPS del proxy, sin /api/v1, credenciales ni parámetros.");
        }
        if (TimeoutSeconds is < 1 or > 120)
        {
            throw new InvalidDataException("El tiempo límite debe estar entre 1 y 120 segundos.");
        }
    }

    private bool IsAllowedScheme(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        || (AllowInsecureLoopbackHttp && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
}
