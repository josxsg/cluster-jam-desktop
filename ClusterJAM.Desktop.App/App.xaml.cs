using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.App.ViewModels.Dashboard;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Business.Reports;
using ClusterJAM.Desktop.Data.Auth;
using ClusterJAM.Desktop.Data.Catalog;
using ClusterJAM.Desktop.Data.Configuration;
using ClusterJAM.Desktop.Data.Diagnostics;
using ClusterJAM.Desktop.Data.Http;
using ClusterJAM.Desktop.Data.Orders;
using ClusterJAM.Desktop.Data.Personalization;
using ClusterJAM.Desktop.Data.Reports;

namespace ClusterJAM.Desktop.App;

public partial class App : Application
{
    private static readonly TimeSpan ShutdownLogoutTimeout = TimeSpan.FromSeconds(2);

    private HttpClient? _httpClient;
    private HttpClient? _mediaHttpClient;
    private LocalDiagnostics? _diagnostics;
    private AuthenticationService? _authentication;

    protected override void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        try
        {
            var settings = ApiSettings.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json"));
            // Composition root: only startup knows both Business and concrete Data adapters.
            _httpClient = ApiHttpClientFactory.Create(settings);
            _mediaHttpClient = ApiHttpClientFactory.CreateSignedMediaClient();
            _diagnostics = new LocalDiagnostics(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "ClusterJAM", "Logs"));
            var transport = new ApiHttpTransport(
                _httpClient,
                TimeSpan.FromSeconds(settings.TimeoutSeconds),
                diagnostics: _diagnostics.Write);
            IAuthClient authClient = new AuthHttpClient(transport);
            _authentication = new AuthenticationService(authClient);

            var authenticatedApi = new AuthenticatedApiExecutor(transport, _authentication);
            ICatalogClient catalogClient = new CatalogHttpClient(authenticatedApi);
            IMediaDownloader mediaDownloader = new SignedMediaHttpClient(_mediaHttpClient, _diagnostics.Write);
            var catalogService = new CatalogService(catalogClient, mediaDownloader);
            var catalogWorkspace = new CatalogWorkspaceViewModel(catalogService);

            IOrdersClient ordersClient = new OrdersHttpClient(authenticatedApi);
            var ordersService = new OrdersService(ordersClient, mediaDownloader);
            var ordersWorkspace = new OrdersWorkspaceViewModel(
                ordersService,
                new WpfOrderArtifactInteractionService(),
                new WpfOrderFulfillmentInteractionService());

            IPersonalizationPrintsClient printsClient = new PersonalizationPrintsHttpClient(authenticatedApi);
            var printsService = new PersonalizationPrintsService(printsClient, mediaDownloader);
            var printsWorkspace = new PrintsWorkspaceViewModel(
                printsService,
                new WpfPhotoInteractionService());

            IPersonalizationTemplatesClient templatesClient = new PersonalizationTemplatesHttpClient(authenticatedApi);
            var templatesWorkspace = new TemplatesWorkspaceViewModel(
                new PersonalizationTemplatesService(templatesClient), catalogService);

            IReportsClient reportsClient = new ReportsHttpClient(authenticatedApi);
            var reportsService = new ReportsService(reportsClient);
            var reportsWorkspace = new ReportsWorkspaceViewModel(reportsService);
            var dashboardWorkspace = new DashboardWorkspaceViewModel(reportsService);

            MainWindow = new MainWindow(new ShellViewModel(
                _authentication,
                catalogWorkspace,
                ordersWorkspace,
                printsWorkspace,
                templatesWorkspace,
                reportsWorkspace,
                dashboardWorkspace));
            MainWindow.Show();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show("No se pudo leer la configuración. Revisa appsettings.json y CLUSTERJAM_API_BASE_URL. "
                + "Revisa también la CA local, si está configurada.", "Cluster JAM", MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs args)
    {
        if (_authentication is { HasActiveSession: true } authentication)
        {
            // Run on a thread-pool thread so exiting never deadlocks the WPF Dispatcher context.
            Task.Run(() => authentication.LogoutBestEffortAsync(ShutdownLogoutTimeout)).GetAwaiter().GetResult();
        }
        _mediaHttpClient?.Dispose();
        _httpClient?.Dispose();
        _diagnostics?.Dispose();
        base.OnExit(args);
    }
}
