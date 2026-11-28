using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.Views;
using ClusterJAM.Desktop.Business.Authentication;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class RenderingTests(WpfUiFixture wpf)
{
    [Theory]
    [InlineData("Login", 1120, 740)]
    [InlineData("RequestRecovery", 1120, 740)]
    [InlineData("ResetPassword", 1120, 740)]
    [InlineData("Restricted", 1120, 740)]
    [InlineData("Administration", 1120, 740)]
    [InlineData("ResetPassword", 820, 580)]
    [InlineData("Administration", 820, 580)]
    public Task ShellAndAuthenticationScreensRenderWithoutBindingErrors(string screen, int width, int height) =>
        wpf.RunAsync(() => RenderAsync(screen, width, height));

    private static async Task RenderAsync(string screen, int width, int height)
    {
        using var listener = new BindingErrors();
        var source = PresentationTraceSources.DataBindingSource;
        source.Listeners.Add(listener);
        source.Switch.Level = SourceLevels.Error;
        try
        {
            var fake = new FakeAuthClient { Role = screen == "Restricted" ? "cliente" : "administrador" };
            using var shell = new ShellViewModel(new AuthenticationService(fake));
            var auth = shell.Authentication;
            if (screen is "Administration" or "Restricted")
            {
                auth.Email = "admin@example.com";
                auth.Password = "Password123!";
                await auth.SubmitCommand.ExecuteAsync();
            }
            else
            {
                auth.NavigateCommand.Execute(screen);
            }
            var window = new MainWindow(shell);
            try
            {
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                if (screen == "Administration")
                {
                    Assert.NotNull(FindDescendant<AdminShellView>(content));
                    Assert.NotNull(FindDescendant<CatalogPlaceholderView>(content));
                }
                else
                {
                    // Verify the PasswordBox bridge in both directions and its clearing behavior.
                    var password = FindDescendant<PasswordBox>(content, "PasswordInput");
                    Assert.NotNull(password);
                    auth.Password = "synthetic-test-password";
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Assert.Equal(auth.Password, password!.Password);
                    password.Password = "changed-test-password";
                    Assert.Equal(password.Password, auth.Password);
                    auth.Password = "";
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Assert.Empty(password.Password);
                    Assert.Empty(PasswordBinding.GetValue(password));
                }

                Assert.Empty(listener.Errors);

                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
                Directory.CreateDirectory(directory);
                using var output = File.Create(Path.Combine(directory, $"{screen}-{width}.png"));
                encoder.Save(output);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            source.Listeners.Remove(listener);
        }
    }

    private static T? FindDescendant<T>(DependencyObject root, string? name = null) where T : FrameworkElement
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current is T match && (name is null || match.Name == name))
            {
                return match;
            }
            var count = VisualTreeHelper.GetChildrenCount(current);
            for (var index = 0; index < count; index++)
            {
                queue.Enqueue(VisualTreeHelper.GetChild(current, index));
            }
        }
        return null;
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Errors { get; } = [];

        public override void Write(string? message)
        {
            if (message is not null)
            {
                Errors.Add(message);
            }
        }

        public override void WriteLine(string? message)
        {
            if (message is not null)
            {
                Errors.Add(message);
            }
        }
    }
}
