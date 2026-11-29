using System.Windows.Controls;
using System.Windows.Input;
using ClusterJAM.Desktop.App.ViewModels.Catalog;

namespace ClusterJAM.Desktop.App.Views.Catalog;

public partial class ProductVariantsView : UserControl
{
    public ProductVariantsView()
    {
        InitializeComponent();
    }

    private void OnVariantDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is ProductVariantsViewModel viewModel && viewModel.EditVariantCommand.CanExecute(null))
        {
            viewModel.EditVariantCommand.Execute(null);
        }
    }
}
