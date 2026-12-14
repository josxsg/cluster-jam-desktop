using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ClusterJAM.Desktop.App.Views.Catalog;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class VariantSkuSuggestionTests
{
    private static readonly Guid ProductId = Guid.Parse("6b8505df-2ca7-4b62-9c31-86d730453a12");
    private static readonly CatalogReferences References = new(
        [new CatalogTypeRef(1, "Manga corta")],
        [new CatalogSizeRef(1, "S", 1), new CatalogSizeRef(2, "XL", 2)],
        [new CatalogColorRef(1, "Blanco", "#FFFFFF"), new CatalogColorRef(2, "Rojo", "#FF0000")]);

    [Theory]
    [InlineData("Camisa Básica", "Blanco", "S", "CB-BLA-S-A12")]
    [InlineData("Sudadera", "Blanco", "XL", "SUD-BLA-XL-A12")]
    [InlineData("  cámisa\t BÁSICA  \n", "  rÓjo  ", " x l ", "CB-ROJ-XL-A12")]
    [InlineData("Camisa Ba\u0301sica", "Azul marino", "M", "CB-AZU-M-A12")]
    [InlineData("Té", "Oro", "XS", "TE-ORO-XS-A12")]
    [InlineData("C", "X", "2XL", "C-X-2XL-A12")]
    [InlineData("Camisa de algodón", "Café", "Única", "CDA-CAF-UNICA-A12")]
    [InlineData("Playera (edición) especial!", "Verde/olivo", "M", "PEE-VER-M-A12")]
    [InlineData("   ", "Blanco", "S", "")]
    [InlineData("Camisa", "---", "S", "")]
    [InlineData("Camisa", "Blanco", " ", "")]
    public void SuggestionNormalizesProductColorAndSize(string product, string color, string size, string expected)
    {
        var references = References with
        {
            Colors = [new CatalogColorRef(1, color, "#FFFFFF")],
            Sizes = [new CatalogSizeRef(1, size, 1)]
        };
        using var editor = CreateEditor(product, references);

        Assert.Equal(expected, editor.Sku);
        if (expected.Length > 0)
        {
            Assert.Equal(expected, CatalogValidation.VariantSku(editor.Sku));
        }
    }

    [Fact]
    public void SuggestionTracksSelectionsAndRecoversWhenMissingSelectionsAreRestored()
    {
        using var editor = CreateEditor();
        Assert.Equal("CB-BLA-S-A12", editor.Sku);

        editor.SelectedColor = References.Colors[1];
        Assert.Equal("CB-ROJ-S-A12", editor.Sku);
        editor.SelectedSize = References.Sizes[1];
        Assert.Equal("CB-ROJ-XL-A12", editor.Sku);

        editor.SelectedColor = null;
        Assert.Empty(editor.Sku);
        editor.SelectedColor = References.Colors[0];
        Assert.Equal("CB-BLA-XL-A12", editor.Sku);
        editor.SelectedSize = null;
        Assert.Empty(editor.Sku);
        editor.SelectedSize = References.Sizes[0];
        Assert.Equal("CB-BLA-S-A12", editor.Sku);
    }

    [Theory]
    [InlineData("MI-SKU-01")]
    [InlineData("")]
    public void ManualChangesRemainUntouchedAcrossSelectionChanges(string manual)
    {
        using var editor = CreateEditor();
        editor.Sku = manual;

        editor.SelectedColor = References.Colors[1];
        editor.SelectedSize = References.Sizes[1];
        editor.SelectedColor = null;
        editor.SelectedColor = References.Colors[0];

        Assert.Equal(manual, editor.Sku);
    }

    [Fact]
    public void UnchangedBindingValueDoesNotDisableSuggestions()
    {
        using var editor = CreateEditor();
        editor.Sku = editor.Sku;
        editor.SelectedColor = References.Colors[1];

        Assert.Equal("CB-ROJ-S-A12", editor.Sku);
    }

    [Fact]
    public void OversizedSizeCodeDoesNotProduceAnUnsubmittableSuggestion()
    {
        using var editor = CreateEditor(references: References with
        {
            Sizes = [new CatalogSizeRef(1, new string('X', 60), 1)]
        });
        Assert.Empty(editor.Sku);

        editor.SelectedSize = References.Sizes[0];
        Assert.Equal("CB-BLA-S-A12", editor.Sku);
    }

    [Fact]
    public void DisposedDraftIgnoresLateSelectionChanges()
    {
        using var editor = CreateEditor();
        editor.Dispose();
        editor.SelectedColor = References.Colors[1];
        editor.SelectedSize = References.Sizes[1];

        Assert.Equal("CB-BLA-S-A12", editor.Sku);
    }

    [Fact]
    public void MissingReferencesDoNotSuggestIncompleteSkuAndLongNamesUseTwentyInitials()
    {
        using var noColors = CreateEditor(references: References with
        {
            Colors = []
        });
        using var noSizes = CreateEditor(references: References with
        {
            Sizes = []
        });
        Assert.Empty(noColors.Sku);
        Assert.Empty(noSizes.Sku);

        using var longName = CreateEditor(string.Join(' ', Enumerable.Repeat("Camisa", 50)));
        Assert.Equal($"{new string('C', 20)}-BLA-S-A12", longName.Sku);
        Assert.Equal(longName.Sku, CatalogValidation.VariantSku(longName.Sku));
    }

    [Fact]
    public async Task ParentProductUpdatesRefreshOnlyUntouchedDraftsAndNewDraftsResetManualOverride()
    {
        var service = new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader());
        var product = new CatalogProduct(ProductId, 1, "Camisa Básica", null, CatalogStatus.Draft);
        using var detail = new ProductDetailViewModel(service, References, product, "\"p-1\"");
        detail.Variants.OpenCreateEditor();
        var editor = Assert.IsType<VariantEditorViewModel>(detail.Variants.ActiveEditor);
        Assert.Equal("CB-BLA-S-A12", editor.Sku);

        detail.Editor.Name = "Sudadera";
        await detail.Editor.SaveCommand.ExecuteAsync();
        Assert.Empty(detail.Editor.ErrorMessage);
        Assert.Equal("SUD-BLA-S-A12", editor.Sku);

        editor.Sku = "MI-SKU";
        detail.Editor.Name = "Camisa Deportiva";
        await detail.Editor.SaveCommand.ExecuteAsync();
        Assert.Empty(detail.Editor.ErrorMessage);
        Assert.Equal("MI-SKU", editor.Sku);

        detail.Variants.OpenCreateEditor();
        var next = Assert.IsType<VariantEditorViewModel>(detail.Variants.ActiveEditor);
        Assert.Equal("CD-BLA-S-A12", next.Sku);
    }

    [Theory]
    [InlineData(false, "CB-ROJ-XL-A12")]
    [InlineData(true, "PERSONALIZADO-01")]
    public async Task SavingUsesSuggestedOrManuallyEditedSku(bool manual, string expected)
    {
        CreateVariantInput? submitted = null;
        var fake = new FakeCatalogClient
        {
            CreateVariantHandler = (productId, input) =>
            {
                Assert.Equal(ProductId, productId);
                submitted = input;
                return new VersionedResource<CatalogVariant>(new CatalogVariant(FakeCatalogClient.VariantId,
                    productId, input.SizeId, input.ColorId, input.Sku, input.BasePriceCents, "MXN", CatalogStatus.Draft),
                    "\"v-1\"");
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var variants = new ProductVariantsViewModel(service, ProductId, References, "Camisa Básica");
        variants.OpenCreateEditor();
        var editor = Assert.IsType<VariantEditorViewModel>(variants.ActiveEditor);
        if (manual)
        {
            editor.Sku = expected;
        }
        editor.SelectedColor = References.Colors[1];
        editor.SelectedSize = References.Sizes[1];
        editor.PriceText = "199.00";
        await editor.SaveCommand.ExecuteAsync();

        Assert.NotNull(submitted);
        Assert.Equal(expected, submitted.Sku);
        Assert.Equal(2, submitted.ColorId);
        Assert.Equal(2, submitted.SizeId);
        var savedEditor = Assert.IsType<VariantEditorViewModel>(variants.ActiveEditor);
        Assert.True(savedEditor.IsEditMode);
        Assert.Equal(expected, savedEditor.Sku);
    }

    [Fact]
    public void ExistingVariantKeepsStoredSku()
    {
        var variant = new CatalogVariant(FakeCatalogClient.VariantId, ProductId, 1, 1, "EXISTENTE-01",
            19900, "MXN", CatalogStatus.Draft);
        using var editor = new VariantEditorViewModel(new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader()),
            ProductId, References, variant, "\"v-1\"", "Camisa Básica");

        editor.SelectedColor = References.Colors[1];
        editor.SelectedSize = References.Sizes[1];
        Assert.Equal("EXISTENTE-01", editor.Sku);
    }

    private static VariantEditorViewModel CreateEditor(string product = "Camisa Básica", CatalogReferences? references = null) =>
        new(new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader()), ProductId,
            references ?? References, productName: product);
}

[Collection("WpfUi")]
public sealed class VariantSkuInputTests(WpfUiFixture wpf)
{
    [Fact]
    public Task SkuTextBindingTracksSelectionsUntilTheFieldIsEdited() => wpf.RunAsync(async () =>
    {
        var service = new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader());
        var references = await service.GetReferencesAsync();
        using var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, references, "Camisa Básica");
        variants.OpenCreateEditor();
        var editor = Assert.IsType<VariantEditorViewModel>(variants.ActiveEditor);
        var view = new ProductVariantsView { DataContext = variants };
        view.Measure(new Size(1000, 740));
        view.Arrange(new Rect(0, 0, 1000, 740));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Background);
        var sku = Assert.IsType<TextBox>(view.FindName("VariantSkuInput"));
        var color = Assert.IsType<ComboBox>(view.FindName("VariantColorCombo"));
        var size = Assert.IsType<ComboBox>(view.FindName("VariantSizeCombo"));
        Assert.Equal("CB-BLA-S-111", sku.Text);

        color.SetCurrentValue(ComboBox.SelectedItemProperty, references.Colors.Single(item => item.Name == "Negro"));
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Equal("CB-NEG-S-111", sku.Text);

        sku.SetCurrentValue(TextBox.TextProperty, "MANUAL-01");
        sku.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        size.SetCurrentValue(ComboBox.SelectedItemProperty, references.Sizes.Single(item => item.Code == "M"));
        color.SetCurrentValue(ComboBox.SelectedItemProperty, references.Colors.Single(item => item.Name == "Blanco"));
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Equal("MANUAL-01", editor.Sku);
        Assert.Equal("MANUAL-01", sku.Text);
        Assert.Equal("M", editor.SelectedSize?.Code);
        Assert.Equal("Blanco", editor.SelectedColor?.Name);
    });
}
