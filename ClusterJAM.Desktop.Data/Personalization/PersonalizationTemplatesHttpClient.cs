using System.Globalization;
using System.Net;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Personalization;

public sealed class PersonalizationTemplatesHttpClient(AuthenticatedApiExecutor api) : IPersonalizationTemplatesClient
{
    private const string OptionsRoute = "/api/v1/template-options";
    private const string HistoricalRoute = "/api/v1/admin/template-versions";
    private const int ExpectedFixedOptionCount = 4;
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];

    public async Task<IReadOnlyList<TemplateVersion>> ListTemplateOptionsAsync(
        Guid productId,
        int sizeId,
        CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture,
            $"?productId={productId:D}&sizeId={sizeId}");
        var response = await api.SendAsync<TemplateHeaderDto[]>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = OptionsRoute.TrimStart('/') + query,
            RouteTemplate = OptionsRoute,
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);

        var items = response.Value ?? throw Invalid();
        if (items.Length != ExpectedFixedOptionCount)
        {
            throw Invalid();
        }

        var options = items.Select(MapVersion).ToArray();
        var ids = new HashSet<Guid>();
        var presetCodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in options)
        {
            var header = option.Header;
            if (header.ProductId != productId
                || header.SizeId != sizeId
                || string.IsNullOrWhiteSpace(header.PresetCode)
                || string.IsNullOrWhiteSpace(header.PresetName)
                || header.PresetRevision is not >= 1
                || !ids.Add(header.Id)
                || !presetCodes.Add(header.PresetCode))
            {
                throw Invalid();
            }
        }

        return options;
    }

    public async Task<CursorPage<TemplateHeader>> ListTemplatesAsync(
        Guid productId,
        int sizeId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture,
            $"?productId={productId:D}&sizeId={sizeId}&limit={limit}");
        if (cursor is not null)
        {
            query += $"&cursor={Uri.EscapeDataString(cursor)}";
        }
        var response = await api.SendAsync<TemplatePageDto>(new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = HistoricalRoute.TrimStart('/') + query,
            RouteTemplate = HistoricalRoute,
            ExpectedStatuses = OkOnly
        }, cancellationToken).ConfigureAwait(false);
        var items = response.Value.Items ?? throw Invalid();
        var headers = items.Select(MapHeader).ToArray();
        if (headers.Length > limit || headers.Any(item => item.ProductId != productId || item.SizeId != sizeId)
            || (response.Value.NextCursor is { } next
                && (string.IsNullOrWhiteSpace(next) || next.Length > PersonalizationValidation.MaxCursorLength)))
        {
            throw Invalid();
        }
        return new CursorPage<TemplateHeader>(headers, response.Value.NextCursor);
    }

    public async Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var path = $"{HistoricalRoute}/{templateId:D}";
        var request = new ApiRequest
        {
            Method = HttpMethod.Get,
            RelativeUri = path.TrimStart('/'),
            RouteTemplate = HistoricalRoute + "/{templateId}",
            ExpectedStatuses = OkOnly
        };
        var response = await api.SendAsync<TemplateHeaderDto>(request, cancellationToken).ConfigureAwait(false);
        var version = MapVersion(response.Value);
        if (version.Header.Id != templateId)
        {
            throw Invalid();
        }
        return version;
    }

    private static TemplateVersion MapVersion(TemplateHeaderDto? dto)
    {
        var header = MapHeader(dto);
        var zones = dto!.Zones;
        if (zones is null || zones.Count is < 1 or > 20)
        {
            throw Invalid();
        }
        return new TemplateVersion(header, zones.Select(MapZone).ToArray());
    }

    private static TemplateHeader MapHeader(TemplateHeaderDto? dto)
    {
        if (dto is null || dto.SizeId is not (>= 1 and <= short.MaxValue) || dto.Number is not >= 1
            || dto.Active is null || dto.Front is null || dto.Back is null)
        {
            throw Invalid();
        }
        if ((dto.PresetCode is not null && string.IsNullOrWhiteSpace(dto.PresetCode))
            || (dto.PresetName is not null && string.IsNullOrWhiteSpace(dto.PresetName))
            || (dto.PresetRevision is not null && dto.PresetRevision < 1))
        {
            throw Invalid();
        }
        return new TemplateHeader(
            Id(dto.Id),
            Id(dto.ProductId),
            dto.SizeId.Value,
            dto.Number.Value,
            dto.Active.Value,
            Dimensions(dto.Front.WidthMm, dto.Front.HeightMm),
            Dimensions(dto.Back.WidthMm, dto.Back.HeightMm),
            dto.PresetCode?.Trim(),
            dto.PresetName?.Trim(),
            dto.PresetRevision);
    }

    private static TemplateZone MapZone(TemplateZoneDto? dto)
    {
        if (dto is null || string.IsNullOrWhiteSpace(dto.Code) || dto.Sizes is null
            || dto.Sizes.Count is < 1 or > 3)
        {
            throw Invalid();
        }
        var side = dto.Side switch
        {
            "FRONT" => TemplateSide.Front,
            "BACK" => TemplateSide.Back,
            _ => throw Invalid()
        };
        return new TemplateZone(Id(dto.Id), dto.Code, side, Measurement(dto.XMm, true), Measurement(dto.YMm, true),
            Dimensions(dto.WidthMm, dto.HeightMm), dto.Sizes.Select(MapSize).ToArray());
    }

    private static TemplateAllowedSize MapSize(TemplateSizeDto? dto)
    {
        if (dto is null || dto.SurchargeCents is not (>= 0 and <= PersonalizationValidation.MaxSurchargeCents)
            || dto.Currency != "MXN")
        {
            throw Invalid();
        }
        var label = dto.Label switch
        {
            "SMALL" => TemplateSizeLabel.Small,
            "MEDIUM" => TemplateSizeLabel.Medium,
            "LARGE" => TemplateSizeLabel.Large,
            _ => throw Invalid()
        };
        return new TemplateAllowedSize(Id(dto.Id), label, Dimensions(dto.WidthMm, dto.HeightMm),
            dto.SurchargeCents.Value, dto.Currency);
    }

    private static Guid Id(Guid? value) => value is { } id && id != Guid.Empty ? id : throw Invalid();

    private static TemplateDimensions Dimensions(string? width, string? height) =>
        new(Measurement(width), Measurement(height));

    private static decimal Measurement(string? text, bool allowZero = false)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value < 0 || (!allowZero && value == 0) || value > 10000 || decimal.Round(value, 3) != value)
        {
            throw Invalid();
        }
        return value;
    }

    private static ApiException Invalid() => new("INVALID_RESPONSE", 200);
}
