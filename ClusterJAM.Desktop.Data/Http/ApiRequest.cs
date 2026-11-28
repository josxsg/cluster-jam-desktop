using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ClusterJAM.Desktop.Data.Http;

public sealed class ApiRequest
{
    public required HttpMethod Method
    {
        get; init;
    }

    public required string RelativeUri
    {
        get; init;
    }

    public required string RouteTemplate
    {
        get; init;
    }

    public required IReadOnlyList<HttpStatusCode> ExpectedStatuses
    {
        get; init;
    }

    public Func<HttpContent>? ContentFactory
    {
        get; init;
    }

    public string? IfMatch
    {
        get; init;
    }

    public string? IfNoneMatch
    {
        get; init;
    }

    public Guid? IdempotencyKey
    {
        get; init;
    }

    public TimeSpan? Timeout
    {
        get; init;
    }

    public bool AllowUnauthorizedRetry { get; init; } = true;

    public static Func<HttpContent> JsonBody<TBody>(TBody body) =>
        () => JsonContent.Create(body, options: JsonSerializerOptions.Web);
}
