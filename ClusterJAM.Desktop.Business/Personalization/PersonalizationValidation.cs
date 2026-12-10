using System.Globalization;
using System.IO;

namespace ClusterJAM.Desktop.Business.Personalization;

public static class PersonalizationValidation
{
    public const int MinPageLimit = 1;
    public const int MaxPageLimit = 100;
    public const int DefaultPageLimit = 20;
    public const int MaxCursorLength = 256;
    public const int MaxNameLength = 120;
    public const int MaxDescriptionLength = 2000;
    public const int MaxUploadBytes = 10_000_000;
    public const int MaxThumbnailBytes = 2 * 1024 * 1024;
    public const long MaxSurchargeCents = 9_007_199_254_740_991L;

    public static void ValidateLimit(int limit)
    {
        if (limit is < MinPageLimit or > MaxPageLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                $"El tamaño de página debe estar entre {MinPageLimit} y {MaxPageLimit}.");
        }
    }

    public static string? NormalizeCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return null;
        }
        var trimmed = cursor.Trim();
        if (trimmed.Length > MaxCursorLength)
        {
            throw new ArgumentException("El cursor de paginación supera la longitud permitida.", nameof(cursor));
        }
        return trimmed;
    }

    public static void ValidateId(Guid id, string paramName, string label)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException($"El identificador de {label} es obligatorio.", paramName);
        }
    }

    public static string ValidateIfMatch(string? ifMatch)
    {
        var trimmed = ifMatch?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException(
                "Falta la revisión vigente (ETag) del estampado. Recarga el registro antes de guardar.",
                nameof(ifMatch));
        }
        return trimmed;
    }

    public static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el nombre del estampado.", nameof(name));
        }
        if (trimmed.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"El nombre del estampado no puede superar {MaxNameLength} caracteres.",
                nameof(name));
        }
        return trimmed;
    }

    public static string? NormalizeDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }
        var trimmed = description.Trim();
        if (trimmed.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"La descripción no puede superar {MaxDescriptionLength} caracteres.",
                nameof(description));
        }
        return trimmed;
    }

    public static long ValidateSurchargeCents(long surchargeCents)
    {
        if (surchargeCents is < 0 or > MaxSurchargeCents)
        {
            throw new ArgumentOutOfRangeException(
                nameof(surchargeCents),
                "El recargo del estampado debe ser igual o mayor a $0.00 MXN.");
        }
        return surchargeCents;
    }

    public static bool TryParseSurchargeCents(string? text, out long cents, out string error)
    {
        cents = 0;
        error = "";
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            error = "Escribe el recargo en MXN (puede ser 0 o 0.00).";
            return false;
        }
        var normalized = trimmed.Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var pesos)
            || pesos < 0m)
        {
            error = "Escribe un monto numérico válido igual o mayor a 0 (ejemplo: 45.00).";
            return false;
        }
        var scaled = pesos * 100m;
        if (scaled != decimal.Truncate(scaled) || scaled > MaxSurchargeCents)
        {
            error = "El recargo admite hasta dos decimales y debe estar dentro del rango permitido.";
            return false;
        }
        cents = (long)scaled;
        return true;
    }

    public static int ValidateExpectedVersion(int expectedVersion)
    {
        if (expectedVersion < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expectedVersion),
                "La versión esperada del estampado debe ser al menos 1.");
        }
        return expectedVersion;
    }

    public static ValidatedImageUpload ValidateImageUpload(string? fileName, byte[]? content)
    {
        if (content is null || content.Length == 0)
        {
            throw new ArgumentException("Selecciona una imagen PNG o JPEG válida.", nameof(content));
        }
        if (content.Length > MaxUploadBytes)
        {
            throw new ArgumentException("La imagen excede el tamaño máximo permitido de 10 MB.", nameof(content));
        }

        var contentType = DetectImageContentType(content);
        if (contentType is null)
        {
            throw new ArgumentException("Formato no compatible. Usa únicamente imágenes PNG o JPEG.", nameof(content));
        }

        var baseName = Path.GetFileName(fileName?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = contentType == "image/png" ? "estampado.png" : "estampado.jpg";
        }
        return new ValidatedImageUpload(baseName, contentType, content);
    }

    private static string? DetectImageContentType(byte[] content)
    {
        if (content.Length >= 8
            && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47
            && content[4] == 0x0D && content[5] == 0x0A && content[6] == 0x1A && content[7] == 0x0A)
        {
            return "image/png";
        }
        if (content.Length >= 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF)
        {
            return "image/jpeg";
        }
        return null;
    }
}
