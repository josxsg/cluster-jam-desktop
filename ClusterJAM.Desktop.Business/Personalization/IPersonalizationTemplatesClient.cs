namespace ClusterJAM.Desktop.Business.Personalization;

public interface IPersonalizationTemplatesClient
{
    Task<IReadOnlyList<TemplateVersion>> ListTemplateOptionsAsync(
        Guid productId,
        int sizeId,
        CancellationToken cancellationToken = default);

    Task<CursorPage<TemplateHeader>> ListTemplatesAsync(
        Guid productId,
        int sizeId,
        int limit = PersonalizationValidation.DefaultPageLimit,
        string? cursor = null,
        CancellationToken cancellationToken = default);

    Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default);
}
