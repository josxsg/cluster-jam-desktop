using System.Globalization;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public sealed record OrderManufacturingApplicationRowViewModel(
    OrderManufacturingApplication Application,
    OrderArtifactOriginal? Original)
{
    public Guid ApplicationId => Application.ApplicationId;

    public Guid OriginalArtifactId => Application.OriginalArtifactId;

    public string FaceLabel => FormatFace(Application.Face);

    public string ZoneCode => Application.ZoneCode;

    public decimal RotationDegrees => Application.RotationDegrees;

    public decimal CenterXMm => Application.CenterXMm;

    public decimal CenterYMm => Application.CenterYMm;

    public string PositionMmText => string.Create(
        CultureInfo.InvariantCulture,
        $"X: {Application.XMm:0.###} mm · Y: {Application.YMm:0.###} mm");

    public string CenterMmText => string.Create(
        CultureInfo.InvariantCulture,
        $"Centro: X {Application.CenterXMm:0.###} · Y {Application.CenterYMm:0.###} mm");

    public string DimensionsMmText => string.Create(
        CultureInfo.InvariantCulture,
        $"{Application.WidthMm:0.###} × {Application.HeightMm:0.###} mm");

    public string DimensionsCmText => string.Create(
        CultureInfo.InvariantCulture,
        $"{Application.WidthMm / 10m:0.###} × {Application.HeightMm / 10m:0.###} cm");

    public string RotationText => string.Create(
        CultureInfo.InvariantCulture,
        $"{Application.RotationDegrees:0.###}°");

    public string OriginalSummary => Original is not null
        ? $"{FormatMime(Original.MimeType)} · {Original.WidthPx} × {Original.HeightPx} px · {FormatBytes(Original.SizeBytes)}"
        : "Original sin información";

    public OrderArtifactRowViewModel ToArtifactRow() =>
        new(
            Application.OriginalArtifactId,
            "original",
            "Original",
            $"{Application.Face}-{Application.ZoneCode}",
            Original?.MimeType ?? "application/octet-stream",
            Original?.SizeBytes ?? 0,
            Original?.WidthPx ?? 0,
            Original?.HeightPx ?? 0);

    public static string FormatFace(string face) =>
        face.Trim().ToUpperInvariant() switch
        {
            ManufacturingFace.Front => "Frente",
            ManufacturingFace.Back => "Espalda",
            _ => face.Trim()
        };

    public static string FormatMime(string mimeType) =>
        mimeType.Trim().ToLowerInvariant() switch
        {
            "image/png" => "PNG",
            "image/jpeg" or "image/jpg" => "JPEG",
            _ => mimeType.Trim()
        };

    public static string FormatBytes(long sizeBytes)
    {
        if (sizeBytes >= 1_000_000)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{sizeBytes / 1_000_000.0:0.##} MB");
        }
        if (sizeBytes >= 1_000)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{sizeBytes / 1_000.0:0.#} KB");
        }
        return string.Create(CultureInfo.InvariantCulture, $"{sizeBytes} B");
    }
}

public sealed record OrderArtifactRowViewModel(
    Guid ArtifactId,
    string KindCode,
    string KindLabel,
    string Qualifier,
    string MimeType,
    long SizeBytes,
    int WidthPx,
    int HeightPx)
{
    public string ShortId => ArtifactId.ToString("N")[..8];

    public string FormatLabel => OrderManufacturingApplicationRowViewModel.FormatMime(MimeType);

    public string DimensionsPxText => WidthPx > 0 && HeightPx > 0
        ? $"{WidthPx} × {HeightPx} px"
        : "—";

    public string SizeText => SizeBytes > 0
        ? OrderManufacturingApplicationRowViewModel.FormatBytes(SizeBytes)
        : "—";
}
