namespace ClusterJAM.Desktop.Business.Personalization;

public static class PersonalizationFileState
{
    public const string PendingUpload = "PENDIENTE_CARGA";
    public const string Available = "DISPONIBLE";
}

public sealed record UploadedImageFile(
    Guid Id,
    Guid OwnerId,
    string MimeType,
    long SizeBytes,
    int WidthPx,
    int HeightPx,
    string Sha256,
    string State);

public sealed record PrintVersion(
    Guid Id,
    Guid PrintId,
    int Number,
    Guid FileId,
    long SurchargeCents,
    string Currency);

public sealed record AdminPrint(
    Guid Id,
    string Name,
    string? Description,
    bool Active,
    PrintVersion LatestVersion);

public sealed record CursorPage<T>(
    IReadOnlyList<T> Items,
    string? NextCursor)
{
    public bool HasMore => !string.IsNullOrEmpty(NextCursor);
}

public sealed record CreatePrintInput(
    string Name,
    string? Description,
    Guid FileId,
    long SurchargeCents);

public sealed record UpdatePrintInput(
    string? Name = null,
    bool HasDescription = false,
    string? Description = null,
    bool? Active = null)
{
    public bool HasAnyChange => Name is not null || HasDescription || Active is not null;
}

public sealed record CreatePrintVersionInput(
    int ExpectedVersion,
    Guid FileId,
    long SurchargeCents);

public sealed record SignedDownloadLink(
    Guid FileId,
    Uri DownloadUrl,
    DateTimeOffset ExpiresAt)
{
    public override string ToString() => $"SignedDownloadLink({FileId:D})[redacted]";
}

public sealed record ValidatedImageUpload(
    string FileName,
    string ContentType,
    byte[] Content)
{
    public override string ToString() => $"ValidatedImageUpload({ContentType}, {Content.Length} bytes)";
}
