using System.Windows.Controls;
using System.Windows.Input;
using ClusterJAM.Desktop.App.ViewModels.Orders;

namespace ClusterJAM.Desktop.App.Views.Orders;

public partial class OrderDetailView : UserControl
{
    public OrderDetailView()
    {
        InitializeComponent();
    }

    private void OnOrderLineDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is OrderDetailViewModel viewModel && viewModel.OpenManufacturingCommand.CanExecute(null))
        {
            viewModel.OpenManufacturingCommand.Execute(null);
        }
    }
}
