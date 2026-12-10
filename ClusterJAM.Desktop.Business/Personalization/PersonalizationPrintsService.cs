using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Business.Personalization;

public sealed class PersonalizationPrintsService(
    IPersonalizationPrintsClient client,
    IMediaDownloader? mediaDownloader = null,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public Task<CursorPage<AdminPrint>> ListPrintsAsync(
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateLimit(limit);
        var normalizedCursor = PersonalizationValidation.NormalizeCursor(cursor);
        return client.ListPrintsAsync(limit, normalizedCursor, cancellationToken);
    }

    public Task<VersionedResource<AdminPrint>> GetPrintAsync(
        Guid printId,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        return client.GetPrintAsync(printId, cancellationToken);
    }

    public async Task<UploadedImageFile> UploadImageAsync(
        string fileName,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        var upload = PersonalizationValidation.ValidateImageUpload(fileName, content);
        var uploaded = await client.UploadFileAsync(upload, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(uploaded.State, PersonalizationFileState.Available, StringComparison.Ordinal))
        {
            throw new ApiException("FILE_NOT_READY", 409);
        }
        return uploaded;
    }

    public async Task<VersionedResource<AdminPrint>> CreatePrintAsync(
        string name,
        string? description,
        long surchargeCents,
        string fileName,
        byte[] imageContent,
        CancellationToken cancellationToken = default)
    {
        var validName = PersonalizationValidation.ValidateName(name);
        var validDescription = PersonalizationValidation.NormalizeDescription(description);
        var validSurcharge = PersonalizationValidation.ValidateSurchargeCents(surchargeCents);
        var uploaded = await UploadImageAsync(fileName, imageContent, cancellationToken).ConfigureAwait(false);
        var input = new CreatePrintInput(validName, validDescription, uploaded.Id, validSurcharge);
        return await client.CreatePrintAsync(input, cancellationToken).ConfigureAwait(false);
    }

    public Task<VersionedResource<AdminPrint>> UpdatePrintAsync(
        Guid printId,
        string ifMatch,
        string? name = null,
        bool hasDescription = false,
        string? description = null,
        bool? active = null,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        var validIfMatch = PersonalizationValidation.ValidateIfMatch(ifMatch);
        var validName = name is not null ? PersonalizationValidation.ValidateName(name) : null;
        var validDescription = hasDescription ? PersonalizationValidation.NormalizeDescription(description) : null;
        var input = new UpdatePrintInput(validName, hasDescription, validDescription, active);
        if (!input.HasAnyChange)
        {
            throw new ArgumentException("Selecciona al menos un campo para actualizar el estampado.");
        }
        return client.UpdatePrintAsync(printId, validIfMatch, input, cancellationToken);
    }

    public Task<CursorPage<PrintVersion>> ListPrintVersionsAsync(
        Guid printId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        PersonalizationValidation.ValidateLimit(limit);
        var normalizedCursor = PersonalizationValidation.NormalizeCursor(cursor);
        return client.ListPrintVersionsAsync(printId, limit, normalizedCursor, cancellationToken);
    }

    public Task<PrintVersion> GetPrintVersionAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        PersonalizationValidation.ValidateId(versionId, nameof(versionId), "versión");
        return client.GetPrintVersionAsync(printId, versionId, cancellationToken);
    }

    public async Task<PrintVersion> CreatePrintVersionAsync(
        Guid printId,
        int expectedVersion,
        long surchargeCents,
        string fileName,
        byte[] imageContent,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        var validExpected = PersonalizationValidation.ValidateExpectedVersion(expectedVersion);
        var validSurcharge = PersonalizationValidation.ValidateSurchargeCents(surchargeCents);
        var uploaded = await UploadImageAsync(fileName, imageContent, cancellationToken).ConfigureAwait(false);
        var input = new CreatePrintVersionInput(validExpected, uploaded.Id, validSurcharge);
        return await client.CreatePrintVersionAsync(printId, input, cancellationToken).ConfigureAwait(false);
    }

    public Task<UploadedImageFile> GetThumbnailMetadataAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        PersonalizationValidation.ValidateId(versionId, nameof(versionId), "versión");
        return client.GetThumbnailMetadataAsync(printId, versionId, cancellationToken);
    }

    public async Task<byte[]?> TryDownloadThumbnailAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(printId, nameof(printId), "estampado");
        PersonalizationValidation.ValidateId(versionId, nameof(versionId), "versión");
        if (mediaDownloader is null)
        {
            return null;
        }

        SignedDownloadLink link;
        try
        {
            link = await GetActiveThumbnailLinkAsync(printId, versionId, cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException error) when (error.Code == "FILE_NOT_READY" || error.Status == 409)
        {
            return null;
        }

        try
        {
            return await mediaDownloader.DownloadAsync(
                link.DownloadUrl,
                PersonalizationValidation.MaxThumbnailBytes,
                cancellationToken).ConfigureAwait(false);
        }
        catch (ApiException error) when (error.Status is 401 or 403)
        {
            var refreshed = await GetActiveThumbnailLinkAsync(printId, versionId, cancellationToken)
                .ConfigureAwait(false);
            return await mediaDownloader.DownloadAsync(
                refreshed.DownloadUrl,
                PersonalizationValidation.MaxThumbnailBytes,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<SignedDownloadLink> GetActiveThumbnailLinkAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var link = await client.CreateThumbnailDownloadLinkAsync(printId, versionId, cancellationToken)
            .ConfigureAwait(false);
        if (link.ExpiresAt <= _timeProvider.GetUtcNow())
        {
            link = await client.CreateThumbnailDownloadLinkAsync(printId, versionId, cancellationToken)
                .ConfigureAwait(false);
            if (link.ExpiresAt <= _timeProvider.GetUtcNow())
            {
                throw new ApiException("THUMBNAIL_LINK_EXPIRED", 410);
            }
        }
        return link;
    }
}
