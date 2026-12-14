namespace ClusterJAM.Desktop.Business.Orders;

public static class ManufacturingFace
{
    public const string Front = "FRENTE";
    public const string Back = "ESPALDA";
}

public sealed record OrderArtifactOriginal(
    Guid ArtifactId,
    string MimeType,
    long SizeBytes,
    int WidthPx,
    int HeightPx);

public sealed record OrderArtifactPreview(
    Guid ArtifactId,
    string Face,
    string MimeType,
    long SizeBytes,
    int WidthPx,
    int HeightPx);

public sealed record OrderManufacturingApplication(
    Guid ApplicationId,
    string Face,
    string ZoneCode,
    decimal XMm,
    decimal YMm,
    decimal WidthMm,
    decimal HeightMm,
    Guid OriginalArtifactId,
    decimal RotationDegrees = 0m)
{
    public decimal CenterXMm => XMm + WidthMm / 2m;

    public decimal CenterYMm => YMm + HeightMm / 2m;
}

public sealed record OrderManufacturing(
    Guid OrderId,
    Guid LineId,
    Guid DesignId,
    int DesignVersion,
    string DesignRevision,
    IReadOnlyList<OrderArtifactPreview> Previews,
    IReadOnlyList<OrderArtifactOriginal> Originals,
    IReadOnlyList<OrderManufacturingApplication> Applications);

public sealed record OrderArtifactDownload(
    Guid ArtifactId,
    Uri DownloadUrl,
    DateTimeOffset ExpiresAt)
{
    public override string ToString() => $"OrderArtifactDownload {{ ArtifactId = {ArtifactId:D}, DownloadUrl = [redacted], ExpiresAt = {ExpiresAt:O} }}";
}
