using ClusterJAM.Desktop.App.Infrastructure;

namespace ClusterJAM.Desktop.App.ViewModels;

public sealed class CatalogModulePlaceholderViewModel : ObservableObject, IAdminWorkspace
{
    public string SectionTitle => "Catálogo";

    public int SessionResets
    {
        get; private set;
    }

    public void OnSessionEnded() => SessionResets++;
}
