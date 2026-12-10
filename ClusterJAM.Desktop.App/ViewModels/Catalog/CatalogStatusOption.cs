using System.Collections.ObjectModel;
using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed record CatalogStatusOption(CatalogStatus Status, string Label)
{
    public override string ToString() => Label;

    public static CatalogStatusOption? Reload(ObservableCollection<CatalogStatusOption> options, CatalogStatus status)
    {
        options.Clear();
        foreach (var option in AllowedFrom(status))
        {
            options.Add(option);
        }
        return options.FirstOrDefault(option => option.Status == status) ?? options.FirstOrDefault();
    }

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
