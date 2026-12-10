using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakePersonalizationTemplatesClient : IPersonalizationTemplatesClient
{
    public static readonly Guid TemplateId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public static readonly Guid OtherId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    public Func<CreateTemplateInput, CancellationToken, Task<TemplateVersion>>? CreateHandler
    {
        get; set;
    }
    public List<CreateTemplateInput> Creations { get; } = [];

    public Task<TemplateVersion> CreateTemplateAsync(CreateTemplateInput input,
        CancellationToken cancellationToken = default)
    {
        Creations.Add(input);
        return CreateHandler?.Invoke(input, cancellationToken) ?? Task.FromResult(new TemplateVersion(
            new TemplateHeader(Guid.NewGuid(), input.ProductId, input.SizeId, input.ExpectedVersion + 1,
                false, input.Front, input.Back), input.Zones.Select(zone => new TemplateZone(Guid.NewGuid(),
                zone.Code, zone.Side, zone.XMm, zone.YMm, zone.Dimensions, zone.Sizes.Select(size =>
                    new TemplateAllowedSize(Guid.NewGuid(), size.Label, size.Dimensions, size.SurchargeCents, "MXN"))
                    .ToArray())).ToArray()));
    }
    public Func<Guid, int, string?, CancellationToken, Task<CursorPage<TemplateHeader>>>? ListHandler
    {
        get; set;
    }
    public Func<Guid, CancellationToken, Task<TemplateVersion>>? ReadHandler
    {
        get; set;
    }
    public Func<Guid, bool, CancellationToken, Task<TemplateVersion>>? ActivationHandler
    {
        get; set;
    }
    public List<(Guid Product, int Size, int Limit, string? Cursor)> Queries { get; } = [];
    public int Reads
    {
        get; private set;
    }
    public int Writes
    {
        get; private set;
    }

    public static TemplateVersion Sample(Guid? id = null, bool active = false, int number = 1)
    {
        var dimensions = new TemplateDimensions(300.125m, 400m);
        var header = new TemplateHeader(id ?? TemplateId, FakeCatalogClient.ProductId, 1, number, active,
            dimensions, dimensions);
        var sizes = new[] { TemplateSizeLabel.Small, TemplateSizeLabel.Medium, TemplateSizeLabel.Large }
            .Select((label, index) => new TemplateAllowedSize(Guid.NewGuid(), label,
                new TemplateDimensions(20.125m + index, 30m), index * 1000, "MXN")).ToArray();
        return new TemplateVersion(header,
        [
            new TemplateZone(Guid.NewGuid(), "pecho", TemplateSide.Front, 0, 1.125m,
                new TemplateDimensions(100, 100), sizes),
            new TemplateZone(Guid.NewGuid(), "espalda", TemplateSide.Back, 10, 20,
                new TemplateDimensions(100, 100), sizes)
        ]);
    }

    public Task<CursorPage<TemplateHeader>> ListTemplatesAsync(Guid productId, int sizeId, int limit = 20,
        string? cursor = null, CancellationToken cancellationToken = default)
    {
        Queries.Add((productId, sizeId, limit, cursor));
        return ListHandler?.Invoke(productId, sizeId, cursor, cancellationToken)
            ?? Task.FromResult(new CursorPage<TemplateHeader>([Sample().Header], null));
    }

    public Task<TemplateVersion> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        Reads++;
        return ReadHandler?.Invoke(templateId, cancellationToken) ?? Task.FromResult(Sample(templateId));
    }

    public Task<TemplateVersion> SetTemplateActiveAsync(Guid templateId, bool active,
        CancellationToken cancellationToken = default)
    {
        Writes++;
        return ActivationHandler?.Invoke(templateId, active, cancellationToken)
            ?? Task.FromResult(Sample(templateId, active));
    }
}
