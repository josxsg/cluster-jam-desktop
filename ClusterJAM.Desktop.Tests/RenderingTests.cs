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
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.App.Views;
using ClusterJAM.Desktop.App.Views.Catalog;
using ClusterJAM.Desktop.App.Views.Orders;
using ClusterJAM.Desktop.App.Views.Personalization;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Orders;
using ClusterJAM.Desktop.Business.Personalization;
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

    [Theory]
    [InlineData("CatalogList", 1180, 780)]
    [InlineData("CatalogList", 820, 620)]
    [InlineData("CatalogCreate", 1180, 780)]
    [InlineData("CatalogDetailEditor", 1180, 780)]
    [InlineData("CatalogDetailVariantCreate", 1180, 780)]
    [InlineData("CatalogDetailVariantCreate", 820, 620)]
    [InlineData("CatalogDetailVariants", 1180, 780)]
    [InlineData("CatalogDetailVariants", 820, 620)]
    [InlineData("CatalogDetailInventory", 1180, 780)]
    [InlineData("CatalogDetailInventory", 820, 620)]
    [InlineData("CatalogDetailPhotos", 1180, 780)]
    [InlineData("CatalogDetailPhotos", 820, 620)]
    public Task CatalogWorkspaceScreensRenderWithoutBindingErrors(string scenario, int width, int height) =>
        wpf.RunAsync(() => RenderCatalogAsync(scenario, width, height));

    [Theory]
    [InlineData("OrdersList", 1180, 780)]
    [InlineData("OrdersList", 820, 620)]
    [InlineData("OrdersDetailPickup", 1180, 780)]
    [InlineData("OrdersDetailShipping", 1180, 780)]
    [InlineData("OrdersDetailShipping", 820, 620)]
    [InlineData("OrdersDetailDispatchForm", 1180, 780)]
    [InlineData("OrdersDetailDispatchForm", 820, 620)]
    [InlineData("OrdersManufacturing", 1180, 780)]
    [InlineData("OrdersManufacturing", 820, 620)]
    public Task OrdersWorkspaceScreensRenderWithoutBindingErrors(string scenario, int width, int height) =>
        wpf.RunAsync(() => RenderOrdersAsync(scenario, width, height));

    [Theory]
    [InlineData("PrintsListAndDetail", 1180, 780)]
    [InlineData("PrintsListAndDetail", 820, 620)]
    [InlineData("PrintsCreatePanel", 1180, 780)]
    public Task PrintsWorkspaceScreensRenderWithoutBindingErrors(string scenario, int width, int height) =>
        wpf.RunAsync(() => RenderPrintsAsync(scenario, width, height));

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
            else if (screen == "ResetPassword")
            {
                auth.NavigateCommand.Execute("RequestRecovery");
                auth.Email = "admin@example.com";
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

                AssertNoTechnicalMetadata(content);
                Assert.Empty(listener.Errors);
                SaveScreenshot(content, $"{screen}-{width}.png", width, height);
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

    private static async Task RenderCatalogAsync(string scenario, int width, int height)
    {
        using var listener = new BindingErrors();
        var source = PresentationTraceSources.DataBindingSource;
        source.Listeners.Add(listener);
        source.Switch.Level = SourceLevels.Error;
        try
        {
            var authFake = new FakeAuthClient();
            var catalogFake = new FakeCatalogClient
            {
                TrackPhotosBySlot = true,
                ListProductsHandler = (_, _) => new PagedResult<CatalogProduct>(
                    [
                        new CatalogProduct(FakeCatalogClient.ProductId, 1, "Playera Core", "Algodón 100%",
                            CatalogStatus.Published),
                        new CatalogProduct(Guid.Parse("11111111-1111-4111-8111-111111111199"), 2, "Sudadera Studio",
                            "Edición borrador", CatalogStatus.Draft)
                    ],
                    Guid.Parse("11111111-1111-4111-8111-111111111199"))
            };
            catalogFake.PhotosBySlot[(FakeCatalogClient.ProductId, 1, PhotoSide.Front)] = new VersionedResource<ProductPhoto>(
                new ProductPhoto(FakeCatalogClient.PhotoId, FakeCatalogClient.ProductId, 1, PhotoSide.Front, true),
                "\"ph-front-1\"");
            var catalogService = new CatalogService(
                catalogFake,
                new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng });
            var workspace = new CatalogWorkspaceViewModel(catalogService);
            using var shell = new ShellViewModel(new AuthenticationService(authFake), workspace);

            shell.Authentication.Email = "admin@example.com";
            shell.Authentication.Password = "Password123!";
            await shell.Authentication.SubmitCommand.ExecuteAsync();
            await workspace.OnActivatedAsync();

            if (scenario == "CatalogCreate")
            {
                await workspace.OpenCreateProductAsync();
            }
            else if (scenario is "CatalogDetailEditor" or "CatalogDetailVariants" or "CatalogDetailVariantCreate" or "CatalogDetailInventory" or "CatalogDetailPhotos")
            {
                await workspace.OpenProductDetailAsync(workspace.Products.FilteredProducts[0].Product);
                if (scenario == "CatalogDetailVariantCreate" && workspace.ActiveView is ProductDetailViewModel createDetail)
                {
                    createDetail.SelectedTabIndex = 1;
                    await createDetail.Variants.EnsureLoadedAsync();
                    createDetail.Variants.OpenCreateEditor();
                }
                else if (scenario == "CatalogDetailVariants" && workspace.ActiveView is ProductDetailViewModel detail)
                {
                    detail.SelectedTabIndex = 1;
                    await detail.Variants.EnsureLoadedAsync();
                    detail.Variants.SelectedVariant = detail.Variants.Variants[0];
                    await detail.Variants.OpenEditEditorAsync();
                }
                else if (scenario == "CatalogDetailInventory" && workspace.ActiveView is ProductDetailViewModel invDetail)
                {
                    await invDetail.OpenVariantInventoryAsync(invDetail.Variants.Variants[0]);
                }
                else if (scenario == "CatalogDetailPhotos" && workspace.ActiveView is ProductDetailViewModel photoDetail)
                {
                    await photoDetail.OpenPhotosTabAsync();
                }
            }

            var window = new MainWindow(shell);
            try
            {
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                Assert.NotNull(FindDescendant<AdminShellView>(content));
                Assert.NotNull(FindDescendant<CatalogWorkspaceView>(content));
                switch (scenario)
                {
                    case "CatalogList":
                        Assert.NotNull(FindDescendant<CatalogProductsView>(content));
                        break;
                    case "CatalogCreate":
                        Assert.NotNull(FindDescendant<ProductEditorView>(content));
                        break;
                    case "CatalogDetailEditor":
                        Assert.NotNull(FindDescendant<ProductDetailView>(content));
                        Assert.NotNull(FindDescendant<ProductEditorView>(content));
                        break;
                    case "CatalogDetailVariantCreate":
                    case "CatalogDetailVariants":
                        Assert.NotNull(FindDescendant<ProductDetailView>(content));
                        Assert.NotNull(FindDescendant<ProductVariantsView>(content));
                        break;
                    case "CatalogDetailInventory":
                        Assert.NotNull(FindDescendant<ProductDetailView>(content));
                        Assert.NotNull(FindDescendant<VariantInventoryView>(content));
                        break;
                    case "CatalogDetailPhotos":
                        Assert.NotNull(FindDescendant<ProductDetailView>(content));
                        Assert.NotNull(FindDescendant<ProductPhotosView>(content));
                        break;
                }
                AssertNoTechnicalMetadata(content);
                Assert.Empty(listener.Errors);
                SaveScreenshot(content, $"{scenario}-{width}.png", width, height);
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

    private static async Task RenderOrdersAsync(string scenario, int width, int height)
    {
        using var listener = new BindingErrors();
        var source = PresentationTraceSources.DataBindingSource;
        source.Listeners.Add(listener);
        source.Switch.Level = SourceLevels.Error;
        try
        {
            var authFake = new FakeAuthClient();
            var ordersFake = new FakeOrdersClient
            {
                ListOrdersAsyncHandler = (_, page, size, _) => Task.FromResult(new IndexedPage<OrderSummary>(
                    [
                        FakeOrdersClient.CreateSampleSummary(FakeOrdersClient.OrderId, "JAM-000124",
                            OrderStatus.Confirmed, 58000, productionPending: true),
                        FakeOrdersClient.CreateSampleSummary(FakeOrdersClient.SecondOrderId, "JAM-000125",
                            OrderStatus.Cancelled, 55000, cancellationReason: OrderCancellationReason.OutOfStock),
                        FakeOrdersClient.CreateSampleSummary(Guid.Parse("cccccccc-cccc-4ccc-8ccc-cccccccccc11"),
                            "JAM-000126", OrderStatus.Cancelled, 32000,
                            cancellationReason: OrderCancellationReason.CustomerCancelled)
                    ],
                    page,
                    size,
                    3)),
                GetOrderAsyncHandler = (orderId, _) => Task.FromResult(new VersionedResource<OrderDetail>(
                    scenario switch
                    {
                        "OrdersDetailShipping" => FakeOrdersClient.CreateSampleShippingDetail(orderId),
                        "OrdersDetailDispatchForm" => FakeOrdersClient.CreateSampleShippingDetail(orderId) with { Shipment = null },
                        _ => FakeOrdersClient.CreateSamplePickupDetail(orderId)
                    },
                    "\"order-v6\""))
            };
            var ordersWorkspace = new OrdersWorkspaceViewModel(
                new OrdersService(ordersFake, new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng }));
            using var shell = new ShellViewModel(new AuthenticationService(authFake), null, ordersWorkspace);

            shell.Authentication.Email = "admin@example.com";
            shell.Authentication.Password = "Password123!";
            await shell.Authentication.SubmitCommand.ExecuteAsync();
            shell.SelectModuleCommand.Execute("Orders");
            await ordersWorkspace.OnActivatedAsync();

            if (scenario is "OrdersDetailPickup" or "OrdersDetailShipping" or "OrdersDetailDispatchForm" or "OrdersManufacturing")
            {
                await ordersWorkspace.OpenOrderDetailAsync(ordersWorkspace.List.Orders[0].Order);
                if (scenario == "OrdersManufacturing" && ordersWorkspace.ActiveView is OrderDetailViewModel detailVm
                    && detailVm.Order is not null && detailVm.Lines.Count > 0)
                {
                    await ordersWorkspace.OpenLineManufacturingAsync(detailVm.Order, detailVm.Lines[0].Line);
                }
            }

            var window = new MainWindow(shell);
            try
            {
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                Assert.NotNull(FindDescendant<AdminShellView>(content));
                Assert.NotNull(FindDescendant<OrdersWorkspaceView>(content));
                if (scenario == "OrdersList")
                {
                    Assert.NotNull(FindDescendant<OrdersListView>(content));
                }
                else if (scenario == "OrdersManufacturing")
                {
                    var manufacturingView = FindDescendant<OrderLineManufacturingView>(content);
                    Assert.NotNull(manufacturingView);
                    Assert.NotNull(FindDescendant<DataGrid>(manufacturingView, "ApplicationsGrid"));
                    Assert.Null(FindDescendant<DataGrid>(manufacturingView, "OriginalsGrid"));
                    Assert.NotNull(FindDescendant<DataGrid>(manufacturingView, "PreviewsGrid"));
                }
                else
                {
                    Assert.NotNull(FindDescendant<OrderDetailView>(content));
                }
                AssertNoTechnicalMetadata(content);
                Assert.Empty(listener.Errors);
                SaveScreenshot(content, $"{scenario}-{width}.png", width, height);
                if (scenario == "OrdersManufacturing")
                {
                    var scroll = FindDescendant<ScrollViewer>(content, "ManufacturingScroll");
                    Assert.NotNull(scroll);
                    scroll.ScrollToEnd();
                    content.UpdateLayout();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    content.UpdateLayout();
                    SaveScreenshot(content, $"{scenario}-{width}-bottom.png", width, height);
                }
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

    private static async Task RenderPrintsAsync(string scenario, int width, int height)
    {
        using var listener = new BindingErrors();
        var source = PresentationTraceSources.DataBindingSource;
        source.Listeners.Add(listener);
        source.Switch.Level = SourceLevels.Error;
        try
        {
            var auth = new AuthenticationService(new FakeAuthClient());
            await auth.LoginAsync("admin@example.com", "Password123!");
            var fake = new FakePersonalizationPrintsClient();
            var printsService = new PersonalizationPrintsService(fake);
            using var printsWorkspace = new PrintsWorkspaceViewModel(printsService);
            using var shell = new ShellViewModel(auth, printsWorkspace: printsWorkspace);

            shell.SelectModuleCommand.Execute("Prints");
            await printsWorkspace.OnActivatedAsync();
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (scenario == "PrintsCreatePanel")
            {
                printsWorkspace.OpenCreateCommand.Execute(null);
                await Dispatcher.Yield(DispatcherPriority.Background);
            }

            var window = new MainWindow(shell);
            try
            {
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                Assert.NotNull(FindDescendant<AdminShellView>(content));
                Assert.NotNull(FindDescendant<PrintsWorkspaceView>(content));
                AssertNoTechnicalMetadata(content);
                Assert.Empty(listener.Errors);
                SaveScreenshot(content, $"{scenario}-{width}.png", width, height);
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

    [Fact]
    public Task SecondaryWindowRendersWithSharedTheme() => wpf.RunAsync(() =>
    {
        var window = AdminDialog.CreateWindow("Vista previa", 460, 280);
        try
        {
            var card = new Border { Child = new TextBlock { Text = "Vista previa del archivo" } };
            card.SetResourceReference(FrameworkElement.StyleProperty, "CardBorder");
            window.Content = card;
            card.Measure(new Size(460, 280));
            card.Arrange(new Rect(0, 0, 460, 280));
            card.UpdateLayout();
            Assert.Equal("Roboto", window.FontFamily.FamilyNames.Values.First());
            AssertNoTechnicalMetadata(card);
            SaveScreenshot(card, "SecondaryWindow-460.png", 460, 280);
        }
        finally
        {
            window.Close();
        }
        return Task.CompletedTask;
    });

    private static void AssertNoTechnicalMetadata(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var current))
        {
            if (current is TextBlock { Visibility: Visibility.Visible } text)
            {
                foreach (var technical in new[] { "ETag", "If-Match", "ID:", "Id =", "Revisión vigente",
                    "Sesión en memoria", "inactividad", "idempotencia" })
                {
                    Assert.DoesNotContain(technical, text.Text, StringComparison.OrdinalIgnoreCase);
                }
            }
            if (current is DataGrid grid)
            {
                Assert.DoesNotContain(grid.Columns, column => column.Header?.ToString() is "ID" or "Ver." or "Archivo ID");
            }
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(current); index++)
            {
                queue.Enqueue(VisualTreeHelper.GetChild(current, index));
            }
        }
    }

    private static void SaveScreenshot(FrameworkElement content, string fileName, int width, int height)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        using var output = File.Create(Path.Combine(directory, fileName));
        encoder.Save(output);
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
