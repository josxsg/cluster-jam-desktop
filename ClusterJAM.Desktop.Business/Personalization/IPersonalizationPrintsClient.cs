using ClusterJAM.Desktop.Business.Common;

namespace ClusterJAM.Desktop.Business.Personalization;

public interface IPersonalizationPrintsClient
{
    Task<UploadedImageFile> UploadFileAsync(
        ValidatedImageUpload upload,
        CancellationToken cancellationToken = default);

    Task<CursorPage<AdminPrint>> ListPrintsAsync(
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<AdminPrint>> GetPrintAsync(
        Guid printId,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<AdminPrint>> CreatePrintAsync(
        CreatePrintInput input,
        CancellationToken cancellationToken = default);

    Task<VersionedResource<AdminPrint>> UpdatePrintAsync(
        Guid printId,
        string ifMatch,
        UpdatePrintInput input,
        CancellationToken cancellationToken = default);

    Task<CursorPage<PrintVersion>> ListPrintVersionsAsync(
        Guid printId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default);

    Task<PrintVersion> CreatePrintVersionAsync(
        Guid printId,
        CreatePrintVersionInput input,
        CancellationToken cancellationToken = default);

    Task<PrintVersion> GetPrintVersionAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default);

    Task<UploadedImageFile> GetThumbnailMetadataAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default);

    Task<SignedDownloadLink> CreateThumbnailDownloadLinkAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default);
}
