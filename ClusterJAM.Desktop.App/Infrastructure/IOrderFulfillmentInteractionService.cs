using System.Windows;

namespace ClusterJAM.Desktop.App.Infrastructure;

public interface IOrderFulfillmentInteractionService
{
    bool ConfirmAction(string title, string message);
}

public sealed class WpfOrderFulfillmentInteractionService : IOrderFulfillmentInteractionService
{
    public bool ConfirmAction(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
        == MessageBoxResult.Yes;
}
