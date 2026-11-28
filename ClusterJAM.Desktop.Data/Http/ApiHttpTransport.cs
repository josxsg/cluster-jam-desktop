using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Data.Http;

public sealed class ApiHttpTransport(
    HttpClient httpClient,
    TimeSpan? defaultTimeout = null,
    TimeProvider? timeProvider = null,
    Action<HttpDiagnostic>? diagnostics = null)
{
    private const int MaxProblemErrors = 20;
    private const int MaxProblemErrorLength = 200;

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<ApiResponse<T>> SendAsync<T>(
        ApiRequest request,
        string? accessToken = null,
        CancellationToken cancellationToken = default)
    {
        using var activity = new Activity("clusterjam.http").SetIdFormat(ActivityIdFormat.W3C).Start();
        using var message = new HttpRequestMessage(request.Method, request.RelativeUri);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/problem+json"));
        message.Headers.TryAddWithoutValidation("traceparent", activity.Id);
        if (accessToken is not null)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }
        if (!string.IsNullOrWhiteSpace(request.IfMatch))
        {
            message.Headers.TryAddWithoutValidation("If-Match", request.IfMatch);
        }
        if (!string.IsNullOrWhiteSpace(request.IfNoneMatch))
        {
            message.Headers.TryAddWithoutValidation("If-None-Match", request.IfNoneMatch);
        }
        if (request.IdempotencyKey is { } idempotencyKey)
        {
            message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey.ToString("D"));
        }
        if (request.ContentFactory is not null)
        {
            message.Content = request.ContentFactory();
        }

        var timeout = request.Timeout ?? defaultTimeout;
        using var timeoutCts = timeout is { } duration
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        if (timeoutCts is not null && timeout is { } configuredTimeout)
        {
            timeoutCts.CancelAfter(configuredTimeout);
        }
        var effectiveToken = timeoutCts?.Token ?? cancellationToken;

        var started = Stopwatch.GetTimestamp();
        var status = 0;
        try
        {
            using var response = await httpClient.SendAsync(message, effectiveToken).ConfigureAwait(false);
            status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                throw await ReadErrorAsync(response, effectiveToken).ConfigureAwait(false);
            }
            if (!request.ExpectedStatuses.Contains(response.StatusCode))
            {
                throw new ApiException("INVALID_RESPONSE", status);
            }

            var etag = ReadETag(response);
            var location = response.Headers.Location;
            var idempotencyReplayed = ReadBooleanHeader(response, "Idempotency-Replayed");

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return new ApiResponse<T>(default!, response.StatusCode, etag, location, idempotencyReplayed);
            }

            var payload = await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, effectiveToken)
                .ConfigureAwait(false) ?? throw new ApiException("INVALID_RESPONSE", status);
            return new ApiResponse<T>(payload, response.StatusCode, etag, location, idempotencyReplayed);
        }
        catch (JsonException)
        {
            throw new ApiException("INVALID_RESPONSE", status);
        }
        catch (HttpRequestException)
        {
            throw new ApiException("CONNECTION_FAILED");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException("REQUEST_TIMEOUT");
        }
        finally
        {
            diagnostics?.Invoke(new HttpDiagnostic(
                request.Method.Method,
                NormalizeRouteTemplate(request.RouteTemplate),
                status,
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                activity.TraceId.ToString(),
                activity.SpanId.ToString()));
        }
    }

    private async Task<ApiException> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ProblemResponse? problem = null;
        if (string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json",
            StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                problem = await response.Content.ReadFromJsonAsync<ProblemResponse>(JsonSerializerOptions.Web,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                // Proxies can return malformed error bodies. Fall back to HTTP status.
            }
        }

        var retryAfter = response.Headers.RetryAfter?.Delta;
        if (retryAfter is null && response.Headers.RetryAfter?.Date is { } date)
        {
            retryAfter = date - _timeProvider.GetUtcNow();
        }

        var validationErrors = SanitizeValidationErrors(problem?.Errors);
        return new ApiException(
            problem?.Code ?? $"HTTP_{(int)response.StatusCode}",
            (int)response.StatusCode,
            problem?.TraceId,
            retryAfter > TimeSpan.Zero ? retryAfter : null,
            validationErrors);
    }

    private static IReadOnlyList<string>? SanitizeValidationErrors(string[]? errors)
    {
        if (errors is null || errors.Length == 0)
        {
            return null;
        }
        var sanitized = new List<string>(Math.Min(errors.Length, MaxProblemErrors));
        foreach (var item in errors)
        {
            if (sanitized.Count >= MaxProblemErrors)
            {
                break;
            }
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }
            var trimmed = item.Trim();
            sanitized.Add(trimmed.Length <= MaxProblemErrorLength
                ? trimmed
                : trimmed[..MaxProblemErrorLength]);
        }
        return sanitized;
    }

    private static string? ReadETag(HttpResponseMessage response)
    {
        if (response.Headers.ETag is { } etag)
        {
            return etag.ToString();
        }
        return response.Headers.TryGetValues("ETag", out var values)
            ? values.FirstOrDefault()?.Trim()
            : null;
    }

    private static bool ReadBooleanHeader(HttpResponseMessage response, string headerName) =>
        response.Headers.TryGetValues(headerName, out var values)
        && bool.TryParse(values.FirstOrDefault()?.Trim(), out var parsed)
        && parsed;

    private static string NormalizeRouteTemplate(string template)
    {
        var queryIndex = template.IndexOf('?');
        var clean = queryIndex >= 0 ? template[..queryIndex] : template;
        return clean.StartsWith('/') ? clean : "/" + clean;
    }

    private sealed class ProblemResponse
    {
        public string? Code
        {
            get; set;
        }

        public string? TraceId
        {
            get; set;
        }

        public string[]? Errors
        {
            get; set;
        }
    }
}
