using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClusterJAM.Desktop.Business.Catalog;
using Microsoft.Win32;

namespace ClusterJAM.Desktop.App.Infrastructure;

public sealed class WpfPhotoInteractionService : IPhotoInteractionService
{
    public PhotoFileSelection? PickImageFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleccionar fotografía de producto",
            Filter = "Imágenes PNG o JPEG (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        var info = new FileInfo(dialog.FileName);
        if (info.Length > CatalogValidation.MaxPhotoBytes)
        {
            throw new ArgumentException("La imagen excede el tamaño máximo permitido de 10 MB.");
        }

        var bytes = File.ReadAllBytes(dialog.FileName);
        return new PhotoFileSelection(Path.GetFileName(dialog.FileName), bytes);
    }

    public bool ConfirmRetirePhoto(string sideLabel, string colorName)
    {
        return AdminDialog.Confirm("Retirar fotografía",
            $"¿Deseas retirar la fotografía {sideLabel} del color «{colorName}»? "
            + "La imagen dejará de estar activa en el catálogo hasta que subas una nueva.");
    }

    public void ShowFullImage(string title, BitmapSource image)
    {
        var viewer = AdminDialog.CreateWindow(title, 900, 720);
        viewer.MinWidth = 520;
        viewer.MinHeight = 420;

        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Image
            {
                Source = image,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(scroll, 0);
        root.Children.Add(scroll);

        var closeButton = new Button
        {
            Content = "Cerrar",
            Padding = new Thickness(18, 8, 18, 8),
            Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            IsCancel = true
        };
        closeButton.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        closeButton.Click += (_, _) => viewer.Close();
        Grid.SetRow(closeButton, 1);
        root.Children.Add(closeButton);

        viewer.Content = root;
        viewer.ShowDialog();
    }
}
