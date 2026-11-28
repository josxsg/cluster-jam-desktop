using System.Net;

namespace ClusterJAM.Desktop.Data.Http;

public sealed record ApiResponse<T>(
    T Value,
    HttpStatusCode StatusCode,
    string? ETag = null,
    Uri? Location = null,
    bool IdempotencyReplayed = false);
