using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed record CatalogStatusOption(CatalogStatus Status, string Label)
{
    public override string ToString() => Label;

    public static IReadOnlyList<CatalogStatusOption> AllowedFrom(CatalogStatus current) =>
        CatalogValidation.AllowedStatusesFrom(current)
            .Select(status => new CatalogStatusOption(status, FormatLabel(status)))
            .ToArray();

    public static string FormatLabel(CatalogStatus status) => status switch
    {
        CatalogStatus.Draft => "Borrador",
        CatalogStatus.Published => "Publicado",
        CatalogStatus.Retired => "Retirado",
        _ => status.ToString()
    };
}
