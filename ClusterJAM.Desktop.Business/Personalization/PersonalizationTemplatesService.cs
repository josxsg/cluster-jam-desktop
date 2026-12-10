using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.Business.Personalization;

public sealed class PersonalizationTemplatesService(IPersonalizationTemplatesClient client)
{
    public Task<CursorPage<TemplateHeader>> ListTemplatesAsync(
        Guid productId,
        int sizeId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        ValidateSeries(productId, sizeId);
        PersonalizationValidation.ValidateLimit(limit);
        return client.ListTemplatesAsync(productId, sizeId, limit,
            PersonalizationValidation.NormalizeCursor(cursor), cancellationToken);
    }

    public Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(templateId, nameof(templateId), "plantilla");
        return client.GetTemplateAsync(templateId, cancellationToken);
    }

    public Task<TemplateVersion> SetTemplateActiveAsync(
        Guid templateId,
        bool active,
        CancellationToken cancellationToken = default)
    {
        PersonalizationValidation.ValidateId(templateId, nameof(templateId), "plantilla");
        return client.SetTemplateActiveAsync(templateId, active, cancellationToken);
    }

    public Task<TemplateVersion> CreateTemplateAsync(
        CreateTemplateInput input, CancellationToken cancellationToken = default)
    {
        ValidateSeries(input.ProductId, input.SizeId);
        if (input.ExpectedVersion is < 0 or int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "La versión esperada no permite crear otra versión.");
        }
        TemplateGeometryValidation.Validate(input);
        return client.CreateTemplateAsync(input, cancellationToken);
    }

    public async Task<int> FindLatestNumberAsync(Guid productId, int sizeId,
        CancellationToken cancellationToken = default)
    {
        var latest = 0;
        string? cursor = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        do
        {
            var page = await ListTemplatesAsync(productId, sizeId, 100, cursor, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var header in page.Items)
            {
                if (header.Number <= latest)
                {
                    throw new ApiException("INVALID_RESPONSE", 200);
                }
                latest = header.Number;
            }
            cursor = page.NextCursor;
            if (cursor is not null && (page.Items.Count == 0 || !seen.Add(cursor)))
            {
                throw new ApiException("INVALID_RESPONSE", 200);
            }
        } while (cursor is not null);
        return latest;
    }

    private static void ValidateSeries(Guid productId, int sizeId)
    {
        PersonalizationValidation.ValidateId(productId, nameof(productId), "prenda");
        if (sizeId is < 1 or > short.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeId), "Selecciona una talla válida.");
        }
    }
}
