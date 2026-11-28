namespace ClusterJAM.Desktop.Business.Errors;

public sealed class ApiException : Exception
{
    private static readonly IReadOnlyList<string> EmptyErrors = Array.Empty<string>();

    public ApiException(
        string code,
        int status = 0,
        string? traceId = null,
        TimeSpan? retryAfter = null,
        IReadOnlyList<string>? validationErrors = null)
        : base($"API operation failed ({code}, {status}).")
    {
        Code = code;
        Status = status;
        TraceId = traceId;
        RetryAfter = retryAfter;
        ValidationErrors = validationErrors is { Count: > 0 }
            ? validationErrors.ToArray()
            : EmptyErrors;
    }

    public string Code
    {
        get;
    }

    public int Status
    {
        get;
    }

    public string? TraceId
    {
        get;
    }

    public TimeSpan? RetryAfter
    {
        get;
    }

    public IReadOnlyList<string> ValidationErrors
    {
        get;
    }
}
