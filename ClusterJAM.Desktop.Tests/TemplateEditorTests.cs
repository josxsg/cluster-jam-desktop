using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class TemplateEditorTests(WpfUiFixture wpf)
{
    [Fact]
    public Task CreatesFromHistoricalCopyWithoutChangingOriginalOrDuplicateSubmit() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient();
        var source = FakePersonalizationTemplatesClient.Sample();
        using var editor = Editor(fake, source, expected: 7);
        Assert.Contains("versión 1", editor.SourceLabel);
        Assert.Contains("versión 8", editor.VersionSummary);
        editor.Zones[0].Code = "nuevo-codigo";
        Assert.Equal("pecho", source.Zones[0].Code);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Equal(8, editor.SavedVersion!.Header.Number);
        Assert.False(editor.SavedVersion.Header.Active);
        Assert.Contains("inactiva", editor.SuccessMessage);
        Assert.False(editor.CanEdit);
        Assert.False(editor.CanSave);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Equal(7, Assert.Single(fake.Creations).ExpectedVersion);
        Assert.Equal("nuevo-codigo", fake.Creations[0].Zones[0].Code);
    });

    [Fact]
    public Task BlankDraftValidatesLocallyAndCanCreateTheFirstVersion() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient();
        using var editor = Editor(fake);
        Assert.Contains("blanco", editor.SourceLabel);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Contains("Frente", editor.ErrorMessage);
        Assert.Empty(fake.Creations);
        Fill(editor.Front, "300.125", "400");
        Fill(editor.Back, "300.125", "400");
        var zone = editor.Zones[0];
        Fill(zone.Dimensions, "100", "100");
        Fill(zone.Sizes[0].Dimensions, "20.125", "30");
        zone.Sizes[0].SurchargeText = "1,23";
        await editor.SaveCommand.ExecuteAsync();
        Assert.Equal(1, editor.SavedVersion!.Header.Number);
        Assert.Equal(123, fake.Creations[0].Zones[0].Sizes[0].SurchargeCents);
        Assert.Empty(editor.ErrorMessage);
    });

    [Fact]
    public Task ZoneAndSizeControlsEnforceCardinalityAndChooseUnusedLabelsAndCodes() => wpf.RunAsync(() =>
    {
        using var editor = Editor(new FakePersonalizationTemplatesClient());
        Assert.False(editor.RemoveZoneCommand.CanExecute(null));
        editor.RemoveZoneCommand.Execute(null);
        Assert.Single(editor.Zones);
        var first = editor.Zones[0];
        first.RemoveSizeCommand.Execute(first.Sizes[0]);
        Assert.Single(first.Sizes);
        first.AddSizeCommand.Execute(null);
        first.AddSizeCommand.Execute(null);
        first.AddSizeCommand.Execute(null);
        Assert.Equal(3, first.Sizes.Count);
        Assert.Equal(3, first.Sizes.Select(item => item.Label).Distinct().Count());
        first.RemoveSizeCommand.Execute(null);
        first.RemoveSizeCommand.Execute(first.Sizes[1]);
        Assert.Equal(2, first.Sizes.Count);
        first.AddSizeCommand.Execute(null);
        Assert.Equal(3, first.Sizes.Select(item => item.Label).Distinct().Count());
        for (var index = 0; index < 21; index++)
        {
            editor.AddZoneCommand.Execute(null);
        }
        Assert.Equal(20, editor.Zones.Count);
        Assert.Equal(20, editor.Zones.Select(zone => zone.Code).Distinct().Count());
        editor.RemoveZoneCommand.Execute(null);
        Assert.Equal(19, editor.Zones.Count);
        Assert.Same(first, editor.SelectedZone);
        editor.Dispose();
        editor.Dispose();
        editor.AddZoneCommand.Execute(null);
        Assert.Empty(editor.Zones);
        Assert.Null(editor.SelectedZone);
        Assert.Empty(editor.SeriesLabel);
        Assert.Empty(editor.SourceLabel);
        Assert.Empty(first.Sizes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ConflictRetainsDraftAndOnlyExplicitRefreshPermitsAnotherCreation() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            CreateHandler = (_, _) => throw new ApiException("TEMPLATE_VERSION_CONFLICT", 409),
            ListHandler = (_, _, _, _) => Task.FromResult(new CursorPage<TemplateHeader>(
                [FakePersonalizationTemplatesClient.Sample(number: 4).Header], null))
        };
        using var editor = Editor(fake, FakePersonalizationTemplatesClient.Sample(), 1);
        editor.Zones[0].Code = "borrador";
        await editor.SaveCommand.ExecuteAsync();
        Assert.Single(fake.Creations);
        Assert.False(editor.CanSave);
        Assert.True(editor.CanEdit);
        Assert.Equal("borrador", editor.Zones[0].Code);
        Assert.Contains("Otra versión", editor.ErrorMessage);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Single(fake.Creations);
        await editor.RefreshExpectedCommand.ExecuteAsync();
        Assert.Equal(4, editor.ExpectedVersion);
        Assert.True(editor.CanSave);
        Assert.Equal("borrador", editor.Zones[0].Code);
        fake.CreateHandler = null;
        await editor.SaveCommand.ExecuteAsync();
        Assert.Equal(5, editor.SavedVersion!.Header.Number);
        Assert.Equal(2, fake.Creations.Count);
    });

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(422)]
    [InlineData(429)]
    public Task DefinitiveRejectionKeepsTheDraftEditableWithoutAutomaticRetry(int status) => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            CreateHandler = (_, _) => throw new ApiException("REJECTED", status)
        };
        using var editor = Editor(fake, FakePersonalizationTemplatesClient.Sample());
        await editor.SaveCommand.ExecuteAsync();
        Assert.Single(fake.Creations);
        Assert.NotEmpty(editor.ErrorMessage);
        Assert.True(editor.CanEdit);
        Assert.True(editor.CanSave);
        Assert.False(editor.RequiresReconciliation);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(408)]
    [InlineData(503)]
    [InlineData(201)]
    public Task UncertainCreationBlocksResubmissionUntilTheUserReturnsToHistory(int status) => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            CreateHandler = (_, _) => throw new ApiException("UNCERTAIN", status)
        };
        using var workspace = Workspace(fake);
        await Ready(workspace);
        await workspace.SearchCommand.ExecuteAsync();
        workspace.SelectedTemplate = workspace.Templates[0];
        await workspace.ReadDetailCommand.ExecuteAsync();
        await workspace.OpenEditorCommand.ExecuteAsync();
        var editor = workspace.Editor!;
        Assert.False(workspace.CanChangeFilters);
        Assert.False(workspace.SearchCommand.CanExecute(null));
        await editor.SaveCommand.ExecuteAsync();
        Assert.True(editor.RequiresReconciliation);
        Assert.False(editor.CanEdit);
        Assert.False(editor.RefreshExpectedCommand.CanExecute(null));
        Assert.Contains("Descartar", workspace.CloseEditorLabel);
        await editor.SaveCommand.ExecuteAsync();
        Assert.Single(fake.Creations);
        await workspace.CloseEditorCommand.ExecuteAsync();
        Assert.Null(workspace.Editor);
        Assert.True(workspace.IsBrowsing);
        Assert.NotEmpty(workspace.Templates);
        Assert.Contains("todas las páginas", workspace.SuccessMessage);
        Assert.Empty(editor.Zones);
    });

    [Fact]
    public Task ConfirmedCreationReturnsToHistoryAndASecondDraftStartsWithDiscardLabel() => wpf.RunAsync(async () =>
    {
        using var workspace = Workspace(new FakePersonalizationTemplatesClient());
        await Ready(workspace);
        await workspace.SearchCommand.ExecuteAsync();
        workspace.SelectedTemplate = workspace.Templates[0];
        await workspace.ReadDetailCommand.ExecuteAsync();
        Assert.Contains("copiando", workspace.OpenEditorLabel);
        await workspace.OpenEditorCommand.ExecuteAsync();
        await workspace.Editor!.SaveCommand.ExecuteAsync();
        Assert.Contains("Volver", workspace.CloseEditorLabel);
        await workspace.CloseEditorCommand.ExecuteAsync();
        Assert.Contains("Versión 2 creada inactiva", workspace.SuccessMessage);
        await workspace.OpenEditorCommand.ExecuteAsync();
        Assert.Contains("blanco", workspace.Editor!.SourceLabel);
        Assert.Contains("Descartar", workspace.CloseEditorLabel);
        await workspace.CloseEditorCommand.ExecuteAsync();
        Assert.Null(workspace.Editor);
    });

    [Fact]
    public Task VersionLimitPreventsOpeningOrSubmittingAnImpossibleVersion() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            ListHandler = (_, _, _, _) => Task.FromResult(new CursorPage<TemplateHeader>(
                [FakePersonalizationTemplatesClient.Sample(number: int.MaxValue).Header], null))
        };
        using var workspace = Workspace(fake);
        await Ready(workspace);
        await workspace.OpenEditorCommand.ExecuteAsync();
        Assert.Null(workspace.Editor);
        Assert.NotEmpty(workspace.ErrorMessage);
        using var editor = Editor(fake, FakePersonalizationTemplatesClient.Sample(), int.MaxValue);
        Assert.False(editor.CanSave);
        Assert.Empty(fake.Creations);
    });

    [Theory]
    [InlineData("open")]
    [InlineData("save")]
    [InlineData("refresh")]
    public Task LogoutCancelsOperationsAndIgnoresLateResponses(string operation) => wpf.RunAsync(async () =>
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakePersonalizationTemplatesClient();
        using var workspace = Workspace(fake);
        await Ready(workspace);
        TemplateEditorViewModel? editor = null;
        Task pending;
        if (operation == "open")
        {
            fake.ListHandler = async (_, _, _, _) =>
            {
                await release.Task;
                return new CursorPage<TemplateHeader>([], null);
            };
            pending = workspace.OpenEditorCommand.ExecuteAsync();
        }
        else
        {
            await workspace.SearchCommand.ExecuteAsync();
            workspace.SelectedTemplate = workspace.Templates[0];
            await workspace.ReadDetailCommand.ExecuteAsync();
            await workspace.OpenEditorCommand.ExecuteAsync();
            editor = workspace.Editor!;
            if (operation == "refresh")
            {
                fake.CreateHandler = (_, _) => throw new ApiException("CONFLICT", 409);
                await editor.SaveCommand.ExecuteAsync();
                fake.ListHandler = async (_, _, _, _) =>
                {
                    await release.Task;
                    return new CursorPage<TemplateHeader>([], null);
                };
                pending = editor.RefreshExpectedCommand.ExecuteAsync();
            }
            else
            {
                fake.CreateHandler = async (_, _) =>
                {
                    await release.Task;
                    return FakePersonalizationTemplatesClient.Sample(number: 2);
                };
                pending = editor.SaveCommand.ExecuteAsync();
                Assert.False(workspace.CloseEditorCommand.CanExecute(null));
            }
        }
        workspace.OnSessionEnded();
        release.SetResult();
        await pending;
        Assert.Null(workspace.Editor);
        Assert.Empty(workspace.Products);
        Assert.Empty(workspace.SuccessMessage);
        if (editor is not null)
        {
            Assert.Empty(editor.Zones);
            Assert.Null(editor.SavedVersion);
            Assert.Empty(editor.ErrorMessage);
            Assert.False(editor.IsBusy);
        }
    });

    [Fact]
    public Task FailedVersionRefreshPreservesExpectedNumberAndDraft() => wpf.RunAsync(async () =>
    {
        var fake = new FakePersonalizationTemplatesClient
        {
            CreateHandler = (_, _) => throw new ApiException("CONFLICT", 409),
            ListHandler = (_, _, _, _) => throw new ApiException("UNAVAILABLE", 503)
        };
        using var editor = Editor(fake, FakePersonalizationTemplatesClient.Sample(), 1);
        await editor.SaveCommand.ExecuteAsync();
        await editor.RefreshExpectedCommand.ExecuteAsync();
        Assert.Equal(1, editor.ExpectedVersion);
        Assert.Equal(2, editor.Zones.Count);
        Assert.False(editor.CanSave);
        Assert.True(editor.RefreshExpectedCommand.CanExecute(null));
        fake.ListHandler = (_, _, _, _) => Task.FromResult(new CursorPage<TemplateHeader>(
            [FakePersonalizationTemplatesClient.Sample(number: int.MaxValue).Header], null));
        await editor.RefreshExpectedCommand.ExecuteAsync();
        Assert.Contains("máximo", editor.ErrorMessage);
        Assert.False(editor.CanSave);
    });

    private static TemplateEditorViewModel Editor(FakePersonalizationTemplatesClient fake,
        TemplateVersion? source = null, int expected = 0) => new(new PersonalizationTemplatesService(fake),
            FakeCatalogClient.ProductId, 1, "Playera · talla S", expected, source);

    private static TemplatesWorkspaceViewModel Workspace(FakePersonalizationTemplatesClient fake) =>
        new(new PersonalizationTemplatesService(fake),
            new CatalogService(new FakeCatalogClient(), new FakeMediaDownloader()));

    private static async Task Ready(TemplatesWorkspaceViewModel workspace)
    {
        await workspace.OnActivatedAsync();
        workspace.SelectedProduct = workspace.Products[0];
        workspace.SelectedSize = workspace.Sizes[0];
    }

    private static void Fill(TemplateDimensionsEditor dimensions, string width, string height)
    {
        dimensions.WidthText = width;
        dimensions.HeightText = height;
    }
}
