using System.Diagnostics;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Data.Http;

public sealed class SignedMediaHttpClient(
    HttpClient httpClient,
    Action<HttpDiagnostic>? diagnostics = null) : IMediaDownloader
{
    public const int MaxAllowedBytes = 12 * 1024 * 1024;
    private const int ReadBufferSize = 16 * 1024;
    private const string DiagnosticRoute = "/storage/signed-media";

    public async Task<byte[]> DownloadAsync(Uri uri, int maxBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (maxBytes <= 0 || maxBytes > MaxAllowedBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        }
        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ApiException("INVALID_RESPONSE");
        }

        using var activity = new Activity("clusterjam.media").SetIdFormat(ActivityIdFormat.W3C).Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var started = Stopwatch.GetTimestamp();
        var status = 0;
        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                throw new ApiException($"HTTP_{status}", status);
            }
            if (response.Content.Headers.ContentLength is { } expectedLength && expectedLength > maxBytes)
            {
                throw new ApiException("PAYLOAD_TOO_LARGE", 413);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var initialCapacity = response.Content.Headers.ContentLength is > 0 and <= MaxAllowedBytes
                ? (int)response.Content.Headers.ContentLength.Value
                : ReadBufferSize;
            using var output = new MemoryStream(initialCapacity);
            var buffer = new byte[ReadBufferSize];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (output.Length + read > maxBytes)
                {
                    throw new ApiException("PAYLOAD_TOO_LARGE", 413);
                }
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
            return output.ToArray();
        }
        catch (ApiException)
        {
            throw;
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
            // Never record the signed URL or its query token in local diagnostics.
            diagnostics?.Invoke(new HttpDiagnostic(
                HttpMethod.Get.Method,
                DiagnosticRoute,
                status,
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                activity.TraceId.ToString(),
                activity.SpanId.ToString()));
        }
    }
}
