using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class CatalogVariantRowViewModel(
    CatalogVariant variant,
    string sizeCode,
    string colorName,
    string colorHex)
{
    public CatalogVariant Variant
    {
        get;
    } = variant;

    public Guid Id => Variant.Id;

    public string Sku => Variant.Sku;

    public string SizeCode
    {
        get;
    } = sizeCode;

    public string ColorName
    {
        get;
    } = colorName;

    public string ColorHex
    {
        get;
    } = colorHex;

    public long BasePriceCents => Variant.BasePriceCents;

    public string Currency => Variant.Currency;

    public CatalogStatus Status => Variant.Status;

    public string DisplayLabel => $"{Sku} · {SizeCode} · {ColorName}";
}
