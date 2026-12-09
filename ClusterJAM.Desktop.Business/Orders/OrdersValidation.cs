namespace ClusterJAM.Desktop.Business.Orders;

public static class OrdersValidation
{
    public const int MinPage = 0;
    public const int MaxPage = 100_000;
    public const int MinPageSize = 1;
    public const int MaxPageSize = 100;
    public const int DefaultPageSize = 20;
    public const int MaxArtifactDownloadBytes = 12 * 1024 * 1024;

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
}
