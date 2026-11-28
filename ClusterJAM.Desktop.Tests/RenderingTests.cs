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
    public Task AuthenticationScreensRenderWithoutBindingErrors(string screen, int width, int height) =>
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
            using var viewModel = new AuthenticationViewModel(new AuthenticationService(fake));
            if (screen is "Administration" or "Restricted")
            {
                viewModel.Email = "admin@example.com";
                viewModel.Password = "Password123!";
                await viewModel.SubmitCommand.ExecuteAsync();
            }
            else
            {
                viewModel.NavigateCommand.Execute(screen);
            }
            var window = new MainWindow(viewModel);
            try
            {
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                // Verify the PasswordBox bridge in both directions and its clearing behavior.
                var password = (PasswordBox)window.FindName("PasswordInput");
                viewModel.Password = "synthetic-test-password";
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert.Equal(viewModel.Password, password.Password);
                password.Password = "changed-test-password";
                Assert.Equal(password.Password, viewModel.Password);
                viewModel.Password = "";
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert.Empty(password.Password);
                Assert.Empty(PasswordBinding.GetValue(password));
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
