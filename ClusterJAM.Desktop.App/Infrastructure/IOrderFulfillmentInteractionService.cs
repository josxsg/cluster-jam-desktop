namespace ClusterJAM.Desktop.App.Infrastructure;

public interface IOrderFulfillmentInteractionService
{
    bool ConfirmAction(string title, string message);
}

public sealed class WpfOrderFulfillmentInteractionService : IOrderFulfillmentInteractionService
{
    public bool ConfirmAction(string title, string message) =>
        AdminDialog.Confirm(title, message);
}
