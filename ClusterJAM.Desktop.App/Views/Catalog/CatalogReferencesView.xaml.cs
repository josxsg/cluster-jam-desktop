using System.Windows.Controls;
using System.Windows.Input;
using ClusterJAM.Desktop.App.ViewModels.Catalog;

namespace ClusterJAM.Desktop.App.Views.Catalog;

public partial class CatalogReferencesView : UserControl
{
    public CatalogReferencesView()
    {
        InitializeComponent();
    }

    private void OnColorDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is CatalogReferencesViewModel viewModel && viewModel.EditColorCommand.CanExecute(null))
        {
            viewModel.EditColorCommand.Execute(null);
        }
    }

    private void OnTypeDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is CatalogReferencesViewModel viewModel && viewModel.EditTypeCommand.CanExecute(null))
        {
            viewModel.EditTypeCommand.Execute(null);
        }
    }
}
