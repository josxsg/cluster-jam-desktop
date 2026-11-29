using System.Globalization;
using System.Windows.Media;
using ClusterJAM.Desktop.App.Converters;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogCrudViewModelsTests
{
    private static readonly Guid Variant2Id = Guid.Parse("22222222-2222-4222-8222-222222222299");

    [Fact]
    public async Task CreateProductValidatesInlineMapsServer422AndOpensDetailWithETag()
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var workspace = new CatalogWorkspaceViewModel(service);
        await workspace.OnActivatedAsync();

        await workspace.OpenCreateProductAsync();
        var creator = Assert.IsType<ProductEditorViewModel>(workspace.ActiveView);
        Assert.True(creator.IsCreateMode);

        // Client inline validation prevents submitting empty name.
        creator.Name = "   ";
        await creator.SaveCommand.ExecuteAsync();
        Assert.True(creator.HasErrors);
        Assert.NotEmpty(creator.GetFirstError(nameof(ProductEditorViewModel.Name)));

        // Server 422 ProblemDetails.errors[] maps to inline field errors.
        creator.Name = "Playera Nueva";
        fake.Failure = new ApiException(
            "UNPROCESSABLE_ENTITY",
            422,
            validationErrors: ["name: invalid value", "typeId: invalid value"]);
        await creator.SaveCommand.ExecuteAsync();
        Assert.True(creator.HasErrors);
        Assert.Contains("nombre", creator.GetFirstError(nameof(ProductEditorViewModel.Name)));
        Assert.Contains("tipo", creator.GetFirstError(nameof(ProductEditorViewModel.SelectedType)));

        // Successful creation updates list and opens ProductDetailViewModel with ETag.
        fake.Failure = null;
        creator.Name = "Playera Studio";
        creator.Description = "Algodón orgánico";
        await creator.SaveCommand.ExecuteAsync();

        var detail = Assert.IsType<ProductDetailViewModel>(workspace.ActiveView);
        Assert.Equal("Playera Studio", detail.Name);
        Assert.Equal($"\"p-{FakeCatalogClient.ProductId:D}-0\"", detail.Editor.ETag);
        Assert.Contains("creado", detail.Editor.SuccessMessage);
        Assert.Contains(workspace.Products.FilteredProducts, row => row.Name == "Playera Studio");
    }

    [Fact]
    public async Task EditProductUpdatesETagBlocksDraftReturnAndRecoversFrom412StaleConflict()
    {
        var current = new CatalogProduct(FakeCatalogClient.ProductId, 1, "Playera Core", "Algodón", CatalogStatus.Draft);
        var version = 1;
        var fake = new FakeCatalogClient
        {
            GetProductHandler = _ => new VersionedResource<CatalogProduct>(current, $"\"p-{current.Id:D}-{version}\""),
            EditProductHandler = (_, ifMatch, input) =>
            {
                if (ifMatch != $"\"p-{current.Id:D}-{version}\"")
                {
                    throw new ApiException("PRECONDITION_FAILED", 412);
                }
                version++;
                current = new CatalogProduct(current.Id, input.TypeId, input.Name, input.Description, input.Status);
                return new VersionedResource<CatalogProduct>(current, $"\"p-{current.Id:D}-{version}\"");
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var workspace = new CatalogWorkspaceViewModel(service);
        await workspace.OnActivatedAsync();
        await workspace.OpenProductDetailAsync(current);

        var detail = Assert.IsType<ProductDetailViewModel>(workspace.ActiveView);
        var editor = detail.Editor;
        Assert.Equal($"\"p-{current.Id:D}-1\"", editor.ETag);

        // Publish product: sends If-Match, updates ETag to v2, and removes Draft from AllowedStatuses.
        editor.Name = "Playera Core Pro";
        editor.SelectedStatus = editor.AvailableStatuses.Single(option => option.Status == CatalogStatus.Published);
        await editor.SaveCommand.ExecuteAsync();

        Assert.Equal($"\"p-{current.Id:D}-1\"", fake.LastIfMatch);
        Assert.Equal($"\"p-{current.Id:D}-2\"", editor.ETag);
        Assert.Equal(CatalogStatus.Published, detail.Status);
        Assert.DoesNotContain(editor.AvailableStatuses, option => option.Status == CatalogStatus.Draft);
        Assert.Equal("Playera Core Pro", workspace.Products.FilteredProducts[0].Name);

        // Simulate external concurrent modification -> server version jumps to 3 -> PATCH returns 412.
        version = 3;
        current = current with
        {
            Name = "Playera Editada Remotamente"
        };
        editor.Name = "Cambio local obsoleto";
        await editor.SaveCommand.ExecuteAsync();

        Assert.True(editor.IsStaleConflict);
        Assert.False(editor.ShowGeneralError);
        Assert.Contains("Recarga", editor.ErrorMessage);

        // Reloading refreshes ETag to v3 and restores latest server values.
        await editor.ReloadCurrentCommand.ExecuteAsync();
        Assert.False(editor.IsStaleConflict);
        Assert.Equal($"\"p-{current.Id:D}-3\"", editor.ETag);
        Assert.Equal("Playera Editada Remotamente", editor.Name);
    }

    [Fact]
    public async Task VariantsPaginateCreateWithExactMxnCentsAndHandle409Duplicate()
    {
        var page1Variant = new CatalogVariant(
            FakeCatalogClient.VariantId, FakeCatalogClient.ProductId, 1, 1, "CORE-S-BLK", 24950, "MXN",
            CatalogStatus.Draft);
        var page2Variant = new CatalogVariant(
            Variant2Id, FakeCatalogClient.ProductId, 2, 2, "CORE-M-WHT", 29900, "MXN", CatalogStatus.Published);

        long? capturedCents = null;
        var fake = new FakeCatalogClient
        {
            ListVariantsHandler = (_, _, after) => after is null
                ? new PagedResult<CatalogVariant>([page1Variant], page1Variant.Id)
                : new PagedResult<CatalogVariant>([page2Variant], null),
            CreateVariantHandler = (productId, input) =>
            {
                capturedCents = input.BasePriceCents;
                if (input.Sku == "CORE-S-BLK")
                {
                    throw new ApiException("CONFLICT", 409);
                }
                var created = new CatalogVariant(
                    Guid.Parse("22222222-2222-4222-8222-222222222277"),
                    productId, input.SizeId, input.ColorId, input.Sku, input.BasePriceCents, "MXN",
                    CatalogStatus.Draft);
                return new VersionedResource<CatalogVariant>(created, "\"v-new-0\"");
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        using var variantsVm = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, refs);

        await variantsVm.EnsureLoadedAsync();
        Assert.Single(variantsVm.Variants);
        Assert.True(variantsVm.HasMorePages);

        await variantsVm.LoadMoreCommand.ExecuteAsync();
        Assert.Equal(2, variantsVm.Variants.Count);
        Assert.False(variantsVm.HasMorePages);

        // Create variant: validate bad SKU & price inline first.
        variantsVm.OpenCreateEditor();
        var editor = Assert.IsType<VariantEditorViewModel>(variantsVm.ActiveEditor);
        editor.Sku = "bad sku";
        editor.PriceText = "19.999";
        await editor.SaveCommand.ExecuteAsync();
        Assert.True(editor.HasErrors);
        Assert.NotEmpty(editor.GetFirstError(nameof(VariantEditorViewModel.Sku)));
        Assert.NotEmpty(editor.GetFirstError(nameof(VariantEditorViewModel.PriceText)));

        // Duplicate SKU -> 409 Conflict contextual message.
        editor.Sku = "CORE-S-BLK";
        editor.PriceText = "299.95";
        await editor.SaveCommand.ExecuteAsync();
        Assert.Contains("SKU", editor.ErrorMessage);
        Assert.Equal(29995L, capturedCents);

        // Valid new SKU -> 201 Created, upserted into table and transitions to edit mode with ETag.
        editor.Sku = "CORE-M-BLK";
        editor.PriceText = "349.50";
        await editor.SaveCommand.ExecuteAsync();

        Assert.Equal(34950L, capturedCents);
        Assert.Equal(3, variantsVm.Variants.Count);
        var activeAfterSave = Assert.IsType<VariantEditorViewModel>(variantsVm.ActiveEditor);
        Assert.True(activeAfterSave.IsEditMode);
        Assert.Equal("\"v-new-0\"", activeAfterSave.ETag);
        Assert.Contains("creada", activeAfterSave.SuccessMessage);
    }

    [Fact]
    public async Task EditVariantFetchesETagSendsIfMatchAndHandles412And422()
    {
        var current = new CatalogVariant(
            FakeCatalogClient.VariantId, FakeCatalogClient.ProductId, 1, 1, "CORE-S-BLK", 24950, "MXN",
            CatalogStatus.Draft);
        var version = 1;
        var fake = new FakeCatalogClient
        {
            GetVariantHandler = (_, _) => new VersionedResource<CatalogVariant>(current, $"\"v-{current.Id:D}-{version}\""),
            EditVariantHandler = (_, _, ifMatch, input) =>
            {
                if (ifMatch != $"\"v-{current.Id:D}-{version}\"")
                {
                    throw new ApiException("PRECONDITION_FAILED", 412);
                }
                version++;
                current = current with
                {
                    BasePriceCents = input.BasePriceCents,
                    Status = input.Status
                };
                return new VersionedResource<CatalogVariant>(current, $"\"v-{current.Id:D}-{version}\"");
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var refs = await service.GetReferencesAsync();
        using var variantsVm = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, refs);
        await variantsVm.EnsureLoadedAsync();

        variantsVm.SelectedVariant = variantsVm.Variants[0];
        await variantsVm.OpenEditEditorAsync();

        var editor = Assert.IsType<VariantEditorViewModel>(variantsVm.ActiveEditor);
        Assert.True(editor.IsEditMode);
        Assert.Equal($"\"v-{current.Id:D}-1\"", editor.ETag);
        Assert.Equal("249.50", editor.PriceText);

        // Update price and publish variant.
        editor.PriceText = "275.00";
        editor.SelectedStatus = editor.AvailableStatuses.Single(option => option.Status == CatalogStatus.Published);
        await editor.SaveCommand.ExecuteAsync();

        Assert.Equal($"\"v-{current.Id:D}-1\"", fake.LastIfMatch);
        Assert.Equal($"\"v-{current.Id:D}-2\"", editor.ETag);
        Assert.Equal(27500L, variantsVm.Variants[0].BasePriceCents);
        Assert.Equal(CatalogStatus.Published, variantsVm.Variants[0].Status);
        Assert.DoesNotContain(editor.AvailableStatuses, option => option.Status == CatalogStatus.Draft);

        // 422 maps basePriceCents error inline to PriceText.
        fake.Failure = new ApiException("UNPROCESSABLE_ENTITY", 422, validationErrors: ["basePriceCents: invalid value"]);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Contains("precio", editor.GetFirstError(nameof(VariantEditorViewModel.PriceText)));
        fake.Failure = null;

        // 412 conflict triggers IsStaleConflict and reloads cleanly.
        version = 4;
        current = current with
        {
            BasePriceCents = 31000
        };
        editor.PriceText = "280.00";
        await editor.SaveCommand.ExecuteAsync();

        Assert.True(editor.IsStaleConflict);
        await editor.ReloadCurrentCommand.ExecuteAsync();
        Assert.False(editor.IsStaleConflict);
        Assert.Equal($"\"v-{current.Id:D}-4\"", editor.ETag);
        Assert.Equal("310.00", editor.PriceText);
    }

    [Fact]
    public void HexToBrushConverterParsesValidHexAndFallsBackSafely()
    {
        var converter = new HexToBrushConverter();
        var valid = Assert.IsType<SolidColorBrush>(
            converter.Convert("#174A40", typeof(Brush), null, CultureInfo.InvariantCulture));
        Assert.Equal(Color.FromRgb(0x17, 0x4A, 0x40), valid.Color);

        var withoutHash = Assert.IsType<SolidColorBrush>(
            converter.Convert("FFFFFF", typeof(Brush), null, CultureInfo.InvariantCulture));
        Assert.Equal(Colors.White, withoutHash.Color);

        var invalid = Assert.IsType<SolidColorBrush>(
            converter.Convert("not-a-color", typeof(Brush), null, CultureInfo.InvariantCulture));
        Assert.NotNull(invalid);
    }
}
