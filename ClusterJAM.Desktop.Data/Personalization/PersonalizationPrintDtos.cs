using System.Text.Json.Serialization;

namespace ClusterJAM.Desktop.Data.Personalization;

internal sealed record FileResponseDto(
    [property: JsonPropertyName("id")] Guid? Id,
    [property: JsonPropertyName("ownerId")] Guid? OwnerId,
    [property: JsonPropertyName("mimeType")] string? MimeType,
    [property: JsonPropertyName("sizeBytes")] long? SizeBytes,
    [property: JsonPropertyName("widthPx")] int? WidthPx,
    [property: JsonPropertyName("heightPx")] int? HeightPx,
    [property: JsonPropertyName("sha256")] string? Sha256,
    [property: JsonPropertyName("state")] string? State);

internal sealed record PrintVersionResponseDto(
    [property: JsonPropertyName("id")] Guid? Id,
    [property: JsonPropertyName("printId")] Guid? PrintId,
    [property: JsonPropertyName("number")] int? Number,
    [property: JsonPropertyName("fileId")] Guid? FileId,
    [property: JsonPropertyName("surchargeCents")] long? SurchargeCents,
    [property: JsonPropertyName("currency")] string? Currency);

internal sealed record PrintResponseDto(
    [property: JsonPropertyName("id")] Guid? Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("active")] bool? Active,
    [property: JsonPropertyName("latestVersion")] PrintVersionResponseDto? LatestVersion);

internal sealed record PrintPageResponseDto(
    [property: JsonPropertyName("items")] IReadOnlyList<PrintResponseDto>? Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor);

internal sealed record PrintVersionPageResponseDto(
    [property: JsonPropertyName("items")] IReadOnlyList<PrintVersionResponseDto>? Items,
    [property: JsonPropertyName("nextCursor")] string? NextCursor);

internal sealed record CreatePrintRequestDto(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("fileId")] Guid FileId,
    [property: JsonPropertyName("surchargeCents")] long SurchargeCents);

internal sealed record CreatePrintVersionRequestDto(
    [property: JsonPropertyName("expectedVersion")] int ExpectedVersion,
    [property: JsonPropertyName("fileId")] Guid FileId,
    [property: JsonPropertyName("surchargeCents")] long SurchargeCents);

internal sealed record DownloadResponseDto(
    [property: JsonPropertyName("fileId")] Guid? FileId,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt,
    [property: JsonPropertyName("downloadUrl")] string? DownloadUrl);
