namespace ClusterJAM.Desktop.Business.Personalization;

public enum TemplateSide
{
    Front,
    Back
}

public enum TemplateSizeLabel
{
    Small,
    Medium,
    Large
}

public sealed record TemplateDimensions(decimal WidthMm, decimal HeightMm);

public sealed record TemplateHeader(
    Guid Id,
    Guid ProductId,
    int SizeId,
    int Number,
    bool Active,
    TemplateDimensions Front,
    TemplateDimensions Back,
    string? PresetCode = null,
    string? PresetName = null,
    int? PresetRevision = null);

public sealed record TemplateAllowedSize(
    Guid Id,
    TemplateSizeLabel Label,
    TemplateDimensions Dimensions,
    long SurchargeCents,
    string Currency);

public sealed record TemplateZone(
    Guid Id,
    string Code,
    TemplateSide Side,
    decimal XMm,
    decimal YMm,
    TemplateDimensions Dimensions,
    IReadOnlyList<TemplateAllowedSize> Sizes);

public sealed record TemplateVersion(TemplateHeader Header, IReadOnlyList<TemplateZone> Zones);
