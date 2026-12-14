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
                NotifyRevisionChanged();
            }
        }
    }

    public bool HasETag => !string.IsNullOrWhiteSpace(ETag);

    public void ShowSuccess(string message) => SuccessMessage = message;
    protected abstract void NotifyRevisionChanged();
}
