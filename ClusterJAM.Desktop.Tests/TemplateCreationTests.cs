using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

internal static class TemplateCreationFixture
{
    public static CreateTemplateInput Input(int expected = 0)
    {
        var sample = FakePersonalizationTemplatesClient.Sample();
        return new CreateTemplateInput(sample.Header.ProductId, sample.Header.SizeId, expected,
            sample.Header.Front, sample.Header.Back, sample.Zones.Select(zone => new TemplateZoneInput(
                zone.Code, zone.Side, zone.XMm, zone.YMm, zone.Dimensions,
                zone.Sizes.Select(size => new TemplateSizeInput(size.Label, size.Dimensions, size.SurchargeCents))
                    .ToArray())).ToArray());
    }
}

public sealed class TemplateCreationTests
{
    [Theory]
    [InlineData("empty")]
    [InlineData("tooMany")]
    [InlineData("badSide")]
    [InlineData("badCode")]
    [InlineData("emptyCode")]
    [InlineData("longCode")]
    [InlineData("unicodeCode")]
    [InlineData("duplicateCode")]
    [InlineData("negativeX")]
    [InlineData("negativeY")]
    [InlineData("zeroFront")]
    [InlineData("largeBack")]
    [InlineData("precision")]
    [InlineData("outsideWidth")]
    [InlineData("outsideHeight")]
    [InlineData("emptySizes")]
    [InlineData("tooManySizes")]
    [InlineData("badLabel")]
    [InlineData("duplicateLabel")]
    [InlineData("sizeWidth")]
    [InlineData("sizeHeight")]
    [InlineData("negativeSurcharge")]
    [InlineData("largeSurcharge")]
    [InlineData("overlap")]
    public void RejectsInvalidGeometryWithoutRoundingOrSilentlyChangingIt(string scenario)
    {
        var input = TemplateCreationFixture.Input();
        var first = input.Zones[0];
        var size = first.Sizes[0];
        var changed = scenario switch
        {
            "empty" => input with { Zones = [] },
            "tooMany" => input with { Zones = Enumerable.Repeat(first, 21).ToArray() },
            "badSide" => Zone(input, first with { Side = (TemplateSide)8 }),
            "badCode" => Zone(input, first with { Code = "Upper" }),
            "emptyCode" => Zone(input, first with { Code = "" }),
            "longCode" => Zone(input, first with { Code = new string('a', 41) }),
            "unicodeCode" => Zone(input, first with { Code = "pechó" }),
            "duplicateCode" => input with { Zones = [first, first] },
            "negativeX" => Zone(input, first with { XMm = -0.001m }),
            "negativeY" => Zone(input, first with { YMm = -1m }),
            "zeroFront" => input with { Front = new(0, 100) },
            "largeBack" => input with { Back = new(100, 10000.001m) },
            "precision" => Zone(input, first with { Dimensions = new(100.0001m, 100) }),
            "outsideWidth" => Zone(input, first with { XMm = 250m }),
            "outsideHeight" => Zone(input, first with { YMm = 350m }),
            "emptySizes" => Zone(input, first with { Sizes = [] }),
            "tooManySizes" => Zone(input, first with { Sizes = Enumerable.Repeat(size, 4).ToArray() }),
            "badLabel" => Size(input, size with { Label = (TemplateSizeLabel)9 }),
            "duplicateLabel" => Zone(input, first with { Sizes = [size, size] }),
            "sizeWidth" => Size(input, size with { Dimensions = new(101, 20) }),
            "sizeHeight" => Size(input, size with { Dimensions = new(20, 101) }),
            "negativeSurcharge" => Size(input, size with { SurchargeCents = -1 }),
            "largeSurcharge" => Size(input, size with { SurchargeCents = 9007199254740992L }),
            _ => input with { Zones = [first, first with { Code = "otra", XMm = 1 }] }
        };
        Assert.Throws<ArgumentException>(() => TemplateGeometryValidation.Validate(changed));
    }

    [Fact]
    public void AllowsTouchingEdgesDistinctFacesAndExactMeasurementAndMoneyBounds()
    {
        var input = TemplateCreationFixture.Input();
        var first = input.Zones[0] with
        {
            YMm = 0
        };
        TemplateGeometryValidation.Validate(input with
        {
            Front = new(10000, 10000),
            Back = new(10000, 10000),
            Zones = [first, first with { Code = "derecha", XMm = 100 },
                first with { Code = "abajo", YMm = 100 }, first with { Side = TemplateSide.Back }]
        });
        Assert.Equal(10000m, TemplateGeometryValidation.ParseMeasurement("10000", "Medida"));
        Assert.Equal(0m, TemplateGeometryValidation.ParseMeasurement("0", "X", true));
        Assert.Equal(1.125m, TemplateGeometryValidation.ParseMeasurement(" 1,125 ", "Medida"));
        Assert.Equal(123, TemplateGeometryValidation.ParseSurcharge("1,23"));
        Assert.Equal(0, TemplateGeometryValidation.ParseSurcharge("0"));
        Assert.Equal(9007199254740991L, TemplateGeometryValidation.ParseSurcharge("90071992547409.91"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("1e3")]
    [InlineData("NaN")]
    [InlineData("0")]
    [InlineData("10000.001")]
    [InlineData("1.0001")]
    [InlineData("1,234.56")]
    public void RejectsInvalidMeasurements(string? value) =>
        Assert.Throws<ArgumentException>(() => TemplateGeometryValidation.ParseMeasurement(value, "Medida"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("0.001")]
    [InlineData("90071992547409.92")]
    [InlineData("79228162514264337593543950335")]
    [InlineData("1e3")]
    public void RejectsMoneyWithoutOverflowOrFractionalCents(string? value) =>
        Assert.Throws<ArgumentException>(() => TemplateGeometryValidation.ParseSurcharge(value));

    [Fact]
    public async Task ServiceRejectsInvalidSeriesExpectedVersionAndGeometryBeforeWriting()
    {
        var fake = new FakePersonalizationTemplatesClient();
        var service = new PersonalizationTemplatesService(fake);
        var input = TemplateCreationFixture.Input();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateTemplateAsync(input with
            {
                ProductId = Guid.Empty
            }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.CreateTemplateAsync(input with
            {
                SizeId = 0
            }));
        foreach (var expected in new[] { -1, int.MaxValue })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                service.CreateTemplateAsync(input with
                {
                    ExpectedVersion = expected
                }));
        }
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateTemplateAsync(input with { Zones = [] }));
        Assert.Empty(fake.Creations);
        var created = await service.CreateTemplateAsync(input);
        Assert.Equal(1, created.Header.Number);
        Assert.False(created.Header.Active);
        Assert.Equal(input, Assert.Single(fake.Creations));
    }

    [Fact]
    public async Task LatestVersionScansAscendingPagesAndSupportsAnEmptySeries()
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            ListHandler = (_, _, cursor, _) => Task.FromResult(cursor is null
                ? new CursorPage<TemplateHeader>([FakePersonalizationTemplatesClient.Sample(number: 1).Header], "next")
                : new CursorPage<TemplateHeader>([FakePersonalizationTemplatesClient.Sample(number: 7).Header], null))
        };
        var service = new PersonalizationTemplatesService(fake);
        Assert.Equal(7, await service.FindLatestNumberAsync(FakeCatalogClient.ProductId, 1));
        Assert.Equal(100, fake.Queries[0].Limit);
        Assert.Equal("next", fake.Queries[1].Cursor);
        fake.ListHandler = (_, _, _, _) => Task.FromResult(new CursorPage<TemplateHeader>([], null));
        Assert.Equal(0, await service.FindLatestNumberAsync(FakeCatalogClient.ProductId, 1));
    }

    [Theory]
    [InlineData("order")]
    [InlineData("repeatedCursor")]
    [InlineData("emptyWithCursor")]
    public async Task LatestVersionRejectsBrokenPaginationInsteadOfLooping(string scenario)
    {
        var number = 0;
        var fake = new FakePersonalizationTemplatesClient
        {
            ListHandler = (_, _, _, _) =>
            {
                number++;
                var headers = scenario == "emptyWithCursor" ? Array.Empty<TemplateHeader>()
                    : new[] { FakePersonalizationTemplatesClient.Sample(
                        number: scenario == "order" ? 1 : number).Header };
                return Task.FromResult(new CursorPage<TemplateHeader>(headers, "same"));
            }
        };
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            new PersonalizationTemplatesService(fake).FindLatestNumberAsync(FakeCatalogClient.ProductId, 1));
        Assert.Equal("INVALID_RESPONSE", error.Code);
        Assert.InRange(fake.Queries.Count, 1, 2);
    }

    private static CreateTemplateInput Zone(CreateTemplateInput input, TemplateZoneInput zone) =>
        input with
        {
            Zones = [zone, input.Zones[1]]
        };

    private static CreateTemplateInput Size(CreateTemplateInput input, TemplateSizeInput size) =>
        Zone(input, input.Zones[0] with
        {
            Sizes = [size]
        });
}
