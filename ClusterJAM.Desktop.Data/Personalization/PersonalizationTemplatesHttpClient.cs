using System.Globalization;
using System.Net;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;

namespace ClusterJAM.Desktop.Data.Personalization;

public sealed class PersonalizationTemplatesHttpClient(AuthenticatedApiExecutor api) : IPersonalizationTemplatesClient
{
    private const string Route = "/api/v1/admin/template-versions";
    private static readonly HttpStatusCode[] OkOnly = [HttpStatusCode.OK];

    public async Task<TemplateVersion> CreateTemplateAsync(CreateTemplateInput input,
        CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            input.ProductId,
            input.SizeId,
            input.ExpectedVersion,
            Front = WriteDimensions(input.Front),
            Back = WriteDimensions(input.Back),
            Zones = input.Zones.Select(zone => new
            {
                zone.Code,
                Side = zone.Side == TemplateSide.Front ? "FRONT" : "BACK",
                XMm = Mm(zone.XMm),
                YMm = Mm(zone.YMm),
                WidthMm = Mm(zone.Dimensions.WidthMm),
                HeightMm = Mm(zone.Dimensions.HeightMm),
                Sizes = zone.Sizes.Select(size => new
                {
                    Label = size.Label.ToString().ToUpperInvariant(),
                    WidthMm = Mm(size.Dimensions.WidthMm),
                    HeightMm = Mm(size.Dimensions.HeightMm),
                    size.SurchargeCents
                }).ToArray()
            }).ToArray()
        };
        var response = await api.SendAsync<TemplateHeaderDto>(new ApiRequest
        {
            Method = HttpMethod.Post,
            RelativeUri = Route.TrimStart('/'),
            RouteTemplate = Route,
            ExpectedStatuses = [HttpStatusCode.Created],
            AllowUnauthorizedRetry = false,
            ContentFactory = ApiRequest.JsonBody(payload)
        }, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = MapVersion(response.Value);
            if (result.Header.ProductId != input.ProductId || result.Header.SizeId != input.SizeId
                || result.Header.Number != (long)input.ExpectedVersion + 1 || result.Header.Active)
            {
                throw Invalid();
            }
            return result;
        }
        catch (ApiException error) when (error.Code == "INVALID_RESPONSE")
        {
            throw new ApiException("INVALID_RESPONSE", 201);
        }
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
            RelativeUri = Route.TrimStart('/') + query,
            RouteTemplate = Route,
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

    public Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default) =>
        ReadAsync(templateId, null, cancellationToken);

    public Task<TemplateVersion> SetTemplateActiveAsync(
        Guid templateId,
        bool active,
        CancellationToken cancellationToken = default) => ReadAsync(templateId, active, cancellationToken);

    private async Task<TemplateVersion> ReadAsync(Guid id, bool? active, CancellationToken cancellationToken)
    {
        var path = $"{Route}/{id:D}";
        var route = Route + "/{templateId}";
        var request = new ApiRequest
        {
            Method = active.HasValue ? HttpMethod.Put : HttpMethod.Get,
            RelativeUri = (active.HasValue ? path + "/activation" : path).TrimStart('/'),
            RouteTemplate = active.HasValue ? route + "/activation" : route,
            ExpectedStatuses = OkOnly,
            AllowUnauthorizedRetry = !active.HasValue,
            ContentFactory = active.HasValue ? ApiRequest.JsonBody(new { active = active.Value }) : null
        };
        var response = await api.SendAsync<TemplateHeaderDto>(request, cancellationToken).ConfigureAwait(false);
        var header = MapHeader(response.Value);
        if (header.Id != id || (active.HasValue && header.Active != active.Value))
        {
            throw Invalid();
        }
        return MapVersion(response.Value);
    }

    private static TemplateVersion MapVersion(TemplateHeaderDto dto)
    {
        var header = MapHeader(dto);
        var zones = dto.Zones;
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
        return new TemplateHeader(Id(dto.Id), Id(dto.ProductId), dto.SizeId.Value, dto.Number.Value,
            dto.Active.Value, Dimensions(dto.Front.WidthMm, dto.Front.HeightMm),
            Dimensions(dto.Back.WidthMm, dto.Back.HeightMm));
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

    private static string Mm(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static object WriteDimensions(TemplateDimensions value) =>
        new
        {
            WidthMm = Mm(value.WidthMm),
            HeightMm = Mm(value.HeightMm)
        };
}
