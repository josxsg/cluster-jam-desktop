using System.Windows.Controls;
using System.Windows.Input;
using ClusterJAM.Desktop.App.ViewModels.Orders;

namespace ClusterJAM.Desktop.App.Views.Orders;

public partial class OrdersListView : UserControl
{
    public OrdersListView()
    {
        InitializeComponent();
    }

    private void OnOrderDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is OrdersListViewModel viewModel && viewModel.OpenDetailCommand.CanExecute(null))
        {
            viewModel.OpenDetailCommand.Execute(null);
        }
    }
}
