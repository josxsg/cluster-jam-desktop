using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClusterJAM.Desktop.App;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.App.Views.Personalization;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class TemplatesWorkspaceViewModelTests(WpfUiFixture wpf)
{
    [Fact]
    public Task ReadsFourFixedOptionsSwitchesBetweenThemAndDisplaysZonesAndSurchargesWithoutMutations() =>
        wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient();
        using var vm = Workspace(fake);
        Assert.False(vm.SearchCommand.CanExecute(null));
        await Ready(vm);
        Assert.True(vm.SearchCommand.CanExecute(null));

        await vm.SearchCommand.ExecuteAsync();

        Assert.Equal((FakeCatalogClient.ProductId, 1), Assert.Single(fake.OptionQueries));
        Assert.Empty(fake.Queries);
        Assert.Equal(0, fake.Reads);
        Assert.Equal(4, vm.Options.Count);
        Assert.Equal(["Plantilla 1", "Plantilla 2", "Plantilla 3", "Plantilla 4"],
            vm.Options.Select(item => item.DisplayName));
        Assert.Equal(FakePersonalizationTemplatesClient.TemplateId, vm.Options[0].TemplateId);
        Assert.Same(vm.Options[0], vm.SelectedOption);

        // Option 1: 4 front zones (3x 10x10=$10, 1x 30x30=$80) + 2 back zones (35x15=$25, 35x30=$80).
        Assert.Equal(4, vm.FrontZones.Count);
        Assert.Equal(2, vm.BackZones.Count);
        Assert.Equal(6, vm.Zones.Count);
        Assert.Contains("Plantilla 1", vm.DetailSummary);
        Assert.Contains(FakePersonalizationTemplatesClient.TemplateId.ToString("D"), vm.DetailSummary);
        Assert.DoesNotContain("Versión 11", vm.DetailSummary);
        Assert.Contains("$10.00 MXN", vm.Zones[0].SurchargeText);
        Assert.Contains("$80.00 MXN", vm.Zones[3].SurchargeText);
        Assert.Contains("$25.00 MXN", vm.Zones[4].SurchargeText);

        // Switch to Option 2: 2 front zones (30x15=$25, 30x30=$80) + 1 back zone (35x40=$100).
        vm.SelectedOption = vm.Options[1];
        Assert.Equal(2, vm.FrontZones.Count);
        Assert.Single(vm.BackZones);
        Assert.Equal(3, vm.Zones.Count);
        Assert.Contains("Plantilla 2", vm.DetailSummary);
        Assert.Contains("$100.00 MXN", vm.Zones[2].SurchargeText);
        Assert.Contains("Reducir el tamaño del estampado no reduce el recargo", vm.PricingNote);

        // No extra HTTP calls when switching among the already-loaded fixed options.
        Assert.Single(fake.OptionQueries);
        Assert.Empty(fake.Queries);
        Assert.Equal(0, fake.Reads);
    });

    [Fact]
    public Task MoreProductsPreserveFiltersAndReloadCatalogResetsOptions() => wpf.RunAsync(async () =>
    {
        var cursor = Guid.NewGuid();
        var second = new CatalogProduct(Guid.NewGuid(), 1, "Sudadera", null, CatalogStatus.Retired);
        var first = new CatalogProduct(FakeCatalogClient.ProductId, 1, "Playera", null, CatalogStatus.Published);
        var catalog = new FakeCatalogClient
        {
            ListProductsHandler = (_, after) => after is null
                ? new PagedResult<CatalogProduct>([first], cursor)
                : new PagedResult<CatalogProduct>([first, second], null)
        };
        using var vm = Workspace(catalog: catalog);
        await Ready(vm);
        await vm.MoreProductsCommand.ExecuteAsync();
        Assert.Equal(2, vm.Products.Count);
        Assert.Same(first, vm.SelectedProduct);
        Assert.False(vm.MoreProductsCommand.CanExecute(null));

        await vm.SearchCommand.ExecuteAsync();
        Assert.Equal(4, vm.Options.Count);

        vm.SelectedSize = vm.Sizes[1];
        Assert.Empty(vm.Options);
        Assert.Null(vm.SelectedOption);
        Assert.Empty(vm.Zones);
        Assert.Contains("No hay opciones", vm.EmptyMessage);

        await vm.ReloadCatalogCommand.ExecuteAsync();
        Assert.Null(vm.SelectedProduct);
        Assert.Null(vm.SelectedSize);
        Assert.Single(vm.Products);
        Assert.False(vm.SearchCommand.CanExecute(null));
    });

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(422)]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(0)]
    public Task OptionLookupFailuresSurfaceSafeMessagesAndRecoverOnRetry(int status) => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            OptionsHandler = (_, _, _) => throw new ApiException("FAILURE", status)
        };
        using var vm = Workspace(fake);
        await Ready(vm);
        await vm.SearchCommand.ExecuteAsync();
        Assert.NotEmpty(vm.ErrorMessage);
        Assert.Empty(vm.Options);
        Assert.Null(vm.SelectedOption);
        Assert.False(vm.IsBusy);

        fake.OptionsHandler = null;
        await vm.SearchCommand.ExecuteAsync();
        Assert.Empty(vm.ErrorMessage);
        Assert.Equal(4, vm.Options.Count);
        Assert.NotNull(vm.SelectedOption);
    });

    [Theory]
    [InlineData("catalog")]
    [InlineData("options")]
    public Task LogoutInvalidatesLateResponsesEvenIfProviderIgnoresCancellation(string operation) =>
        wpf.RunAsync(async () =>
        {
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var catalog = new FakeCatalogClient();
            var fake = new FakePersonalizationTemplatesClient();
            using var vm = Workspace(fake, catalog);
            Task pending;
            if (operation == "catalog")
            {
                catalog.BeforeReferences = () => release.Task;
                pending = vm.OnActivatedAsync();
            }
            else
            {
                await Ready(vm);
                fake.OptionsHandler = async (productId, sizeId, _) =>
                {
                    await release.Task;
                    return FakePersonalizationTemplatesClient.SampleFixedOptions(productId, sizeId);
                };
                pending = vm.SearchCommand.ExecuteAsync();
            }
            Assert.True(vm.IsBusy);
            vm.OnSessionEnded();
            release.SetResult();
            await pending;
            Assert.Empty(vm.Products);
            Assert.Empty(vm.Sizes);
            Assert.Empty(vm.Options);
            Assert.Empty(vm.Zones);
            Assert.Empty(vm.FrontZones);
            Assert.Empty(vm.BackZones);
            Assert.Null(vm.SelectedProduct);
            Assert.Null(vm.SelectedSize);
            Assert.Null(vm.SelectedOption);
            Assert.Empty(vm.ErrorMessage);
            Assert.Empty(vm.SuccessMessage);
            Assert.False(vm.IsBusy);
            Assert.False(vm.SearchCommand.CanExecute(null));
            if (operation == "catalog")
            {
                catalog.BeforeReferences = null;
            }
            else
            {
                fake.OptionsHandler = null;
            }
            await Ready(vm);
            Assert.NotEmpty(vm.Products);
        });

    [Fact]
    public Task ChangingProductOrSizeCancelsInFlightOptionsAndIgnoresLateResponse() => wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource<IReadOnlyList<TemplateVersion>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakePersonalizationTemplatesClient { OptionsHandler = (_, _, _) => release.Task };
        using var vm = Workspace(fake);
        await Ready(vm);
        var pending = vm.SearchCommand.ExecuteAsync();
        Assert.True(vm.IsBusy);

        // User changes size before the first response arrives.
        vm.SelectedSize = vm.Sizes[1];
        Assert.False(vm.IsBusy);
        release.SetResult(FakePersonalizationTemplatesClient.SampleFixedOptions(FakeCatalogClient.ProductId, 1));
        await pending;

        Assert.Empty(vm.Options);
        Assert.Null(vm.SelectedOption);
        Assert.Empty(vm.Zones);

        // Foreign product/size response is rejected cleanly and internal IO errors do not leak.
        fake.OptionsHandler = (_, _, _) => Task.FromResult(
            FakePersonalizationTemplatesClient.SampleFixedOptions(Guid.NewGuid(), 2));
        await vm.SearchCommand.ExecuteAsync();
        Assert.Empty(vm.Options);
        Assert.NotEmpty(vm.ErrorMessage);

        fake.OptionsHandler = (_, _, _) => throw new IOException("private-db-connection");
        await vm.SearchCommand.ExecuteAsync();
        Assert.DoesNotContain("private", vm.ErrorMessage);
        Assert.False(vm.IsBusy);

        vm.Dispose();
        vm.Dispose();
        await vm.OnActivatedAsync();
        Assert.Empty(vm.Products);
    });

    [Theory]
    [InlineData(1180, 780)]
    [InlineData(820, 620)]
    public Task ReadOnlyFixedTemplatesModuleRendersDiagramsWithoutBindingErrorsAndClearsOnLogout(int width, int height) =>
        wpf.RunAsync(async () =>
        {
            using var listener = new BindingListener();
            var source = PresentationTraceSources.DataBindingSource;
            var previous = source.Switch.Level;
            source.Switch.Level = SourceLevels.Error;
            source.Listeners.Add(listener);
            var auth = new AuthenticationService(new FakeAuthClient());
            await auth.LoginAsync("admin@example.com", "Password123!");
            using var vm = Workspace();
            using var shell = new ShellViewModel(auth, templatesWorkspace: vm);
            var window = new MainWindow(shell);
            try
            {
                Assert.True(shell.HasTemplatesModule);
                Assert.Equal("", shell.TemplatesNavTag);
                shell.SelectModuleCommand.Execute("Templates");
                await Ready(vm);
                await vm.SearchCommand.ExecuteAsync();
                Assert.Equal("Active", shell.TemplatesNavTag);
                Assert.Equal("Plantillas y zonas", shell.ActiveSectionTitle);

                window.Width = width;
                window.Height = height;
                var content = (FrameworkElement)window.Content;
                content.Measure(new Size(width, height));
                content.Arrange(new Rect(0, 0, width, height));
                content.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Background);

                var view = Find<TemplatesWorkspaceView>(content);
                Assert.NotNull(view);
                var selector = (ComboBox)view.FindName("ProductSelector");
                Assert.True(selector.Focusable);
                Assert.True(KeyboardNavigation.GetIsTabStop(selector));
                Assert.NotNull(view.FindName("FrontDiagram") as TemplateFaceDiagram);
                Assert.NotNull(view.FindName("BackDiagram") as TemplateFaceDiagram);
                Assert.NotNull(view.FindName("ZonesGrid") as DataGrid);

                // Verify no retired create/activate buttons exist in the visual tree.
                var buttons = FindAll<Button>(view).Select(b => b.Content?.ToString() ?? "").ToArray();
                Assert.DoesNotContain(buttons, text => text.Contains("Nueva versión", StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(buttons, text => text.Contains("Activar", StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(buttons, text => text.Contains("Desactivar", StringComparison.OrdinalIgnoreCase));

                Assert.Empty(listener.Errors);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(content);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory("artifacts/screenshots");
                using (var output = File.Create($"artifacts/screenshots/Templates-{width}.png"))
                {
                    encoder.Save(output);
                }

                await shell.LogoutCommand.ExecuteAsync();
                Assert.Empty(vm.Products);
                Assert.Empty(vm.Options);
                Assert.Null(vm.SelectedOption);
                Assert.Empty(vm.Zones);
                Assert.True(shell.ShowAuthentication);
            }
            finally
            {
                window.Close();
                source.Listeners.Remove(listener);
                source.Switch.Level = previous;
            }
        });

    private static TemplatesWorkspaceViewModel Workspace(FakePersonalizationTemplatesClient? fake = null,
        FakeCatalogClient? catalog = null) => new(new PersonalizationTemplatesService(fake ?? new()),
            new CatalogService(catalog ?? new(), new FakeMediaDownloader()));

    private static async Task Ready(TemplatesWorkspaceViewModel vm)
    {
        await vm.OnActivatedAsync();
        vm.SelectedProduct = vm.Products[0];
        vm.SelectedSize = vm.Sizes[0];
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T found)
        {
            return found;
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(parent, i)) is { } child)
            {
                return child;
            }
        }
        return null;
    }

    private static List<T> FindAll<T>(DependencyObject parent) where T : DependencyObject
    {
        var results = new List<T>();
        if (parent is T match)
        {
            results.Add(match);
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            results.AddRange(FindAll<T>(VisualTreeHelper.GetChild(parent, i)));
        }
        return results;
    }

    private sealed class BindingListener : TraceListener
    {
        public List<string> Errors { get; } = [];
        public override void Write(string? message)
        {
            if (message is not null)
            {
                Errors.Add(message);
            }
        }
        public override void WriteLine(string? message) => Write(message);
    }
}
