using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Data.Auth;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class PasswordInputTests(WpfUiFixture wpf)
{
    [Theory]
    [InlineData(null, 0, "", AuthScreen.Administration)]
    [InlineData("CONNECTION_FAILED", 0, "No se pudo conectar", AuthScreen.Login)]
    [InlineData("INVALID_CREDENTIALS", 401, "El correo o la contraseña son incorrectos", AuthScreen.Login)]
    public Task FirstPasswordEntryReachesLoginAndShowsItsActualResult(string? code, int status,
        string expectedMessage, AuthScreen expectedScreen) =>
        wpf.RunAsync(async () =>
        {
            var fake = new FakeAuthClient { Failure = code is null ? null : new ApiException(code, status) };
            using var shell = new ShellViewModel(new AuthenticationService(fake));
            var viewModel = shell.Authentication;
            var window = await PrepareWindowAsync(shell);
            try
            {
                var email = FindDescendant<TextBox>((DependencyObject)window.Content, "EmailInput");
                var password = FindDescendant<PasswordBox>((DependencyObject)window.Content, "PasswordInput");
                Assert.Empty(viewModel.Password);
                email.Text = "admin@example.com";
                password.Password = "SyntheticPassword123!";
                Assert.Equal(password.Password, viewModel.Password);

                await viewModel.SubmitCommand.ExecuteAsync();
                await Dispatcher.Yield(DispatcherPriority.Background);

                Assert.Equal(1, fake.LoginCount);
                Assert.Equal(expectedScreen, viewModel.Screen);
                Assert.Equal(code is null, shell.IsAuthenticatedAdmin);
                Assert.Equal(code is not null, viewModel.IsError);
                if (code is not null)
                {
                    Assert.Contains(expectedMessage, viewModel.Message);
                    Assert.DoesNotContain("Escribe tu contraseña", viewModel.Message);
                }
                Assert.Empty(password.Password);
                Assert.Empty(viewModel.Password);
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task FirstPasswordEntriesReachPasswordRecovery() =>
        wpf.RunAsync(async () =>
        {
            using var shell = new ShellViewModel(new AuthenticationService(new FakeAuthClient()));
            var viewModel = shell.Authentication;
            viewModel.NavigateCommand.Execute("RequestRecovery");
            viewModel.Email = "admin@example.com";
            await viewModel.SubmitCommand.ExecuteAsync();
            var window = await PrepareWindowAsync(shell);
            try
            {
                var root = (DependencyObject)window.Content;
                FindDescendant<TextBox>(root, "EmailInput").Text = "admin@example.com";
                FindDescendant<TextBox>(root, "CodeInput").Text = "012345";
                FindDescendant<PasswordBox>(root, "PasswordInput").Password = "NewSyntheticPassword123!";
                FindDescendant<PasswordBox>(root, "ConfirmationInput").Password = "NewSyntheticPassword123!";

                await viewModel.SubmitCommand.ExecuteAsync();
                await Dispatcher.Yield(DispatcherPriority.Background);

                Assert.Equal(AuthScreen.Login, viewModel.Screen);
                Assert.False(viewModel.IsError);
                Assert.Contains("Contraseña actualizada", viewModel.Message);
                Assert.Empty(viewModel.Password);
                Assert.Empty(viewModel.PasswordConfirmation);
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task EmptyPasswordShowsValidationWithoutCallingServer() =>
        wpf.RunAsync(async () =>
        {
            var fake = new FakeAuthClient { Failure = new ApiException("CONNECTION_FAILED") };
            using var shell = new ShellViewModel(new AuthenticationService(fake));
            var viewModel = shell.Authentication;
            var window = await PrepareWindowAsync(shell);
            try
            {
                FindDescendant<TextBox>((DependencyObject)window.Content, "EmailInput").Text = "admin@example.com";
                await viewModel.SubmitCommand.ExecuteAsync();
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert.Equal(0, fake.LoginCount);
                Assert.True(viewModel.IsError);
                Assert.Equal("Escribe tu contraseña.", viewModel.Message);
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task OfflineLoginCanBeRetriedAfterPasswordIsCleared() =>
        wpf.RunAsync(async () =>
        {
            var transport = new OfflineTransport();
            using var http = new HttpClient(transport) { BaseAddress = new Uri("https://localhost:8443/") };
            using var shell = new ShellViewModel(new AuthenticationService(new AuthHttpClient(http)));
            var viewModel = shell.Authentication;
            var window = await PrepareWindowAsync(shell);
            try
            {
                var root = (DependencyObject)window.Content;
                FindDescendant<TextBox>(root, "EmailInput").Text = "admin@example.com";
                var password = FindDescendant<PasswordBox>(root, "PasswordInput");
                for (var attempt = 1; attempt <= 2; attempt++)
                {
                    password.Password = "SyntheticPassword123!";
                    Assert.Equal(password.Password, viewModel.Password);
                    await viewModel.SubmitCommand.ExecuteAsync();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Assert.Equal(attempt, transport.RequestCount);
                    Assert.Equal(AuthScreen.Login, viewModel.Screen);
                    Assert.True(viewModel.IsError);
                    Assert.Contains("No se pudo conectar", viewModel.Message);
                    Assert.DoesNotContain("Escribe tu contraseña", viewModel.Message);
                    Assert.Empty(password.Password);
                }
            }
            finally
            {
                window.Close();
            }
        });

    private static async Task<MainWindow> PrepareWindowAsync(ShellViewModel viewModel)
    {
        var window = new MainWindow(viewModel);
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(1120, 740));
        content.Arrange(new Rect(0, 0, 1120, 740));
        content.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Background);
        return window;
    }

    private static T FindDescendant<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current is T match && match.Name == name)
            {
                return match;
            }
            var count = VisualTreeHelper.GetChildrenCount(current);
            for (var index = 0; index < count; index++)
            {
                queue.Enqueue(VisualTreeHelper.GetChild(current, index));
            }
        }
        throw new InvalidOperationException($"Element '{name}' of type {typeof(T).Name} was not found.");
    }

    private sealed class OfflineTransport : HttpMessageHandler
    {
        public int RequestCount
        {
            get; private set;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            throw new HttpRequestException("Synthetic connection refusal.");
        }
    }
}
