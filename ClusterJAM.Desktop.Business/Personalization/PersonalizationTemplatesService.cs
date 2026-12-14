namespace ClusterJAM.Desktop.Business.Personalization;

public sealed class PersonalizationTemplatesService(IPersonalizationTemplatesClient client)
{
    public Task<IReadOnlyList<TemplateVersion>> ListTemplateOptionsAsync(
        Guid productId,
        int sizeId,
        CancellationToken cancellationToken = default)
    {
        ValidateSeries(productId, sizeId);
        return client.ListTemplateOptionsAsync(productId, sizeId, cancellationToken);
    }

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

    private static void ValidateSeries(Guid productId, int sizeId)
    {
        PersonalizationValidation.ValidateId(productId, nameof(productId), "prenda");
        if (sizeId is < 1 or > short.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeId), "Selecciona una talla válida.");
        }
    }
}
