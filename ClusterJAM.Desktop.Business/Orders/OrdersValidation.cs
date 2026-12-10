using System.Text.RegularExpressions;

namespace ClusterJAM.Desktop.Business.Orders;

public static partial class OrdersValidation
{
    public const int MinPage = 0;
    public const int MaxPage = 100_000;
    public const int MinPageSize = 1;
    public const int MaxPageSize = 100;
    public const int DefaultPageSize = 20;
    public const int MaxArtifactDownloadBytes = 12 * 1024 * 1024;
    public const int MaxCarrierLength = 80;
    public const int MaxTrackingNumberLength = 100;

    public static string? NormalizeStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var normalized = status.Trim().ToUpperInvariant();
        if (!OrderStatus.IsValid(normalized))
        {
            throw new ArgumentException("El filtro de estado del pedido no es válido.", nameof(status));
        }

        return normalized;
    }

    public static void ValidatePageBounds(int page, int size)
    {
        if (page is < MinPage or > MaxPage)
        {
            throw new ArgumentOutOfRangeException(
                nameof(page),
                $"El número de página debe estar entre {MinPage} y {MaxPage}.");
        }

        if (size is < MinPageSize or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(size),
                $"El tamaño de página debe estar entre {MinPageSize} y {MaxPageSize}.");
        }
    }

    public static void ValidateOrderId(Guid orderId)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del pedido es obligatorio.", nameof(orderId));
        }
    }

    public static void ValidateLineId(Guid lineId)
    {
        if (lineId == Guid.Empty)
        {
            throw new ArgumentException("El identificador de la línea del pedido es obligatorio.", nameof(lineId));
        }
    }

    public static void ValidateArtifactId(Guid artifactId)
    {
        if (artifactId == Guid.Empty)
        {
            throw new ArgumentException("El identificador del archivo de fabricación es obligatorio.", nameof(artifactId));
        }
    }

    public static string ValidateIfMatch(string? ifMatch)
    {
        var trimmed = ifMatch?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException(
                "Falta la revisión vigente (ETag) del pedido. Recarga el detalle antes de continuar.",
                nameof(ifMatch));
        }
        return trimmed;
    }

    public static string ValidateFulfillmentTargetStatus(string? targetStatus)
    {
        var normalized = targetStatus?.Trim().ToUpperInvariant() ?? "";
        if (normalized is not (OrderStatus.Production or OrderStatus.Ready or OrderStatus.Delivered))
        {
            throw new ArgumentException(
                "Solo se permite avanzar a Producción, Listo o Entregado desde el panel administrativo.",
                nameof(targetStatus));
        }
        return normalized;
    }

    public static string ValidateCarrier(string? carrier)
    {
        var trimmed = carrier?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el nombre de la paquetería.", nameof(carrier));
        }
        if (trimmed.Length > MaxCarrierLength || !CarrierRegex().IsMatch(trimmed))
        {
            throw new ArgumentException(
                "La paquetería debe tener entre 1 y 80 caracteres válidos (letras, números, espacios o . & ( ) -).",
                nameof(carrier));
        }
        return trimmed;
    }

    public static string ValidateTrackingNumber(string? trackingNumber)
    {
        var trimmed = trackingNumber?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el número de guía.", nameof(trackingNumber));
        }
        if (trimmed.Length > MaxTrackingNumberLength || !TrackingNumberRegex().IsMatch(trimmed))
        {
            throw new ArgumentException(
                "El número de guía debe iniciar con letra o número y contener solo A-Z, 0-9, ., _ o - (máx. 100).",
                nameof(trackingNumber));
        }
        return trimmed;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}](?:[\p{L}\p{N} .&()-]{0,78}[\p{L}\p{N}.&()-])?$", RegexOptions.CultureInvariant)]
    private static partial Regex CarrierRegex();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex TrackingNumberRegex();
}
