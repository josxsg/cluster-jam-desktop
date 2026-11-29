using System.Windows.Controls;
using System.Windows.Input;
using ClusterJAM.Desktop.App.ViewModels.Catalog;

namespace ClusterJAM.Desktop.App.Views.Catalog;

public partial class CatalogProductsView : UserControl
{
    public CatalogProductsView()
    {
        InitializeComponent();
    }

    private void OnProductDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is CatalogProductsViewModel viewModel && viewModel.OpenDetailCommand.CanExecute(null))
        {
            viewModel.OpenDetailCommand.Execute(null);
        }
    }
}
