using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakePersonalizationPrintsClient : IPersonalizationPrintsClient
{
    public static readonly Guid PrintId = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444441");
    public static readonly Guid Print2Id = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444442");
    public static readonly Guid Version1Id = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444441");
    public static readonly Guid Version2Id = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444442");
    public static readonly Guid File1Id = Guid.Parse("cccccccc-1111-2222-3333-444444444441");
    public static readonly Guid File2Id = Guid.Parse("cccccccc-1111-2222-3333-444444444442");
    public static readonly Guid OwnerId = Guid.Parse("dddddddd-1111-2222-3333-444444444441");

    // Minimal valid 1x1 transparent PNG.
    public static readonly byte[] MinimalPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    public static readonly byte[] MinimalJpegHeaderBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    public Func<ValidatedImageUpload, CancellationToken, Task<UploadedImageFile>>? UploadFileHandler
    {
        get; set;
    }

    public Func<int, string?, CancellationToken, Task<CursorPage<AdminPrint>>>? ListPrintsHandler
    {
        get; set;
    }

    public Func<Guid, CancellationToken, Task<VersionedResource<AdminPrint>>>? GetPrintHandler
    {
        get; set;
    }

    public Func<CreatePrintInput, CancellationToken, Task<VersionedResource<AdminPrint>>>? CreatePrintHandler
    {
        get; set;
    }

    public Func<Guid, string, UpdatePrintInput, CancellationToken, Task<VersionedResource<AdminPrint>>>? UpdatePrintHandler
    {
        get; set;
    }

    public Func<Guid, int, string?, CancellationToken, Task<CursorPage<PrintVersion>>>? ListVersionsHandler
    {
        get; set;
    }

    public Func<Guid, CreatePrintVersionInput, CancellationToken, Task<PrintVersion>>? CreateVersionHandler
    {
        get; set;
    }

    public Func<Guid, Guid, CancellationToken, Task<PrintVersion>>? GetVersionHandler
    {
        get; set;
    }

    public Func<Guid, Guid, CancellationToken, Task<UploadedImageFile>>? GetThumbnailMetadataHandler
    {
        get; set;
    }

    public Func<Guid, Guid, CancellationToken, Task<SignedDownloadLink>>? CreateThumbnailLinkHandler
    {
        get; set;
    }

    public static PrintVersion CreateSampleVersion(int number = 1, long surchargeCents = 4500) =>
        new(
            number == 1 ? Version1Id : Version2Id,
            PrintId,
            number,
            number == 1 ? File1Id : File2Id,
            surchargeCents,
            "MXN");

    public static AdminPrint CreateSamplePrint(
        Guid? id = null,
        string name = "Calavera Floral",
        string? description = "Estampado edición especial",
        bool active = true,
        int versionNumber = 1,
        long surchargeCents = 4500) =>
        new(
            id ?? PrintId,
            name,
            description,
            active,
            CreateSampleVersion(versionNumber, surchargeCents));

    public static UploadedImageFile CreateSampleFile(
        Guid? fileId = null,
        string state = PersonalizationFileState.Available) =>
        new(
            fileId ?? File1Id,
            OwnerId,
            "image/png",
            MinimalPngBytes.Length,
            1024,
            1024,
            new string('a', 64),
            state);

    public Task<UploadedImageFile> UploadFileAsync(
        ValidatedImageUpload upload,
        CancellationToken cancellationToken = default) =>
        UploadFileHandler is not null
            ? UploadFileHandler(upload, cancellationToken)
            : Task.FromResult(CreateSampleFile(File2Id));

    public Task<CursorPage<AdminPrint>> ListPrintsAsync(
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default) =>
        ListPrintsHandler is not null
            ? ListPrintsHandler(limit, cursor, cancellationToken)
            : Task.FromResult(new CursorPage<AdminPrint>([CreateSamplePrint()], null));

    public Task<VersionedResource<AdminPrint>> GetPrintAsync(
        Guid printId,
        CancellationToken cancellationToken = default) =>
        GetPrintHandler is not null
            ? GetPrintHandler(printId, cancellationToken)
            : Task.FromResult(new VersionedResource<AdminPrint>(CreateSamplePrint(printId), "\"print-v1\""));

    public Task<VersionedResource<AdminPrint>> CreatePrintAsync(
        CreatePrintInput input,
        CancellationToken cancellationToken = default) =>
        CreatePrintHandler is not null
            ? CreatePrintHandler(input, cancellationToken)
            : Task.FromResult(new VersionedResource<AdminPrint>(
                CreateSamplePrint(Print2Id, input.Name, input.Description, true, 1, input.SurchargeCents),
                "\"print-new-v1\""));

    public Task<VersionedResource<AdminPrint>> UpdatePrintAsync(
        Guid printId,
        string ifMatch,
        UpdatePrintInput input,
        CancellationToken cancellationToken = default) =>
        UpdatePrintHandler is not null
            ? UpdatePrintHandler(printId, ifMatch, input, cancellationToken)
            : Task.FromResult(new VersionedResource<AdminPrint>(
                CreateSamplePrint(
                    printId,
                    input.Name ?? "Calavera Floral",
                    input.HasDescription ? input.Description : "Estampado edición especial",
                    input.Active ?? true),
                "\"print-v2\""));

    public Task<CursorPage<PrintVersion>> ListPrintVersionsAsync(
        Guid printId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default) =>
        ListVersionsHandler is not null
            ? ListVersionsHandler(printId, limit, cursor, cancellationToken)
            : Task.FromResult(new CursorPage<PrintVersion>([CreateSampleVersion(1)], null));

    public Task<PrintVersion> CreatePrintVersionAsync(
        Guid printId,
        CreatePrintVersionInput input,
        CancellationToken cancellationToken = default) =>
        CreateVersionHandler is not null
            ? CreateVersionHandler(printId, input, cancellationToken)
            : Task.FromResult(CreateSampleVersion(input.ExpectedVersion + 1, input.SurchargeCents));

    public Task<PrintVersion> GetPrintVersionAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default) =>
        GetVersionHandler is not null
            ? GetVersionHandler(printId, versionId, cancellationToken)
            : Task.FromResult(CreateSampleVersion(1));

    public Task<UploadedImageFile> GetThumbnailMetadataAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default) =>
        GetThumbnailMetadataHandler is not null
            ? GetThumbnailMetadataHandler(printId, versionId, cancellationToken)
            : Task.FromResult(CreateSampleFile(File1Id));

    public Task<SignedDownloadLink> CreateThumbnailDownloadLinkAsync(
        Guid printId,
        Guid versionId,
        CancellationToken cancellationToken = default) =>
        CreateThumbnailLinkHandler is not null
            ? CreateThumbnailLinkHandler(printId, versionId, cancellationToken)
            : Task.FromResult(new SignedDownloadLink(
                File1Id,
                new Uri("https://storage.clusterjam.example/thumbs/thumb.png?token=secret-sig"),
                DateTimeOffset.UtcNow.AddMinutes(5)));
}
