namespace ClusterJAM.Desktop.Data.Personalization;

internal sealed record TemplateDimensionsDto(string? WidthMm, string? HeightMm);

internal sealed record TemplateHeaderDto(
    Guid? Id,
    Guid? ProductId,
    int? SizeId,
    int? Number,
    bool? Active,
    TemplateDimensionsDto? Front,
    TemplateDimensionsDto? Back,
    IReadOnlyList<TemplateZoneDto>? Zones,
    string? PresetCode = null,
    string? PresetName = null,
    int? PresetRevision = null);

internal sealed record TemplateZoneDto(
    Guid? Id,
    string? Code,
    string? Side,
    string? XMm,
    string? YMm,
    string? WidthMm,
    string? HeightMm,
    IReadOnlyList<TemplateSizeDto>? Sizes);

internal sealed record TemplateSizeDto(
    Guid? Id,
    string? Label,
    string? WidthMm,
    string? HeightMm,
    long? SurchargeCents,
    string? Currency);

internal sealed record TemplatePageDto(IReadOnlyList<TemplateHeaderDto>? Items, string? NextCursor);
