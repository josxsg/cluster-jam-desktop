using System.Windows;
using System.Windows.Controls;

namespace ClusterJAM.Desktop.App.Infrastructure;

/// <summary>Shared visual identity for application-owned secondary windows.</summary>
public static class AdminDialog
{
    public static Window CreateWindow(string title, double width, double height)
    {
        var owner = Application.Current?.MainWindow;
        var window = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            FontSize = 13
        };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/ClusterJAM.Desktop.App;component/Styles/Theme.xaml", UriKind.Relative)
        });
        window.SetResourceReference(Control.FontFamilyProperty, "AppFont");
        window.SetResourceReference(Control.BackgroundProperty, "SurfaceBackgroundBrush");
        window.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        return window;
    }

    public static bool Confirm(string title, string message) => Show(title, message, confirmation: true);

    public static void ShowMessage(string title, string message) => Show(title, message, confirmation: false);

    private static bool Show(string title, string message, bool confirmation)
    {
        var window = CreateWindow(title, 460, 280);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;

        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12)
        });
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 24, 0, 0)
        };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => window.DialogResult = false;
        var confirm = new Button { Content = confirmation ? "Confirmar" : "Aceptar", Margin = new Thickness(0) };
        confirm.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        confirm.Click += (_, _) => window.DialogResult = true;
        if (confirmation)
        {
            actions.Children.Add(cancel);
        }
        actions.Children.Add(confirm);
        content.Children.Add(actions);

        var card = new Border { Child = content, Margin = new Thickness(20) };
        card.SetResourceReference(FrameworkElement.StyleProperty, "CardBorder");
        window.Content = card;
        window.Loaded += (_, _) => (confirmation ? cancel : confirm).Focus();
        return window.ShowDialog() == true;
    }
}
