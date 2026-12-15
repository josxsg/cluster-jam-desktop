using System.Globalization;
using System.Numerics;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Reports;

namespace ClusterJAM.Desktop.App.ViewModels.Reports;

public sealed record DailyReportRow(string Date, string Payments, string Refunds, string Net);
public sealed record GarmentReportRow(string ProductName, string GarmentType, string Quantity, string PaidOrders);
public sealed record ReportMetadataDisplay(string Generated, string Processed);
public sealed record FinancialTotalsDisplay(string Payments, string Refunds, string Net, string PaymentCount,
    string RefundCount);

public static class ReportPresentation
{
    private static readonly CultureInfo Mexican = CultureInfo.GetCultureInfo("es-MX");

    public static string Money(BigInteger cents)
    {
        var amount = BigInteger.Abs(cents);
        var whole = (amount / 100).ToString("N0", Mexican);
        var fraction = (amount % 100).ToString("D2", CultureInfo.InvariantCulture);
        return $"{(cents.Sign < 0 ? "-" : "")}${whole}.{fraction} MXN";
    }

    public static string Integer(BigInteger value) => value.ToString("N0", Mexican);

    public static ReportMetadataDisplay? Metadata(ReportMetadata? metadata) => metadata is null ? null : new(
        $"Generado: {Time(metadata.GeneratedAt)}",
        $"Último procesamiento: {(metadata.LastProcessedAt is { } last ? Time(last) : "Sin eventos procesados")}");

    public static string Stamp(ReportMetadata? metadata)
    {
        var display = Metadata(metadata);
        return display is null ? "" : $"{display.Generated}\n{display.Processed}";
    }

    public static string Error(Exception error) => error is ApiException api ? api.Status switch
    {
        401 => "Tu sesión terminó. Vuelve a iniciar sesión.",
        403 => "No tienes permisos de administrador para consultar reportes.",
        404 => "El reporte no está disponible en este entorno.",
        400 or 422 => "Revisa el intervalo y el límite de prendas antes de consultar.",
        429 => "El servicio está ocupado. Espera antes de volver a consultar.",
        >= 500 => "El servicio de reportes no está disponible temporalmente. Puedes volver a consultar.",
        _ => api.Code == "INVALID_RESPONSE"
            ? "El servicio devolvió un reporte inesperado; no se mostrarán cifras de esa respuesta."
            : "No se pudo consultar el reporte. Revisa la conexión y vuelve a intentar."
    } : "No se pudo consultar el reporte. Vuelve a intentar.";

    private static string Time(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, ReportValidation.Zone)
        .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " (Ciudad de México)";
}
