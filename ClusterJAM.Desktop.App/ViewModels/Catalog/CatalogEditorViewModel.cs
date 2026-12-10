namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public abstract class CatalogEditorViewModel : CatalogOperationViewModel
{
    private string _etag = "";

    public string ETag
    {
        get => _etag;
        protected set
        {
            if (SetProperty(ref _etag, value))
            {
                OnPropertyChanged(nameof(HasETag));
                OnPropertyChanged(nameof(RevisionLabel));
                NotifyRevisionChanged();
            }
        }
    }

    public bool HasETag => !string.IsNullOrWhiteSpace(ETag);

    public string RevisionLabel => HasETag
        ? $"Revisión vigente (ETag): {ETag}"
        : "Cargando revisión vigente...";

    public void ShowSuccess(string message) => SuccessMessage = message;
    protected abstract void NotifyRevisionChanged();
}
