using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Data.Http;

internal static class ApiResponseValidation
{
    internal static Guid RequireGuid(Guid? value, int statusCode) =>
        value is { } guid && guid != Guid.Empty ? guid : throw new ApiException("INVALID_RESPONSE", statusCode);

    internal static string RequireText(string? value, int statusCode) =>
        string.IsNullOrWhiteSpace(value) ? throw new ApiException("INVALID_RESPONSE", statusCode) : value.Trim();

    internal static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
