using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ClusterJAM.Desktop.App.Converters;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class SonarDebtRegressionTests(WpfUiFixture wpf)
{
    [Theory]
    [InlineData(false, "logout")]
    [InlineData(true, "logout")]
    [InlineData(false, "back")]
    [InlineData(true, "back")]
    [InlineData(false, "dispose")]
    [InlineData(true, "dispose")]
    [InlineData(false, "newer")]
    [InlineData(true, "newer")]
    public Task WaitingForCancellationCannotRestoreObsoleteNavigation(bool references, string next) =>
        wpf.RunAsync(async () =>
    {
        var readRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var callbackStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var callbackRelease = new ManualResetEventSlim();
        CancellationTokenRegistration registration = default;
        CancellationToken originalToken = default;
        var firstRead = true;
        var fake = new FakeCatalogClient
        {
            BeforeReferences = () => readRelease.Task,
            ReferencesStarted = token =>
            {
                if (!firstRead)
                {
                    return;
                }
                firstRead = false;
                originalToken = token;
                registration = token.Register(() =>
                {
                    callbackStarted.TrySetResult();
                    if (!callbackRelease.Wait(TimeSpan.FromSeconds(10)))
                    {
                        throw new TimeoutException("Cancellation test callback was not released.");
                    }
                });
            }
        };
        using var catalog = new CatalogWorkspaceViewModel(new CatalogService(fake, new FakeMediaDownloader()));
        var original = catalog.OpenCreateProductAsync();
        var replacement = references ? catalog.OpenReferencesAsync() : catalog.OpenProductDetailAsync(
            new CatalogProduct(FakeCatalogClient.ProductId, 1, "Playera", null, CatalogStatus.Draft));
        Task latest = Task.CompletedTask;
        try
        {
            await callbackStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(originalToken.IsCancellationRequested);
            Assert.False(replacement.IsCompleted);
            switch (next)
            {
                case "logout":
                    catalog.OnSessionEnded();
                    break;
                case "back":
                    catalog.ReturnToList();
                    break;
                case "dispose":
                    catalog.Dispose();
                    break;
                case "newer":
                    latest = catalog.OpenCreateProductAsync();
                    break;
            }
            callbackRelease.Set();
            readRelease.TrySetResult();
            await Task.WhenAll(original, replacement, latest);
            if (next == "newer")
            {
                Assert.IsType<ProductEditorViewModel>(catalog.ActiveView);
            }
            else
            {
                Assert.Same(catalog.Products, catalog.ActiveView);
            }
        }
        finally
        {
            callbackRelease.Set();
            readRelease.TrySetResult();
            await Task.WhenAll(original, replacement, latest);
            registration.Dispose();
        }
    });

    [Theory]
    [InlineData("DRAFT", "#F1E7D8", "#92400E")]
    [InlineData("PUBLISHED", "#C3E8CF", "#1C725A")]
    [InlineData("RETIRED", "#EEE7E3", "#605B55")]
    [InlineData("unknown", "#F5ECE7", "#211F1D")]
    public Task CatalogPaletteKeepsFrozenColorsAndOneWayBindings(string state, string background, string foreground) =>
        wpf.RunAsync(() =>
    {
        VerifyBrush(new CatalogStatusToBackgroundConverter(), state.ToLowerInvariant(), background);
        VerifyBrush(new CatalogStatusToForegroundConverter(), state, foreground);
        VerifyBrush(new CatalogStatusToBackgroundConverter(), " DRAFT ", "#F5ECE7");
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("PENDIENTE_PAGO", "#F1E7D8", "#785D33")]
    [InlineData("CONFIRMADO", "#EAF3FE", "#1D4E89")]
    [InlineData("PRODUCCION", "#ECE8E3", "#605B55")]
    [InlineData("LISTO", "#EAF6F0", "#1C725A")]
    [InlineData("ENTREGADO", "#C3E8CF", "#1C725A")]
    [InlineData("CANCELADO", "#FCECEF", "#B42336")]
    [InlineData("unknown", "#F5ECE7", "#211F1D")]
    public Task OrderPaletteKeepsAllStatesAndWhitespaceHandling(string state, string background, string foreground) =>
        wpf.RunAsync(() =>
    {
        VerifyBrush(new OrderStatusToBackgroundConverter(), $" {state.ToLowerInvariant()} ", background);
        VerifyBrush(new OrderStatusToForegroundConverter(), state, foreground);
        return Task.CompletedTask;
    });

    [Fact]
    public void UnmappedValidationDetailsNeverLeakServerText()
    {
        Assert.Equal("Valor no válido.", CatalogErrorMessages.FormatFieldError("unknown", "private database detail"));
        Assert.Equal("Valor no válido.", CatalogErrorMessages.FormatFieldError("unknown", ""));
    }

    [Fact]
    public void ProductAndVariantEditorsAllowAnEmptyReferenceCatalog()
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var empty = new CatalogReferences([], [], []);
        using var product = new ProductEditorViewModel(service, empty);
        using var variant = new VariantEditorViewModel(service, FakeCatalogClient.ProductId, empty);
        Assert.Null(product.SelectedType);
        Assert.Null(variant.SelectedSize);
        Assert.Null(variant.SelectedColor);
    }

    private static void VerifyBrush(IValueConverter converter, string state, string expected)
    {
        var value = converter.Convert(state, typeof(Brush), null, CultureInfo.InvariantCulture);
        var brush = Assert.IsType<SolidColorBrush>(value);
        Assert.True(brush.IsFrozen);
        Assert.Equal((Color)ColorConverter.ConvertFromString(expected), brush.Color);
        Assert.Same(Binding.DoNothing,
            converter.ConvertBack(value, typeof(string), null, CultureInfo.InvariantCulture));
    }
}
