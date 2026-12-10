using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Personalization;

public sealed class PersonalizationPrintsHttpClient(AuthenticatedApiExecutor api) : IPersonalizationPrintsClient
{
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];
    private static readonly HttpStatusCode[] CreatedOnly = [HttpStatusCode.Created];
    private static readonly TimeSpan FileUploadTimeout = TimeSpan.FromSeconds(45);

    public async Task<UploadedImageFile> UploadFileAsync(
        ValidatedImageUpload upload,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<FileResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/files",
            RouteTemplate = "/api/v1/files",
            ExpectedStatuses = CreatedOnly,
            AllowUnauthorizedRetry = false,
            Timeout = FileUploadTimeout,
            ContentFactory = () => BuildUploadMultipart(upload)
        }, cancellationToken).ConfigureAwait(false);

        return MapFile(response.Value, (int)response.StatusCode);
    }

    public async Task<CursorPage<AdminPrint>> ListPrintsAsync(
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildCursorQuery(limit, cursor);
        var response = await api.SendAsync<PrintPageResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/prints{query}",
            RouteTemplate = "/api/v1/admin/prints",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var statusCode = (int)response.StatusCode;
        var items = RequireValue(response.Value.Items, statusCode)
            .Select(item => MapPrint(item, statusCode))
            .ToArray();
        return new CursorPage<AdminPrint>(items, NormalizeOptional(response.Value.NextCursor));
    }

    public async Task<VersionedResource<AdminPrint>> GetPrintAsync(
        Guid printId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<PrintResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/prints/{printId:D}",
            RouteTemplate = "/api/v1/admin/prints/{printId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var print = MapPrint(response.Value, (int)response.StatusCode);
        return new VersionedResource<AdminPrint>(print, RequireETag(response));
    }

    public async Task<VersionedResource<AdminPrint>> CreatePrintAsync(
        CreatePrintInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new CreatePrintRequestDto(input.Name, input.Description, input.FileId, input.SurchargeCents);
        var response = await api.SendAsync<PrintResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = "api/v1/admin/prints",
            RouteTemplate = "/api/v1/admin/prints",
            ExpectedStatuses = CreatedOnly,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        var print = MapPrint(response.Value, (int)response.StatusCode);
        return new VersionedResource<AdminPrint>(print, RequireETag(response));
    }

    public async Task<VersionedResource<AdminPrint>> UpdatePrintAsync(
        Guid printId,
        string ifMatch,
        UpdatePrintInput input,
        CancellationToken cancellationToken = default)
    {
        var payload = BuildUpdatePayload(input);
        var response = await api.SendAsync<PrintResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Patch,
            RelativeUri = $"api/v1/admin/prints/{printId:D}",
            RouteTemplate = "/api/v1/admin/prints/{printId}",
            ExpectedStatuses = OkOnly,
            IfMatch = ifMatch,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(payload)
        }, cancellationToken).ConfigureAwait(false);

        var print = MapPrint(response.Value, (int)response.StatusCode);
        return new VersionedResource<AdminPrint>(print, RequireETag(response));
    }

    public async Task<CursorPage<PrintVersion>> ListPrintVersionsAsync(
        Guid printId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildCursorQuery(limit, cursor);
        var response = await api.SendAsync<PrintVersionPageResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/prints/{printId:D}/versions{query}",
            RouteTemplate = "/api/v1/admin/prints/{printId}/versions",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var statusCode = (int)response.StatusCode;
        var items = RequireValue(response.Value.Items, statusCode)
            .Select(item => MapVersion(item, statusCode))
            .ToArray();
        return new CursorPage<PrintVersion>(items, NormalizeOptional(response.Value.NextCursor));
    }

    public async Task<PrintVersion> CreatePrintVersionAsync(
        Guid printId,
        CreatePrintVersionInput input,
        CancellationToken cancellationToken = default)
    {
        var body = new CreatePrintVersionRequestDto(input.ExpectedVersion, input.FileId, input.SurchargeCents);
        var response = await api.SendAsync<PrintVersionResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/prints/{printId:D}/versions",
            RouteTemplate = "/api/v1/admin/prints/{printId}/versions",
            ExpectedStatuses = CreatedOnly,
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(body)
        }, cancellationToken).ConfigureAwait(false);

        return MapVersion(response.Value, (int)response.StatusCode);
    }

    public async Task<PrintVersion> GetPrintVersionAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<PrintVersionResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/prints/{printId:D}/versions/{versionId:D}",
            RouteTemplate = "/api/v1/admin/prints/{printId}/versions/{versionId}",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return MapVersion(response.Value, (int)response.StatusCode);
    }

    public async Task<UploadedImageFile> GetThumbnailMetadataAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<FileResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = $"api/v1/admin/prints/{printId:D}/versions/{versionId:D}/thumbnail",
            RouteTemplate = "/api/v1/admin/prints/{printId}/versions/{versionId}/thumbnail",
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        return MapFile(response.Value, (int)response.StatusCode);
    }

    public async Task<SignedDownloadLink> CreateThumbnailDownloadLinkAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        var response = await api.SendAsync<DownloadResponseDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = $"api/v1/admin/prints/{printId:D}/versions/{versionId:D}/thumbnail/download-urls",
            RouteTemplate = "/api/v1/admin/prints/{printId}/versions/{versionId}/thumbnail/download-urls",
            ExpectedStatuses = CreatedOnly
        }, cancellationToken).ConfigureAwait(false);

        var statusCode = (int)response.StatusCode;
        var dto = response.Value;
        return new SignedDownloadLink(
            RequireGuid(dto.FileId, statusCode),
            RequireHttpsUri(dto.DownloadUrl, statusCode),
            RequireTimestamp(dto.ExpiresAt, statusCode));
    }

    private static Dictionary<string, object?> BuildUpdatePayload(UpdatePrintInput input)
    {
        var payload = new Dictionary<string, object?>(3, StringComparer.Ordinal);
        if (input.Name is not null)
        {
            payload["name"] = input.Name;
        }
        if (input.HasDescription)
        {
            payload["description"] = input.Description;
        }
        if (input.Active is { } active)
        {
            payload["active"] = active;
        }
        return payload;
    }

    private static HttpContent BuildUploadMultipart(ValidatedImageUpload upload)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(upload.Content);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(upload.ContentType);
        form.Add(fileContent, "file", upload.FileName);
        return form;
    }

    private static string BuildCursorQuery(int limit, string? cursor) =>
        string.IsNullOrWhiteSpace(cursor)
            ? string.Create(CultureInfo.InvariantCulture, $"?limit={limit}")
            : string.Create(CultureInfo.InvariantCulture, $"?limit={limit}&cursor={Uri.EscapeDataString(cursor)}");

    private static UploadedImageFile MapFile(FileResponseDto dto, int statusCode) =>
        new(
            RequireGuid(dto.Id, statusCode),
            RequireGuid(dto.OwnerId, statusCode),
            RequireText(dto.MimeType, statusCode),
            RequirePositive(dto.SizeBytes, statusCode),
            RequirePositive(dto.WidthPx, statusCode),
            RequirePositive(dto.HeightPx, statusCode),
            RequireText(dto.Sha256, statusCode),
            RequireText(dto.State, statusCode));

    private static PrintVersion MapVersion(PrintVersionResponseDto dto, int statusCode) =>
        new(
            RequireGuid(dto.Id, statusCode),
            RequireGuid(dto.PrintId, statusCode),
            RequirePositive(dto.Number, statusCode),
            RequireGuid(dto.FileId, statusCode),
            RequireNonNegative(dto.SurchargeCents, statusCode),
            string.IsNullOrWhiteSpace(dto.Currency) ? "MXN" : dto.Currency.Trim());

    private static AdminPrint MapPrint(PrintResponseDto dto, int statusCode) =>
        new(
            RequireGuid(dto.Id, statusCode),
            RequireText(dto.Name, statusCode),
            NormalizeOptional(dto.Description),
            RequireBool(dto.Active, statusCode),
            MapVersion(RequireValue(dto.LatestVersion, statusCode), statusCode));

    private static T RequireValue<T>(T? value, int statusCode) where T : class =>
        value ?? throw new ApiException("INVALID_RESPONSE", statusCode);

    private static bool RequireBool(bool? value, int statusCode) =>
        value ?? throw new ApiException("INVALID_RESPONSE", statusCode);

    private static Guid RequireGuid(Guid? value, int statusCode) =>
        value is { } guid && guid != Guid.Empty
            ? guid
            : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static string RequireText(string? value, int statusCode) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ApiException("INVALID_RESPONSE", statusCode)
            : value.Trim();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int RequirePositive(int? value, int statusCode) =>
        value is > 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static long RequirePositive(long? value, int statusCode) =>
        value is > 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static long RequireNonNegative(long? value, int statusCode) =>
        value is >= 0 ? value.Value : throw new ApiException("INVALID_RESPONSE", statusCode);

    private static DateTimeOffset RequireTimestamp(DateTimeOffset? value, int statusCode) =>
        value ?? throw new ApiException("INVALID_RESPONSE", statusCode);

    private static Uri RequireHttpsUri(string? value, int statusCode)
    {
        var text = RequireText(value, statusCode);
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ApiException("INVALID_RESPONSE", statusCode);
        }
        return uri;
    }

    private static string RequireETag<T>(ApiResponse<T> response) =>
        RequireText(response.ETag, (int)response.StatusCode);
}
