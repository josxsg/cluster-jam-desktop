namespace ClusterJAM.Desktop.App.Infrastructure;

public interface IAdminWorkspace
{
    string SectionTitle
    {
        get;
    }

    void OnSessionEnded();
}
