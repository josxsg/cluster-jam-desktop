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
        PersonalizationValidation.ValidateId(productId, nameof(productId), "prenda");
        if (sizeId is < 1 or > short.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeId), "Selecciona una talla válida.");
        }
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
}
