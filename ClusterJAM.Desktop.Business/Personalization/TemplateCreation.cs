using System.Globalization;

namespace ClusterJAM.Desktop.Business.Personalization;

public sealed record TemplateSizeInput(
    TemplateSizeLabel Label, TemplateDimensions Dimensions, long SurchargeCents);

public sealed record TemplateZoneInput(
    string Code, TemplateSide Side, decimal XMm, decimal YMm, TemplateDimensions Dimensions,
    IReadOnlyList<TemplateSizeInput> Sizes);

public sealed record CreateTemplateInput(
    Guid ProductId, int SizeId, int ExpectedVersion, TemplateDimensions Front, TemplateDimensions Back,
    IReadOnlyList<TemplateZoneInput> Zones);

public static class TemplateGeometryValidation
{
    public static void Validate(CreateTemplateInput input)
    {
        ValidateDimensions(input.Front, "Frente");
        ValidateDimensions(input.Back, "Espalda");
        if (input.Zones.Count is < 1 or > 20)
        {
            throw Invalid("La plantilla", "debe contener entre 1 y 20 zonas");
        }
        var codes = new HashSet<(TemplateSide, string)>();
        for (var index = 0; index < input.Zones.Count; index++)
        {
            var zone = input.Zones[index];
            var location = $"Zona {index + 1}";
            if (!Enum.IsDefined(zone.Side) || !ValidCode(zone.Code))
            {
                throw Invalid(location, "elige una cara y un código en minúsculas "
                    + "(a-z, 0-9 y guion, hasta 40 caracteres)");
            }
            if (!codes.Add((zone.Side, zone.Code)))
            {
                throw Invalid(location, "el código está repetido en la misma cara");
            }
            ValidateMeasurement(zone.XMm, location + " X", true);
            ValidateMeasurement(zone.YMm, location + " Y", true);
            ValidateDimensions(zone.Dimensions, location);
            var canvas = zone.Side == TemplateSide.Front ? input.Front : input.Back;
            if (zone.XMm + zone.Dimensions.WidthMm > canvas.WidthMm
                || zone.YMm + zone.Dimensions.HeightMm > canvas.HeightMm)
            {
                throw Invalid(location, "queda fuera de las dimensiones de su cara");
            }
            ValidateSizes(zone, location);
            for (var previous = 0; previous < index; previous++)
            {
                if (Overlaps(zone, input.Zones[previous]))
                {
                    throw Invalid(location, $"se solapa con la zona {previous + 1}; los bordes sí pueden tocarse");
                }
            }
        }
    }

    public static decimal ParseMeasurement(string? text, string label, bool allowZero = false)
    {
        if (!decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value))
        {
            throw Invalid(label, "escribe un número decimal en mm, sin separadores de miles");
        }
        ValidateMeasurement(value, label, allowZero);
        return value;
    }

    public static long ParseSurcharge(string? text)
    {
        if (!decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value)
            || value > PersonalizationValidation.MaxSurchargeCents / 100m)
        {
            throw Invalid("Recargo", "escribe un monto MXN dentro del rango permitido");
        }
        var cents = value * 100m;
        if (cents != decimal.Truncate(cents))
        {
            throw Invalid("Recargo", "admite hasta dos decimales");
        }
        return (long)cents;
    }

    private static void ValidateMeasurement(decimal value, string label, bool allowZero = false)
    {
        if (value < 0 || (!allowZero && value == 0) || value > 10000 || decimal.Round(value, 3) != value)
        {
            throw Invalid(label, "requiere mm hasta 10000 y tres decimales; solo las coordenadas admiten cero");
        }
    }

    private static void ValidateDimensions(TemplateDimensions dimensions, string label)
    {
        ValidateMeasurement(dimensions.WidthMm, label + " ancho");
        ValidateMeasurement(dimensions.HeightMm, label + " alto");
    }

    private static void ValidateSizes(TemplateZoneInput zone, string location)
    {
        if (zone.Sizes.Count is < 1 or > 3)
        {
            throw Invalid(location, "debe tener entre 1 y 3 tamaños permitidos");
        }
        var labels = new HashSet<TemplateSizeLabel>();
        foreach (var size in zone.Sizes)
        {
            if (!Enum.IsDefined(size.Label) || !labels.Add(size.Label))
            {
                throw Invalid(location, "los tamaños Pequeño, Mediano y Grande no pueden repetirse");
            }
            ValidateDimensions(size.Dimensions, location + " tamaño permitido");
            if (size.Dimensions.WidthMm > zone.Dimensions.WidthMm
                || size.Dimensions.HeightMm > zone.Dimensions.HeightMm)
            {
                throw Invalid(location, "un tamaño permitido queda fuera de la zona");
            }
            if (size.SurchargeCents is < 0 or > PersonalizationValidation.MaxSurchargeCents)
            {
                throw Invalid(location, "el recargo está fuera del rango permitido");
            }
        }
    }

    private static bool ValidCode(string? code) => !string.IsNullOrEmpty(code) && code.Length <= 40
        && code[0] is >= 'a' and <= 'z'
        && code.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static bool Overlaps(TemplateZoneInput first, TemplateZoneInput second) => first.Side == second.Side
        && first.XMm < second.XMm + second.Dimensions.WidthMm
        && second.XMm < first.XMm + first.Dimensions.WidthMm
        && first.YMm < second.YMm + second.Dimensions.HeightMm
        && second.YMm < first.YMm + first.Dimensions.HeightMm;

    private static ArgumentException Invalid(string label, string message) => new($"{label}: {message}.");
}
