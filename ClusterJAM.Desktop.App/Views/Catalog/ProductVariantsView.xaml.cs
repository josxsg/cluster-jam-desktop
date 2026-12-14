using System.Windows;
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

    private void OnEditorLayoutSizeChanged(object sender, SizeChangedEventArgs args)
    {
        var grid = (Grid)sender;
        var editor = (Border)grid.Children[1];
        var stacked = grid.ActualWidth < 760;
        Grid.SetRow(editor, stacked ? 1 : 0);
        Grid.SetColumn(editor, stacked ? 0 : 1);
        editor.Width = stacked ? double.NaN : 340;
        editor.Margin = stacked ? new Thickness(0, 12, 0, 0) : new Thickness(16, 0, 0, 0);
    }

    private void OnVariantDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (DataContext is ProductVariantsViewModel viewModel && viewModel.EditVariantCommand.CanExecute(null))
        {
            viewModel.EditVariantCommand.Execute(null);
        }
    }
}
