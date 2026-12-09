using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ClusterJAM.Desktop.Business.Catalog;

public static partial class CatalogValidation
{
    public const int MinReferenceId = 1;
    public const int MaxReferenceId = 32767;
    public const int MaxReferenceNameLength = 40;
    public const int MaxProductNameLength = 120;
    public const int MaxProductDescriptionLength = 2000;
    public const long MinPriceCents = 1;
    public const long MaxPriceCents = 10_000_000;
    public const int MinAdjustmentDelta = -1_000_000;
    public const int MaxAdjustmentDelta = 1_000_000;
    public const int MaxAdjustmentReasonLength = 200;
    public const int MinPageLimit = 1;
    public const int MaxPageLimit = 100;
    public const int MaxPhotoBytes = 10_000_000;
    public const int MaxPhotoSidePixels = 8192;
    public const long MaxPhotoTotalPixels = 16_000_000;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static int ReferenceId(int id, string fieldLabel)
    {
        if (id is < MinReferenceId or > MaxReferenceId)
        {
            throw new ArgumentException($"Selecciona un {fieldLabel} válido.");
        }
        return id;
    }

    public static Guid ResourceId(Guid id, string fieldLabel)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException($"El identificador de {fieldLabel} no es válido.");
        }
        return id;
    }

    public static string ReferenceName(string? value, string fieldLabel)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException($"Escribe el nombre del {fieldLabel}.");
        }
        if (trimmed.Length > MaxReferenceNameLength)
        {
            throw new ArgumentException($"El nombre no puede superar {MaxReferenceNameLength} caracteres.");
        }
        if (!ProductNameRegex().IsMatch(trimmed))
        {
            throw new ArgumentException("El nombre contiene caracteres de control no permitidos.");
        }
        return trimmed;
    }

    public static string ColorHex(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el código hexadecimal del color (ejemplo: #FF5733).");
        }
        if (!ColorHexRegex().IsMatch(trimmed))
        {
            throw new ArgumentException("El color debe usar formato hexadecimal #RRGGBB (ejemplo: #FF5733).");
        }
        return trimmed.ToUpperInvariant();
    }

    public static string ProductName(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el nombre del producto.");
        }
        if (trimmed.Length > MaxProductNameLength)
        {
            throw new ArgumentException($"El nombre no puede superar {MaxProductNameLength} caracteres.");
        }
        if (!ProductNameRegex().IsMatch(trimmed))
        {
            throw new ArgumentException("El nombre contiene caracteres de control no permitidos.");
        }
        return trimmed;
    }

    public static string? ProductDescription(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }
        if (value.Length > MaxProductDescriptionLength)
        {
            throw new ArgumentException($"La descripción no puede superar {MaxProductDescriptionLength} caracteres.");
        }
        if (!ProductDescriptionRegex().IsMatch(value))
        {
            throw new ArgumentException("La descripción contiene caracteres de control no permitidos.");
        }
        return value;
    }

    public static string VariantSku(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el SKU de la variante.");
        }
        if (!SkuRegex().IsMatch(trimmed))
        {
            throw new ArgumentException(
                "El SKU debe iniciar con letra mayúscula o número y usar solo A-Z, 0-9, '_', '.' o '-' (máx. 60).");
        }
        return trimmed;
    }

    public static long BasePriceCents(long cents)
    {
        if (cents is < MinPriceCents or > MaxPriceCents)
        {
            throw new ArgumentException("El precio debe estar entre $0.01 y $100,000.00 MXN.");
        }
        return cents;
    }

    public static bool TryParseMxnToCents(string? text, out long cents, out string? error)
    {
        cents = 0;
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            error = "Escribe el precio en MXN.";
            return false;
        }
        if (!decimal.TryParse(trimmed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var pesos)
            || pesos <= 0)
        {
            error = "Escribe un monto numérico válido mayor a cero (ejemplo: 249.50).";
            return false;
        }
        var scaled = pesos * 100m;
        if (scaled != decimal.Truncate(scaled))
        {
            error = "El precio solo admite hasta dos decimales.";
            return false;
        }
        if (scaled < MinPriceCents || scaled > MaxPriceCents)
        {
            error = "El precio debe estar entre $0.01 y $100,000.00 MXN.";
            return false;
        }
        cents = (long)scaled;
        error = null;
        return true;
    }

    public static string FormatCentsAsMxnInput(long cents) =>
        (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);

    public static bool IsValidStatusTransition(CatalogStatus current, CatalogStatus next) =>
        current == CatalogStatus.Draft || next != CatalogStatus.Draft;

    public static IReadOnlyList<CatalogStatus> AllowedStatusesFrom(CatalogStatus current) =>
        current == CatalogStatus.Draft
            ? [CatalogStatus.Draft, CatalogStatus.Published, CatalogStatus.Retired]
            : [CatalogStatus.Published, CatalogStatus.Retired];

    public static void EnsureValidStatusTransition(CatalogStatus current, CatalogStatus next)
    {
        if (!IsValidStatusTransition(current, next))
        {
            throw new ArgumentException("Un registro publicado o retirado no puede regresar a borrador.");
        }
    }

    public static int AdjustmentDelta(int delta)
    {
        if (delta == 0)
        {
            throw new ArgumentException("El ajuste de inventario no puede ser cero.");
        }
        if (delta is < MinAdjustmentDelta or > MaxAdjustmentDelta)
        {
            throw new ArgumentException("El ajuste debe estar entre -1,000,000 y 1,000,000 unidades.");
        }
        return delta;
    }

    public static string AdjustmentReason(string? value)
    {
        if (value is null)
        {
            throw new ArgumentException("Escribe el motivo del ajuste de inventario.");
        }
        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Escribe el motivo del ajuste de inventario.");
        }
        if (trimmed.Length > MaxAdjustmentReasonLength)
        {
            throw new ArgumentException($"El motivo no puede superar {MaxAdjustmentReasonLength} caracteres.");
        }
        foreach (var ch in trimmed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                throw new ArgumentException("El motivo contiene caracteres de control no permitidos.");
            }
        }
        return trimmed;
    }

    public static int PageLimit(int limit)
    {
        if (limit is < MinPageLimit or > MaxPageLimit)
        {
            throw new ArgumentException($"El límite de página debe estar entre {MinPageLimit} y {MaxPageLimit}.");
        }
        return limit;
    }

    public static int AfterVersion(int afterVersion)
    {
        if (afterVersion < 0)
        {
            throw new ArgumentException("La versión inicial de historial no puede ser negativa.");
        }
        return afterVersion;
    }

    public static string RequiredETag(string? etag)
    {
        var trimmed = etag?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("Falta la revisión vigente (ETag) del recurso. Recarga antes de guardar.");
        }
        return trimmed;
    }

    public static ValidatedPhoto ValidatePhoto(byte[]? content, string? fileName = null)
    {
        if (content is null || content.Length == 0)
        {
            throw new ArgumentException("Selecciona un archivo de imagen válido.");
        }
        if (content.Length > MaxPhotoBytes)
        {
            throw new ArgumentException("La imagen excede el tamaño máximo permitido de 10 MB.");
        }

        string contentType;
        string defaultExtension;
        int width;
        int height;

        if (TryReadPngDimensions(content, out width, out height))
        {
            contentType = "image/png";
            defaultExtension = ".png";
        }
        else if (TryReadJpegDimensions(content, out width, out height))
        {
            contentType = "image/jpeg";
            defaultExtension = ".jpg";
        }
        else
        {
            throw new ArgumentException("Solo se aceptan imágenes PNG o JPEG válidas.");
        }

        if (width < 1 || height < 1 || width > MaxPhotoSidePixels || height > MaxPhotoSidePixels)
        {
            throw new ArgumentException($"Las dimensiones máximas permitidas son {MaxPhotoSidePixels}px por lado.");
        }
        if ((long)width * height > MaxPhotoTotalPixels)
        {
            throw new ArgumentException("La imagen excede el máximo de 16 millones de píxeles.");
        }

        var safeName = SanitizeFileName(fileName, defaultExtension);
        return new ValidatedPhoto(safeName, contentType, content, width, height);
    }

    private static string SanitizeFileName(string? fileName, string defaultExtension)
    {
        var candidate = Path.GetFileName(fileName?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length > 100
            || candidate.Any(ch => ch < 0x20 || ch is '"' or '\\' or '/'))
        {
            return "photo" + defaultExtension;
        }
        return candidate;
    }

    private static bool TryReadPngDimensions(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (data.Length < 24 || !data[..8].SequenceEqual(PngSignature))
        {
            return false;
        }
        if (data[12] != (byte)'I' || data[13] != (byte)'H' || data[14] != (byte)'D' || data[15] != (byte)'R')
        {
            return false;
        }
        width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
        height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
        return width > 0 && height > 0;
    }

    private static bool TryReadJpegDimensions(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8 || data[2] != 0xFF)
        {
            return false;
        }

        var offset = 2;
        while (offset < data.Length)
        {
            while (offset < data.Length && data[offset] == 0xFF)
            {
                offset++;
            }
            if (offset >= data.Length)
            {
                return false;
            }
            var marker = data[offset++];
            if (marker is 0xD9 or 0xDA)
            {
                return false;
            }
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD8))
            {
                continue;
            }
            if (offset + 2 > data.Length)
            {
                return false;
            }
            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2));
            if (segmentLength < 2 || offset + segmentLength > data.Length)
            {
                return false;
            }
            if (IsStartOfFrameMarker(marker))
            {
                if (segmentLength < 7)
                {
                    return false;
                }
                height = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 3, 2));
                width = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 5, 2));
                return width > 0 && height > 0;
            }
            offset += segmentLength;
        }

        return false;
    }

    private static bool IsStartOfFrameMarker(byte marker) =>
        marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF);

    [GeneratedRegex("^[^\\x00-\\x1F\\x7F-\\x9F]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductNameRegex();

    [GeneratedRegex("^[^\\x00-\\x08\\x0B\\x0C\\x0E-\\x1F\\x7F-\\x9F]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductDescriptionRegex();

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_.-]{0,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex SkuRegex();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorHexRegex();
}
