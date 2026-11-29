using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed record CatalogTypeFilterOption(int? TypeId, string Label)
{
    public override string ToString() => Label;
}

public sealed record CatalogStatusFilterOption(CatalogStatus? Status, string Label)
{
    public override string ToString() => Label;
}

public sealed class CatalogProductRowViewModel(CatalogProduct product, string typeName)
{
    public CatalogProduct Product
    {
        get;
    } = product;

    public Guid Id => Product.Id;

    public string ShortId => Product.Id.ToString("D")[..8];

    public int TypeId => Product.TypeId;

    public string TypeName
    {
        get;
    } = typeName;

    public string Name => Product.Name;

    public string DescriptionPreview => FormatPreview(Product.Description);

    public CatalogStatus Status => Product.Status;

    private static string FormatPreview(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "Sin descripción";
        }
        var singleLine = description.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
        return singleLine.Length <= 90 ? singleLine : singleLine[..87] + "...";
    }
}
