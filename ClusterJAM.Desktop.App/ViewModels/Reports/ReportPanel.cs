using ClusterJAM.Desktop.App.Infrastructure;

namespace ClusterJAM.Desktop.App.ViewModels.Reports;

public sealed class ReportPanel<T> : ObservableObject where T : class
{
    private T? _value;
    private string _errorMessage = "";
    private bool _isLoading;

    public T? Value
    {
        get => _value;
        private set
        {
            if (SetProperty(ref _value, value))
            {
                OnPropertyChanged(nameof(HasValue));
            }
        }
    }

    public bool HasValue => Value is not null;

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public void Clear()
    {
        Value = null;
        ErrorMessage = "";
        IsLoading = false;
    }

    public async Task LoadAsync(Func<CancellationToken, Task<T>> read, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Clear();
        IsLoading = true;
        try
        {
            var result = await read(token);
            token.ThrowIfCancellationRequested();
            Value = result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A new interval or ended session owns the visible state now.
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                ErrorMessage = ReportPresentation.Error(error);
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }
}
