using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App.Infrastructure;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class AdminDialogTests(WpfUiFixture wpf)
{
    [Theory]
    [InlineData("Confirmar", true)]
    [InlineData("Cancelar", false)]
    [InlineData(null, false)]
    public Task ConfirmationRequiresAnExplicitPositiveChoice(string? choice, bool expected) => wpf.RunAsync(async () =>
    {
        const string title = "Confirmar operación de prueba";
        var interaction = OnDialogOpened(title, window =>
        {
            Assert.Equal(ResizeMode.NoResize, window.ResizeMode);
            Assert.Equal(SizeToContent.Height, window.SizeToContent);
            Assert.Contains(Descendants<TextBlock>(window), text => text.Text == "¿Deseas continuar?");
            var cancel = Assert.Single(Descendants<Button>(window), button => Equals(button.Content, "Cancelar"));
            Assert.True(cancel.IsCancel);
            var confirm = Assert.Single(Descendants<Button>(window), button => Equals(button.Content, "Confirmar"));
            Assert.False(confirm.IsDefault);
            Assert.Same(window.FindResource("PrimaryButton"), confirm.Style);
            if (choice is not null)
            {
                Click(window, choice);
            }
        });

        var result = AdminDialog.Confirm(title, "¿Deseas continuar?");
        await interaction;
        Assert.Equal(expected, result);
    });

    [Fact]
    public Task InformationalMessageHasOneAcknowledgmentAction() => wpf.RunAsync(async () =>
    {
        const string title = "Aviso de conexión de prueba";
        var interaction = OnDialogOpened(title, window =>
        {
            var button = Assert.Single(Descendants<Button>(window));
            Assert.Equal("Aceptar", button.Content);
            Assert.Contains(Descendants<TextBlock>(window), text => text.Text == "Revisa la conexión.");
            Click(window, "Aceptar");
        });

        AdminDialog.ShowMessage(title, "Revisa la conexión.");
        await interaction;
    });

    [Theory]
    [InlineData("Confirmar", true)]
    [InlineData("Cancelar", false)]
    public Task PhotoRetirementUsesThemedConfirmationWithPhotoAndColorContext(string choice, bool expected) =>
        wpf.RunAsync(async () =>
    {
        var interaction = OnDialogOpened("Retirar fotografía", window =>
        {
            var message = Assert.Single(Descendants<TextBlock>(window), text => text.Text.Contains("¿Deseas retirar"));
            Assert.Contains("Frente", message.Text);
            Assert.Contains("Blanco", message.Text);
            Click(window, choice);
        });

        var result = new WpfPhotoInteractionService().ConfirmRetirePhoto("Frente", "Blanco");
        await interaction;
        Assert.Equal(expected, result);
    });

    [Fact]
    public Task OrderFulfillmentHonorsCancellation() => wpf.RunAsync(async () =>
    {
        const string title = "Confirmar entrega de prueba";
        var interaction = OnDialogOpened(title, window => Click(window, "Cancelar"));

        var result = new WpfOrderFulfillmentInteractionService().ConfirmAction(title, "¿Marcar como entregado?");
        await interaction;
        Assert.False(result);
    });

    [Fact]
    public Task FullImageViewerShowsTheImageAndCanBeClosed() => wpf.RunAsync(async () =>
    {
        var image = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4);
        const string title = "Fotografía completa de prueba";
        var interaction = OnDialogOpened(title, window =>
        {
            Assert.Equal(520, window.MinWidth);
            Assert.Equal(420, window.MinHeight);
            Assert.Equal("Roboto", window.FontFamily.FamilyNames.Values.First());
            var displayed = Assert.Single(Descendants<Image>(window));
            Assert.Same(image, displayed.Source);
            Assert.Equal(Stretch.Uniform, displayed.Stretch);
            var scroll = Assert.Single(Descendants<ScrollViewer>(window));
            Assert.Equal(ScrollBarVisibility.Auto, scroll.HorizontalScrollBarVisibility);
            Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
            var close = Assert.Single(Descendants<Button>(window), button => Equals(button.Content, "Cerrar"));
            Assert.True(close.IsCancel);
            Click(window, "Cerrar");
        });

        new WpfPhotoInteractionService().ShowFullImage(title, image);
        await interaction;
    });

    private static Task OnDialogOpened(string title, Action<Window> interact) =>
        Dispatcher.CurrentDispatcher.InvokeAsync(() =>
    {
        var windows = PresentationSource.CurrentSources.OfType<HwndSource>()
            .Select(source => source.RootVisual).OfType<Window>()
            .Where(window => window.Dispatcher.CheckAccess() && window.Title == title).ToArray();
        try
        {
            interact(Assert.Single(windows));
        }
        finally
        {
            // Also close on a failed assertion so a test never leaves a modal dialog open.
            foreach (var window in windows)
            {
                window.Close();
            }
        }
    }, DispatcherPriority.ApplicationIdle).Task;

    private static void Click(Window window, string label) =>
        Assert.Single(Descendants<Button>(window), button => Equals(button.Content, label))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match)
        {
            yield return match;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var descendant in Descendants<T>(VisualTreeHelper.GetChild(root, index)))
            {
                yield return descendant;
            }
        }
    }
}
