namespace ClusterJAM.Desktop.Business.Personalization;

public interface IPersonalizationTemplatesClient
{
    Task<TemplateVersion> CreateTemplateAsync(CreateTemplateInput input, CancellationToken cancellationToken = default);

    Task<CursorPage<TemplateHeader>> ListTemplatesAsync(
        Guid productId,
        int sizeId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default);

    Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default);

    Task<TemplateVersion> SetTemplateActiveAsync(
        Guid templateId,
        bool active,
        CancellationToken cancellationToken = default);
}
