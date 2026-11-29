namespace ClusterJAM.Desktop.App.Infrastructure;

public interface IAdminWorkspace
{
    string SectionTitle
    {
        get;
    }

    Task OnActivatedAsync() => Task.CompletedTask;

    void OnSessionEnded();
}
