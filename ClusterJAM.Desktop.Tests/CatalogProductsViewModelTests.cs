using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogProductsViewModelTests
{
    private static readonly Guid Product1Id = Guid.Parse("11111111-1111-4111-8111-111111111101");
    private static readonly Guid Product2Id = Guid.Parse("11111111-1111-4111-8111-111111111102");
    private static readonly Guid Product3Id = Guid.Parse("11111111-1111-4111-8111-111111111103");

    [Fact]
    public async Task InitialLoadAndCursorPaginationAppendProductsAndUpdatePendingNotice()
    {
        var page1 = new PagedResult<CatalogProduct>(
            [
                new CatalogProduct(Product1Id, 1, "Playera Core", "Algodón peinado", CatalogStatus.Draft),
                new CatalogProduct(Product2Id, 2, "Sudadera Zip", "Felpa gruesa", CatalogStatus.Published)
            ],
            Product2Id);
        var page2 = new PagedResult<CatalogProduct>(
            [
                // Include a duplicate ID defensively to confirm deduplication.
                new CatalogProduct(Product2Id, 2, "Sudadera Zip", "Felpa gruesa", CatalogStatus.Published),
                new CatalogProduct(Product3Id, 1, "Playera Vintage", null, CatalogStatus.Retired)
            ],
            null);

        var cursorsSeen = new List<Guid?>();
        var fake = new FakeCatalogClient
        {
            ListProductsHandler = (limit, after) =>
            {
                Assert.Equal(CatalogProductsViewModel.DefaultPageSize, limit);
                cursorsSeen.Add(after);
                return after is null ? page1 : page2;
            }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var viewModel = new CatalogProductsViewModel(service);

        await viewModel.EnsureLoadedAsync();

        Assert.Equal([null], cursorsSeen);
        Assert.Equal(2, viewModel.LoadedCount);
        Assert.Equal(2, viewModel.FilteredCount);
        Assert.True(viewModel.HasMorePages);
        Assert.Contains("Cargar más", viewModel.PendingPagesNotice);
        Assert.Contains("2 tipos", viewModel.ReferencesSummary);
        Assert.Equal("Playera", viewModel.FilteredProducts[0].TypeName);
        Assert.Equal("Sudadera", viewModel.FilteredProducts[1].TypeName);
        Assert.True(viewModel.LoadMoreCommand.CanExecute(null));

        await viewModel.LoadMoreCommand.ExecuteAsync();

        Assert.Equal([null, Product2Id], cursorsSeen);
        Assert.Equal(3, viewModel.LoadedCount);
        Assert.Equal(3, viewModel.FilteredCount);
        Assert.False(viewModel.HasMorePages);
        Assert.Equal("", viewModel.PendingPagesNotice);
        Assert.False(viewModel.LoadMoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task LocalFiltersMatchNameTypeAndStatusAndWarnWhenMorePagesExist()
    {
        var fake = new FakeCatalogClient
        {
            ListProductsHandler = (_, _) => new PagedResult<CatalogProduct>(
                [
                    new CatalogProduct(Product1Id, 1, "Playera Negra", "Edición básica", CatalogStatus.Draft),
                    new CatalogProduct(Product2Id, 2, "Sudadera Verde", "Edición invierno", CatalogStatus.Published),
                    new CatalogProduct(Product3Id, 1, "Playera Retro", "Edición especial", CatalogStatus.Retired)
                ],
                Product3Id)
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var viewModel = new CatalogProductsViewModel(service);
        await viewModel.EnsureLoadedAsync();

        viewModel.SearchText = "invierno";
        Assert.Single(viewModel.FilteredProducts);
        Assert.Equal(Product2Id, viewModel.FilteredProducts[0].Id);
        Assert.True(viewModel.HasActiveFilters);
        Assert.Equal("Mostrando 1 de 3 productos cargados.", viewModel.SummaryText);
        Assert.Contains("solo a los 3 productos cargados", viewModel.PendingPagesNotice);

        viewModel.SearchText = "";
        viewModel.SelectedTypeFilter = viewModel.TypeFilterOptions.Single(option => option.TypeId == 1);
        Assert.Equal(2, viewModel.FilteredCount);

        viewModel.SelectedStatusFilter = viewModel.StatusFilterOptions.Single(
            option => option.Status == CatalogStatus.Retired);
        Assert.Single(viewModel.FilteredProducts);
        Assert.Equal(Product3Id, viewModel.FilteredProducts[0].Id);

        viewModel.SearchText = "inexistente";
        Assert.Empty(viewModel.FilteredProducts);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Contains("Sin coincidencias", viewModel.EmptyStateTitle);

        viewModel.ClearFiltersCommand.Execute(null);
        Assert.False(viewModel.HasActiveFilters);
        Assert.Equal(3, viewModel.FilteredCount);
        Assert.False(viewModel.ShowEmptyState);
    }

    [Fact]
    public async Task LoadErrorShowsMessageAndRecoversOnReload()
    {
        var fake = new FakeCatalogClient { Failure = new ApiException("SERVICE_UNAVAILABLE", 503) };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var viewModel = new CatalogProductsViewModel(service);

        await viewModel.EnsureLoadedAsync();

        Assert.Contains("no está disponible", viewModel.ErrorMessage);
        Assert.False(viewModel.ShowEmptyState);
        Assert.Equal(0, viewModel.LoadedCount);

        fake.Failure = null;
        await viewModel.ReloadCommand.ExecuteAsync();

        Assert.Equal("", viewModel.ErrorMessage);
        Assert.Equal(1, viewModel.LoadedCount);
    }

    [Fact]
    public async Task WorkspaceOpensDetailWithETagReturnsToListAndResetsOnSessionEnd()
    {
        var authFake = new FakeAuthClient();
        var catalogFake = new FakeCatalogClient();
        var catalogService = new CatalogService(catalogFake, new FakeMediaDownloader());
        using var workspace = new CatalogWorkspaceViewModel(catalogService);
        using var shell = new ShellViewModel(new AuthenticationService(authFake), workspace);

        shell.Authentication.Email = "admin@example.com";
        shell.Authentication.Password = "Password123!";
        await shell.Authentication.SubmitCommand.ExecuteAsync();
        await workspace.OnActivatedAsync();

        Assert.Equal(1, workspace.Products.LoadedCount);
        Assert.Same(workspace.Products, workspace.ActiveView);

        var selected = workspace.Products.FilteredProducts[0];
        await workspace.OpenProductDetailAsync(selected.Product);

        var detail = Assert.IsType<ProductDetailViewModel>(workspace.ActiveView);
        Assert.Equal(selected.Id, detail.ProductId);
        Assert.Equal($"\"p-{selected.Id:D}-1\"", detail.Editor.ETag);
        Assert.Equal("Playera", detail.TypeName);

        detail.BackCommand.Execute(null);
        Assert.Same(workspace.Products, workspace.ActiveView);

        await shell.LogoutCommand.ExecuteAsync();
        Assert.Equal(0, workspace.Products.LoadedCount);
        Assert.Null(workspace.Products.References);

        // Next login must fetch fresh references after invalidation.
        await catalogService.GetReferencesAsync();
        Assert.Equal(2, catalogFake.ReferencesCallCount);
    }
}
