using System.Text;

namespace ClusterJAM.Desktop.Business.Orders;

public static class ArtifactFileNameSanitizer
{
    private const int MaxBaseNameLength = 80;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string BuildSuggestedFileName(
        string? folio,
        string? artifactKind,
        string? qualifier,
        Guid artifactId,
        string? mimeType)
    {
        var parts = new List<string>(4);
        AddSafeSegment(parts, folio);
        AddSafeSegment(parts, artifactKind);
        AddSafeSegment(parts, qualifier);
        parts.Add(artifactId.ToString("N")[..8]);

        var baseName = string.Join("-", parts);
        if (baseName.Length > MaxBaseNameLength)
        {
            baseName = baseName[..MaxBaseNameLength].TrimEnd('-');
        }
        if (string.IsNullOrEmpty(baseName) || ReservedDeviceNames.Contains(baseName))
        {
            baseName = $"archivo-{artifactId.ToString("N")[..8]}";
        }

        return baseName + ExtensionForMimeType(mimeType);
    }

    public static string ExtensionForMimeType(string? mimeType) =>
        mimeType?.Trim().ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/jpeg" or "image/jpg" => ".jpg",
            _ => ".bin"
        };

    public static string ValidateDestinationPath(string? destinationPath)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("Selecciona una ruta válida para guardar el archivo.", nameof(destinationPath));
        }

        var trimmed = destinationPath.Trim();
        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new ArgumentException("La ruta de descarga debe ser una ruta absoluta.", nameof(destinationPath));
        }

        var segments = trimmed.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(segment => segment is ".." or "."))
        {
            throw new ArgumentException("La ruta de descarga contiene segmentos no permitidos.", nameof(destinationPath));
        }

        var fileName = Path.GetFileName(trimmed);
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || fileName.EndsWith('.')
            || fileName.EndsWith(' '))
        {
            throw new ArgumentException("El nombre de archivo seleccionado no es válido.", nameof(destinationPath));
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (ReservedDeviceNames.Contains(stem))
        {
            throw new ArgumentException("El nombre de archivo usa un nombre reservado del sistema.", nameof(destinationPath));
        }

        return Path.GetFullPath(trimmed);
    }

    private static void AddSafeSegment(List<string> parts, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var builder = new StringBuilder(raw.Length);
        var lastWasDash = false;
        foreach (var ch in raw.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        var cleaned = builder.ToString().Trim('-');
        if (cleaned.Length > 0 && !ReservedDeviceNames.Contains(cleaned))
        {
            parts.Add(cleaned);
        }
    }
}
