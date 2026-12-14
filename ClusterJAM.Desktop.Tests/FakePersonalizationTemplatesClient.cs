using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.Tests;

internal sealed class FakePersonalizationTemplatesClient : IPersonalizationTemplatesClient
{
    public static readonly Guid TemplateId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    public static readonly Guid SecondOptionId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    public static readonly Guid ThirdOptionId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    public static readonly Guid FourthOptionId = Guid.Parse("44444444-4444-4444-8444-444444444444");

    public Func<Guid, int, CancellationToken, Task<IReadOnlyList<TemplateVersion>>>? OptionsHandler
    {
        get; set;
    }

    public Func<Guid, int, string?, CancellationToken, Task<CursorPage<TemplateHeader>>>? ListHandler
    {
        get; set;
    }

    public Func<Guid, CancellationToken, Task<TemplateVersion>>? ReadHandler
    {
        get; set;
    }

    public List<(Guid Product, int Size)> OptionQueries { get; } = [];

    public List<(Guid Product, int Size, int Limit, string? Cursor)> Queries { get; } = [];

    public int Reads
    {
        get; private set;
    }

    public static IReadOnlyList<TemplateVersion> SampleFixedOptions(Guid? productId = null, int sizeId = 1)
    {
        var pid = productId ?? FakeCatalogClient.ProductId;
        var canvas = new TemplateDimensions(500m, 700m);

        TemplateZone Zone(string code, TemplateSide side, decimal x, decimal y, decimal w, decimal h, long cents)
        {
            var dims = new TemplateDimensions(w, h);
            return new TemplateZone(
                Guid.NewGuid(),
                code,
                side,
                x,
                y,
                dims,
                [new TemplateAllowedSize(Guid.NewGuid(), TemplateSizeLabel.Large, dims, cents, "MXN")]);
        }

        TemplateZone[] FrontOne() =>
        [
            Zone("front-upper-left", TemplateSide.Front, 90m, 150m, 100m, 100m, 1000),
            Zone("front-upper-center", TemplateSide.Front, 200m, 150m, 100m, 100m, 1000),
            Zone("front-upper-right", TemplateSide.Front, 310m, 150m, 100m, 100m, 1000),
            Zone("front-lower", TemplateSide.Front, 100m, 280m, 300m, 300m, 8000)
        ];

        TemplateZone[] FrontTwo() =>
        [
            Zone("front-upper", TemplateSide.Front, 100m, 150m, 300m, 150m, 2500),
            Zone("front-lower", TemplateSide.Front, 100m, 330m, 300m, 300m, 8000)
        ];

        TemplateZone[] BackOne() =>
        [
            Zone("back-upper", TemplateSide.Back, 75m, 100m, 350m, 150m, 2500),
            Zone("back-lower", TemplateSide.Back, 75m, 280m, 350m, 300m, 8000)
        ];

        TemplateZone[] BackTwo() =>
        [
            Zone("back-large", TemplateSide.Back, 75m, 100m, 350m, 400m, 10000)
        ];

        return
        [
            new TemplateVersion(
                new TemplateHeader(TemplateId, pid, sizeId, 11, true, canvas, canvas, "template-1", "Plantilla 1", 1),
                [.. FrontOne(), .. BackOne()]),
            new TemplateVersion(
                new TemplateHeader(SecondOptionId, pid, sizeId, 12, true, canvas, canvas, "template-2", "Plantilla 2", 1),
                [.. FrontTwo(), .. BackTwo()]),
            new TemplateVersion(
                new TemplateHeader(ThirdOptionId, pid, sizeId, 13, true, canvas, canvas, "template-3", "Plantilla 3", 1),
                [.. FrontOne(), .. BackTwo()]),
            new TemplateVersion(
                new TemplateHeader(FourthOptionId, pid, sizeId, 14, true, canvas, canvas, "template-4", "Plantilla 4", 1),
                [.. FrontTwo(), .. BackOne()])
        ];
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

    public Task<IReadOnlyList<TemplateVersion>> ListTemplateOptionsAsync(
        Guid productId,
        int sizeId,
        CancellationToken cancellationToken = default)
    {
        OptionQueries.Add((productId, sizeId));
        return OptionsHandler?.Invoke(productId, sizeId, cancellationToken)
            ?? Task.FromResult(SampleFixedOptions(productId, sizeId));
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
}
