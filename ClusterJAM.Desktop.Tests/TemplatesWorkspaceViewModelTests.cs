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
    public Task BrowsesScopedPagesReadsGeometryAndConfirmsBothActivationStates() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            ListHandler = (_, _, cursor, _) => Task.FromResult(new CursorPage<TemplateHeader>(
                [FakePersonalizationTemplatesClient.Sample(number: cursor is null ? 2 : 1).Header],
                cursor is null ? "next" : null))
        };
        using var vm = Workspace(fake);
        Assert.False(vm.SearchCommand.CanExecute(null));
        await Ready(vm);
        Assert.False(vm.PreviousPageCommand.CanExecute(null));
        await vm.SearchCommand.ExecuteAsync();
        Assert.Equal(2, Assert.Single(vm.Templates).Number);
        await vm.NextPageCommand.ExecuteAsync();
        Assert.Equal("next", fake.Queries[^1].Cursor);
        Assert.Contains("Página 2", vm.PageLabel);
        Assert.False(vm.NextPageCommand.CanExecute(null));
        await vm.PreviousPageCommand.ExecuteAsync();
        Assert.Null(fake.Queries[^1].Cursor);
        vm.SelectedTemplate = vm.Templates[0];
        await vm.ReadDetailCommand.ExecuteAsync();
        Assert.Equal(2, vm.Zones.Count);
        Assert.Equal("Frente", vm.Zones[0].SideLabel);
        Assert.Equal("Espalda", vm.Zones[1].SideLabel);
        Assert.Contains("1.125", vm.Zones[0].Geometry);
        Assert.Contains("Pequeño", vm.Zones[0].AllowedSizes);
        Assert.Contains("Mediano", vm.Zones[0].AllowedSizes);
        Assert.Contains("Grande", vm.Zones[0].AllowedSizes);
        Assert.Contains("300.125", vm.DetailSummary);
        Assert.Equal("Activar versión", vm.ActivationLabel);
        await vm.ToggleActiveCommand.ExecuteAsync();
        Assert.True(vm.Detail!.Header.Active);
        Assert.True(vm.SelectedTemplate!.Active);
        Assert.Equal("Desactivar versión", vm.ActivationLabel);
        Assert.Contains("activa", vm.SuccessMessage);
        await vm.ToggleActiveCommand.ExecuteAsync();
        Assert.False(vm.Detail!.Header.Active);
        Assert.Equal(2, fake.Writes);
        Assert.Contains("inactiva", vm.SuccessMessage);
        Assert.Equal((FakeCatalogClient.ProductId, 1, 20, (string?)null), fake.Queries[0]);
    });

    [Fact]
    public Task MoreProductsPreserveFiltersAndReloadCatalogResetsTheSeries() => wpf.RunAsync(async () =>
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
        vm.SelectedSize = vm.Sizes[1];
        Assert.Empty(vm.Templates);
        Assert.Null(vm.Detail);
        Assert.Contains("No hay versiones", vm.EmptyMessage);
        await vm.ReloadCatalogCommand.ExecuteAsync();
        Assert.Null(vm.SelectedProduct);
        Assert.Null(vm.SelectedSize);
        Assert.Single(vm.Products);
        Assert.False(vm.SearchCommand.CanExecute(null));
    });

    [Fact]
    public Task EmptySeriesAndCatalogFailuresHaveRecoverableStates() => wpf.RunAsync(async () =>
    {
        var catalog = new FakeCatalogClient { Failure = new ApiException("CONNECTION_FAILED", 0) };
        var fake = new FakePersonalizationTemplatesClient
        {
            ListHandler = (_, _, _, _) => Task.FromResult(new CursorPage<TemplateHeader>([], null))
        };
        using var vm = Workspace(fake, catalog);
        await vm.OnActivatedAsync();
        Assert.NotEmpty(vm.ErrorMessage);
        Assert.Empty(vm.Products);
        Assert.False(vm.IsBusy);
        catalog.Failure = null;
        await Ready(vm);
        await vm.OnActivatedAsync();
        Assert.Equal(2, catalog.ReferencesCallCount);
        await vm.SearchCommand.ExecuteAsync();
        Assert.Empty(vm.Templates);
        Assert.Contains("No hay versiones", vm.SuccessMessage);
        Assert.False(vm.ReadDetailCommand.CanExecute(null));
    });

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(422)]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(0)]
    public Task FailedActivationRequiresReadingServerStateBeforeAnotherWrite(int status) => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            ActivationHandler = (_, _, _) => throw new ApiException("FAILURE", status)
        };
        using var vm = Workspace(fake);
        await Ready(vm);
        await Read(vm);
        await vm.ToggleActiveCommand.ExecuteAsync();
        Assert.NotEmpty(vm.ErrorMessage);
        Assert.Contains("No se confirmó", vm.ErrorMessage);
        Assert.False(vm.ToggleActiveCommand.CanExecute(null));
        await vm.ToggleActiveCommand.ExecuteAsync();
        Assert.Equal(1, fake.Writes);
        await vm.ReadDetailCommand.ExecuteAsync();
        Assert.True(vm.ToggleActiveCommand.CanExecute(null));
        Assert.Empty(vm.ErrorMessage);
    });

    [Theory]
    [InlineData("catalog")]
    [InlineData("list")]
    [InlineData("detail")]
    [InlineData("activation")]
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
                if (operation == "list")
                {
                    fake.ListHandler = async (_, _, _, _) =>
                    {
                        await release.Task;
                        return new CursorPage<TemplateHeader>(
                            [FakePersonalizationTemplatesClient.Sample().Header], null);
                    };
                    pending = vm.SearchCommand.ExecuteAsync();
                }
                else
                {
                    await Read(vm);
                    if (operation == "detail")
                    {
                        fake.ReadHandler = async (_, _) =>
                        {
                            await release.Task;
                            return FakePersonalizationTemplatesClient.Sample();
                        };
                        pending = vm.ReadDetailCommand.ExecuteAsync();
                    }
                    else
                    {
                        fake.ActivationHandler = async (_, _, _) =>
                        {
                            await release.Task;
                            return FakePersonalizationTemplatesClient.Sample(active: true);
                        };
                        pending = vm.ToggleActiveCommand.ExecuteAsync();
                    }
                }
            }
            Assert.True(vm.IsBusy);
            vm.OnSessionEnded();
            release.SetResult();
            await pending;
            Assert.Empty(vm.Products);
            Assert.Empty(vm.Sizes);
            Assert.Empty(vm.Templates);
            Assert.Empty(vm.Zones);
            Assert.Null(vm.SelectedProduct);
            Assert.Null(vm.SelectedSize);
            Assert.Null(vm.SelectedTemplate);
            Assert.Null(vm.Detail);
            Assert.Empty(vm.ErrorMessage);
            Assert.Empty(vm.SuccessMessage);
            Assert.False(vm.IsBusy);
            Assert.False(vm.SearchCommand.CanExecute(null));
            if (operation == "catalog")
            {
                catalog.BeforeReferences = null;
            }
            await Ready(vm);
            Assert.NotEmpty(vm.Products);
        });

    [Fact]
    public Task ChangingSeriesOrVersionCannotDisplayAnOlderDetail() => wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource<TemplateVersion>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakePersonalizationTemplatesClient { ReadHandler = (_, _) => release.Task };
        using var vm = Workspace(fake);
        await Ready(vm);
        await vm.SearchCommand.ExecuteAsync();
        vm.SelectedTemplate = vm.Templates[0];
        var pending = vm.ReadDetailCommand.ExecuteAsync();
        vm.SelectedTemplate = FakePersonalizationTemplatesClient.Sample(
            FakePersonalizationTemplatesClient.OtherId).Header;
        release.SetResult(FakePersonalizationTemplatesClient.Sample());
        await pending;
        Assert.Null(vm.Detail);
        Assert.Empty(vm.Zones);
        vm.SelectedProduct = null;
        Assert.Empty(vm.Templates);
        Assert.False(vm.SearchCommand.CanExecute(null));
    });

    [Fact]
    public Task ForeignSeriesDetailIsRejectedAndUnexpectedErrorsDoNotLeakMessages() => wpf.RunAsync(async () =>
    {
        var sample = FakePersonalizationTemplatesClient.Sample();
        var fake = new FakePersonalizationTemplatesClient
        {
            ReadHandler = (_, _) => Task.FromResult(sample with
            {
                Header = sample.Header with
                {
                    ProductId = Guid.NewGuid()
                }
            })
        };
        using var vm = Workspace(fake);
        await Ready(vm);
        await Read(vm);
        Assert.Null(vm.Detail);
        Assert.NotEmpty(vm.ErrorMessage);
        fake.ReadHandler = (_, _) => throw new IOException("private-connection-detail");
        await vm.ReadDetailCommand.ExecuteAsync();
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
    public Task ModuleRendersSupportsKeyboardAndClearsStateOnShellLogout(int width, int height) =>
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
                await Read(vm);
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
                await vm.ToggleActiveCommand.ExecuteAsync();
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert.True(vm.Detail!.Header.Active);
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
                Assert.Empty(vm.Templates);
                Assert.Null(vm.Detail);
                Assert.True(shell.ShowAuthentication);
            }
            finally
            {
                window.Close();
                source.Listeners.Remove(listener);
                source.Switch.Level = previous;
            }
        });

    [Theory]
    [InlineData("draft", 1180, 780)]
    [InlineData("draft", 820, 620)]
    [InlineData("conflict", 1180, 780)]
    [InlineData("conflict", 820, 620)]
    [InlineData("uncertain", 820, 620)]
    [InlineData("saved", 820, 620)]
    public Task TemplateEditorRendersWithoutBindingErrorsAcrossDraftAndSubmissionStates(
        string scenario, int width, int height) => wpf.RunAsync(async () =>
    {
        using var listener = new BindingListener();
        var source = PresentationTraceSources.DataBindingSource;
        var previous = source.Switch.Level;
        source.Switch.Level = SourceLevels.Error;
        source.Listeners.Add(listener);
        var fake = new FakePersonalizationTemplatesClient();
        if (scenario is "conflict" or "uncertain")
        {
            fake.CreateHandler = (_, _) => throw new ApiException("FAILURE", scenario == "conflict" ? 409 : 503);
        }
        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        using var vm = Workspace(fake);
        using var shell = new ShellViewModel(auth, templatesWorkspace: vm);
        var window = new MainWindow(shell);
        try
        {
            shell.SelectModuleCommand.Execute("Templates");
            await Ready(vm);
            await Read(vm);
            await vm.OpenEditorCommand.ExecuteAsync();
            if (scenario != "draft")
            {
                await vm.Editor!.SaveCommand.ExecuteAsync();
            }
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, height));
            content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Background);
            var editorView = Find<TemplateEditorView>(content);
            Assert.NotNull(editorView);
            Assert.Same(vm.Editor, editorView.DataContext);
            var zones = (ListBox)editorView.FindName("ZoneSelector");
            Assert.True(zones.Focusable);
            Assert.True(KeyboardNavigation.GetIsTabStop(zones));
            var scroll = Find<ScrollViewer>(content)!;
            scroll.ScrollToEnd();
            content.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.Empty(listener.Errors);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("artifacts/screenshots");
            using (var output = File.Create($"artifacts/screenshots/TemplateEditor-{scenario}-{width}.png"))
            {
                encoder.Save(output);
            }
            var editor = vm.Editor!;
            await shell.LogoutCommand.ExecuteAsync();
            Assert.Null(vm.Editor);
            Assert.Empty(editor.Zones);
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

    private static async Task Read(TemplatesWorkspaceViewModel vm)
    {
        await vm.SearchCommand.ExecuteAsync();
        vm.SelectedTemplate = vm.Templates[0];
        await vm.ReadDetailCommand.ExecuteAsync();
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
