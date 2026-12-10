using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.App.ViewModels.Dashboard;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.App.ViewModels.Reports;
using ClusterJAM.Desktop.App.Views.Catalog;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Business.Reports;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class AdminAcceptanceTests(WpfUiFixture wpf)
{
    [Theory]
    [InlineData(1180, 780)]
    [InlineData(820, 620)]
    public Task AllSixRealWorkspacesNavigateRenderAndResetTogether(int width, int height) => wpf.RunAsync(async () =>
    {
        using var bindings = new BindingErrors();
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        var catalogService = new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader());
        var catalog = new CatalogWorkspaceViewModel(catalogService);
        var orders = new OrdersWorkspaceViewModel(new OrdersService(new FakeOrdersClient(), new FakeMediaDownloader()));
        var prints = new PrintsWorkspaceViewModel(
            new PersonalizationPrintsService(new FakePersonalizationPrintsClient()));
        var templates = new TemplatesWorkspaceViewModel(
            new PersonalizationTemplatesService(new FakePersonalizationTemplatesClient()), catalogService);
        var reportsService = new ReportsService(new FakeReportsClient(),
            new FixedReportTime(FakeReportsClient.Generated));
        var reports = new ReportsWorkspaceViewModel(reportsService);
        var dashboard = new DashboardWorkspaceViewModel(reportsService);
        using var shell = new ShellViewModel(auth, catalog, orders, prints, templates, reports, dashboard);
        var workspaces = new Dictionary<AdminModule, object>
        {
            [AdminModule.Catalog] = catalog,
            [AdminModule.Orders] = orders,
            [AdminModule.Prints] = prints,
            [AdminModule.Templates] = templates,
            [AdminModule.Reports] = reports,
            [AdminModule.Dashboard] = dashboard
        };
        var window = new MainWindow(shell);
        try
        {
            foreach (var module in Enum.GetValues<AdminModule>())
            {
                Assert.True(shell.SelectModuleCommand.CanExecute(null));
                shell.SelectModuleCommand.Execute(module.ToString());
                await shell.ActivateCurrentWorkspaceAsync();
                await Layout(window, width, height);
                Assert.Equal(module, shell.SelectedModule);
                Assert.Same(workspaces[module], shell.ActiveWorkspace);
                Assert.False(shell.IsBusy);
                Save((FrameworkElement)window.Content, $"Admin-{module}-{width}", width, height);
                Assert.Empty(bindings.Errors);
            }
            await shell.LogoutCommand.ExecuteAsync();
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.True(shell.ShowAuthentication);
            Assert.Empty(catalog.Products.FilteredProducts);
            Assert.Null(reports.Financial.Value);
            Assert.Null(dashboard.DailyChart);
            Assert.Empty(templates.Templates);
            Assert.Empty(bindings.Errors);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(false, 1180, 780)]
    [InlineData(false, 820, 620)]
    [InlineData(true, 1180, 780)]
    [InlineData(true, 820, 620)]
    public Task ReferenceEditorsRemainUsableAtBothSizesAndLogoutDisposesThem(bool type, int width, int height) =>
        wpf.RunAsync(async () =>
    {
        using var bindings = new BindingErrors();
        var fake = new FakeCatalogClient();
        var catalog = new CatalogWorkspaceViewModel(new CatalogService(fake, new FakeMediaDownloader()));
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        using var shell = new ShellViewModel(auth, catalog);
        await catalog.OnActivatedAsync();
        await catalog.OpenReferencesAsync();
        var refs = (CatalogReferencesViewModel)catalog.ActiveView;
        refs.SelectedTabIndex = type ? 1 : 0;
        if (type)
        {
            await refs.EditTypeCommand.ExecuteAsync();
        }
        else
        {
            await refs.EditColorCommand.ExecuteAsync();
        }
        var window = new MainWindow(shell);
        try
        {
            await Layout(window, width, height);
            var view = Find<CatalogReferencesView>((DependencyObject)window.Content)!;
            Assert.NotNull(view);
            var grid = Find<DataGrid>(view)!;
            Assert.True(grid.ActualWidth >= 280, $"Reference table width was {grid.ActualWidth}");
            var input = (TextBox)view.FindName(type ? "TypeNameInput" : "ColorNameInput");
            Assert.True(input.ActualWidth >= 200);
            Save((FrameworkElement)window.Content, $"Admin-reference-{type}-{width}", width, height);
            var scroll = (ScrollViewer)view.FindName("ReferencesScroll");
            scroll.ScrollToEnd();
            await Layout(window, width, height);
            Assert.Equal(0, scroll.ScrollableWidth);
            Save((FrameworkElement)window.Content, $"Admin-reference-{type}-{width}-bottom", width, height);
            Assert.Empty(bindings.Errors);
            await shell.LogoutCommand.ExecuteAsync();
            Assert.Same(catalog.Products, catalog.ActiveView);
            Assert.Null(refs.ActiveColorEditor);
            Assert.Null(refs.ActiveTypeEditor);
            Assert.Empty(bindings.Errors);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SecondaryCatalogViewsCannotOpenAfterSessionEndsDuringReferenceRead(bool detail) =>
        wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeCatalogClient { BeforeReferences = () => release.Task };
        using var catalog = new CatalogWorkspaceViewModel(new CatalogService(fake, new FakeMediaDownloader()));
        var pending = detail ? catalog.OpenProductDetailAsync(new CatalogProduct(FakeCatalogClient.ProductId,
            1, "Playera", null, CatalogStatus.Draft)) : catalog.OpenCreateProductAsync();
        catalog.OnSessionEnded();
        release.SetResult();
        await pending;
        Assert.Same(catalog.Products, catalog.ActiveView);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LogoutDuringReferenceRefreshDoesNotBlockOrRestoreOldLists(bool failLate) => wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var catalog = new CatalogWorkspaceViewModel(service);
        await catalog.OnActivatedAsync();
        await catalog.OpenReferencesAsync();
        var refs = (CatalogReferencesViewModel)catalog.ActiveView;
        fake.BeforeReferences = () => release.Task;
        var pending = refs.LoadAsync();
        Assert.True(refs.IsBusy);
        catalog.OnSessionEnded();
        if (failLate)
        {
            fake.Failure = new ApiException("HTTP_503", 503);
        }
        release.SetResult();
        await pending;
        Assert.Same(catalog.Products, catalog.ActiveView);
        Assert.Empty(catalog.Products.FilteredProducts);
        Assert.Empty(refs.ErrorMessage);
        Assert.Null(refs.ActiveColorEditor);
        Assert.Null(refs.ActiveTypeEditor);
    });

    private static async Task Layout(MainWindow window, int width, int height)
    {
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Background);
        content.UpdateLayout();
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T result)
        {
            return result;
        }
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(parent, index)) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static void Save(FrameworkElement content, string name, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory("artifacts/screenshots");
        using var output = File.Create($"artifacts/screenshots/{name}.png");
        encoder.Save(output);
    }

    private sealed class BindingErrors : TraceListener
    {
        private readonly SourceLevels _previous;
        public List<string> Errors { get; } = [];
        public BindingErrors()
        {
            var source = PresentationTraceSources.DataBindingSource;
            _previous = source.Switch.Level;
            source.Switch.Level = SourceLevels.Error;
            source.Listeners.Add(this);
        }
        public override void Write(string? message)
        {
            if (message is not null)
            {
                Errors.Add(message);
            }
        }
        public override void WriteLine(string? message) => Write(message);
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                var source = PresentationTraceSources.DataBindingSource;
                source.Listeners.Remove(this);
                source.Switch.Level = _previous;
            }
            base.Dispose(disposing);
        }
    }
}
