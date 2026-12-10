using ClusterJAM.Desktop.App.Infrastructure;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public abstract class CatalogListViewModel : ObservableObject
{
    private bool _isBusy;
    private bool _isLoadingMore;

    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(ShowEmptyState));
                NotifyCommands();
            }
        }
    }

    public bool IsLoadingMore
    {
        get => _isLoadingMore;
        protected set
        {
            if (SetProperty(ref _isLoadingMore, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                NotifyCommands();
            }
        }
    }

    public bool IsIdle => !IsBusy && !IsLoadingMore;

    public abstract bool ShowEmptyState
    {
        get;
    }
    protected abstract void NotifyCommands();
}
