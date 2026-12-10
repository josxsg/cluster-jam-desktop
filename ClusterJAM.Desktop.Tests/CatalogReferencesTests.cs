using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogReferencesTests
{
    private static readonly string[] TypeConflictCalls = ["GetType", "EditType", "GetType"];
    private static readonly string[] ColorConflictCalls = ["GetColor", "EditColor", "GetColor"];
    [Fact]
    public async Task InvalidationNeverWaitsForAnInFlightReadAndOldReadCannotRepopulateCache()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeCatalogClient { BeforeReferences = () => release.Task };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var old = service.GetReferencesAsync();
        var invalidation = Task.Run(service.InvalidateReferencesCache);
        try
        {
            Assert.Same(invalidation, await Task.WhenAny(invalidation, Task.Delay(TimeSpan.FromSeconds(2))));
        }
        finally
        {
            release.TrySetResult();
            await old;
            await invalidation;
        }
        fake.BeforeReferences = null;
        await service.GetReferencesAsync();
        Assert.Equal(2, fake.ReferencesCallCount);
    }

    [Fact]
    public async Task ColorAndTypeCreatePromoteToEditorsAndInvalidateCachedReferences()
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var workspace = new CatalogWorkspaceViewModel(service);
        await workspace.OnActivatedAsync();
        await workspace.OpenReferencesAsync();
        var refs = Assert.IsType<CatalogReferencesViewModel>(workspace.ActiveView);
        refs.NewColorCommand.Execute(null);
        var creator = refs.ActiveColorEditor!;
        creator.Name = "  Azul  ";
        creator.Hex = "  #aabbcc  ";
        await creator.SaveCommand.ExecuteAsync();
        var editor = refs.ActiveColorEditor!;
        Assert.NotSame(creator, editor);
        Assert.True(editor.IsEditMode);
        Assert.Equal("Azul", editor.Name);
        Assert.Equal("#AABBCC", editor.Hex);
        Assert.Equal("\"c-3-0\"", editor.ETag);
        Assert.Equal(3, refs.Colors.Count);
        Assert.Equal(3, workspace.Products.References!.Colors.Count);
        editor.Name = "Azul marino";
        await editor.SaveCommand.ExecuteAsync();
        Assert.Equal("\"c-3-0\"", fake.LastIfMatch);
        Assert.Equal("\"c-3-1\"", editor.ETag);
        Assert.Equal("Azul marino", refs.SelectedColor!.Name);
        await service.GetReferencesAsync();
        Assert.Equal(3, fake.ReferencesCallCount);
        refs.NewTypeCommand.Execute(null);
        refs.ActiveTypeEditor!.Name = "  Camiseta  ";
        await refs.ActiveTypeEditor.SaveCommand.ExecuteAsync();
        var typeEditor = refs.ActiveTypeEditor!;
        Assert.True(typeEditor.IsEditMode);
        Assert.Equal("Camiseta", typeEditor.Name);
        Assert.Equal("\"t-3-0\"", typeEditor.ETag);
        typeEditor.Name = "Camiseta larga";
        await typeEditor.SaveCommand.ExecuteAsync();
        Assert.Equal("\"t-3-0\"", fake.LastIfMatch);
        Assert.Equal("Camiseta larga", refs.SelectedType!.Name);
        Assert.Equal(3, workspace.Products.References.Types.Count);
        typeEditor.CloseCommand.Execute(null);
        editor.CloseCommand.Execute(null);
        Assert.Null(refs.ActiveTypeEditor);
        Assert.Null(refs.ActiveColorEditor);
        refs.BackCommand.Execute(null);
        Assert.Same(workspace.Products, workspace.ActiveView);
    }

    [Theory]
    [InlineData(false, 412)]
    [InlineData(false, 428)]
    [InlineData(true, 412)]
    [InlineData(true, 428)]
    public async Task ConflictPreservesDraftUntilExplicitReloadAndRefreshesRevision(bool type, int status)
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var refs = new CatalogReferencesViewModel(service);
        await refs.LoadAsync();
        if (type)
        {
            await refs.EditTypeCommand.ExecuteAsync();
            var editor = refs.ActiveTypeEditor!;
            Assert.Equal("\"t-1-0\"", editor.ETag);
            editor.Name = "Cambio local";
            fake.Failure = new ApiException("PRECONDITION_FAILED", status);
            await editor.SaveCommand.ExecuteAsync();
            Assert.True(editor.IsStaleConflict);
            Assert.False(editor.ShowGeneralError);
            Assert.Equal("Cambio local", editor.Name);
            fake.Failure = null;
            await editor.ReloadCurrentCommand.ExecuteAsync();
            Assert.False(editor.IsStaleConflict);
            Assert.Equal("Playera", editor.Name);
        }
        else
        {
            await refs.EditColorCommand.ExecuteAsync();
            var editor = refs.ActiveColorEditor!;
            Assert.Equal("\"c-1-0\"", editor.ETag);
            editor.Name = "Cambio local";
            fake.Failure = new ApiException("PRECONDITION_FAILED", status);
            await editor.SaveCommand.ExecuteAsync();
            Assert.True(editor.IsStaleConflict);
            Assert.False(editor.ShowGeneralError);
            Assert.Equal("Cambio local", editor.Name);
            fake.Failure = null;
            await editor.ReloadCurrentCommand.ExecuteAsync();
            Assert.False(editor.IsStaleConflict);
            Assert.Equal("Negro", editor.Name);
        }
        Assert.Equal(type ? TypeConflictCalls : ColorConflictCalls, fake.ReferenceCalls);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task LiveEditorCommandFailuresKeepDraftsSanitizeErrorsAndAllowRecovery(
        bool type, bool reload, bool cancelledElsewhere)
    {
        var fake = new FakeCatalogClient
        {
            BeforeReferenceOperation = (_, _) => Task.FromException(cancelledElsewhere
                ? new OperationCanceledException("private-transport-detail")
                : new InvalidOperationException("private-transport-detail"))
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var color = new ColorEditorViewModel(service, fake.References.Colors[0], "\"c-1-0\"");
        using var garment = new GarmentTypeEditorViewModel(service, fake.References.Types[0], "\"t-1-0\"");
        color.Name = "Borrador local";
        garment.Name = "Borrador local";
        var saved = 0;
        color.ColorSaved += (_, _) => saved++;
        garment.TypeSaved += (_, _) => saved++;
        var command = type
            ? (reload ? garment.ReloadCurrentCommand : garment.SaveCommand)
            : (reload ? color.ReloadCurrentCommand : color.SaveCommand);

        await command.ExecuteAsync();

        var error = type ? garment.ErrorMessage : color.ErrorMessage;
        Assert.Contains("error inesperado", error);
        Assert.DoesNotContain("private-transport-detail", error);
        Assert.Equal("Borrador local", type ? garment.Name : color.Name);
        Assert.False(type ? garment.IsBusy : color.IsBusy);
        Assert.False(type ? garment.IsStaleConflict : color.IsStaleConflict);
        Assert.Equal(0, saved);
        Assert.True(command.CanExecute(null));

        fake.BeforeReferenceOperation = null;
        await command.ExecuteAsync();

        Assert.Empty(type ? garment.ErrorMessage : color.ErrorMessage);
        Assert.Equal(1, saved);
        Assert.Equal(reload ? (type ? "Playera" : "Negro") : "Borrador local", type ? garment.Name : color.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferenceListFailureWithoutSessionCancellationShowsErrorAndCanBeRetried(bool cancelledElsewhere)
    {
        var fake = new FakeCatalogClient
        {
            BeforeReferences = () => Task.FromException(cancelledElsewhere
                ? new OperationCanceledException("private-transport-detail")
                : new InvalidOperationException("private-transport-detail"))
        };
        using var references = new CatalogReferencesViewModel(new CatalogService(fake, new FakeMediaDownloader()));

        await references.ReloadCommand.ExecuteAsync();

        Assert.Contains("error inesperado", references.ErrorMessage);
        Assert.DoesNotContain("private-transport-detail", references.ErrorMessage);
        Assert.False(references.IsBusy);
        Assert.Empty(references.Colors);
        Assert.Empty(references.Types);
        Assert.True(references.ReloadCommand.CanExecute(null));

        fake.BeforeReferences = null;
        await references.ReloadCommand.ExecuteAsync();

        Assert.Empty(references.ErrorMessage);
        Assert.Equal(2, references.Colors.Count);
        Assert.Equal(2, references.Types.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidInputsAndServerFieldsAreInlineAndDoNotLoseDraft(bool type)
    {
        var fake = new FakeCatalogClient();
        var service = new CatalogService(fake, new FakeMediaDownloader());
        if (type)
        {
            using var editor = new GarmentTypeEditorViewModel(service);
            await editor.SaveCommand.ExecuteAsync();
            Assert.True(editor.HasErrors);
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Name)));
            Assert.Empty(fake.ReferenceCalls);
            editor.Name = new string('a', 41);
            await editor.SaveCommand.ExecuteAsync();
            Assert.Empty(fake.ReferenceCalls);
            editor.Name = "Playera nueva";
            fake.Failure = new ApiException("UNPROCESSABLE_ENTITY", 422, validationErrors: ["name: invalid value"]);
            await editor.SaveCommand.ExecuteAsync();
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Name)));
            Assert.Equal("Playera nueva", editor.Name);
        }
        else
        {
            using var editor = new ColorEditorViewModel(service);
            editor.Name = "";
            editor.Hex = "not-a-color";
            await editor.SaveCommand.ExecuteAsync();
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Name)));
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Hex)));
            Assert.Empty(fake.ReferenceCalls);
            editor.Name = "Azul";
            editor.SelectPresetHexCommand.Execute("#2563EB");
            Assert.Equal("#2563EB", editor.PreviewHex);
            fake.Failure = new ApiException("UNPROCESSABLE_ENTITY", 422,
                validationErrors: ["name: invalid value", "hex: invalid value"]);
            await editor.SaveCommand.ExecuteAsync();
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Name)));
            Assert.NotEmpty(editor.GetFirstError(nameof(editor.Hex)));
            Assert.Equal("Azul", editor.Name);
        }
    }

    [Theory]
    [InlineData("GetColor", false)]
    [InlineData("CreateColor", false)]
    [InlineData("EditColor", false)]
    [InlineData("GetType", false)]
    [InlineData("CreateType", false)]
    [InlineData("EditType", false)]
    [InlineData("GetColor", true)]
    [InlineData("CreateColor", true)]
    [InlineData("EditColor", true)]
    [InlineData("GetType", true)]
    [InlineData("CreateType", true)]
    [InlineData("EditType", true)]
    public async Task DisposedEditorsCannotPublishLateValuesOrErrors(string operation, bool failLate)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken requestToken = default;
        var fake = new FakeCatalogClient
        {
            BeforeReferenceOperation = (_, token) => { requestToken = token; return release.Task; }
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var color = new ColorEditorViewModel(service,
            operation.StartsWith("Create", StringComparison.Ordinal) ? null : fake.References.Colors[0],
            "\"reference-1\"");
        using var type = new GarmentTypeEditorViewModel(service,
            operation.StartsWith("Create", StringComparison.Ordinal) ? null : fake.References.Types[0],
            "\"reference-1\"");
        var notifications = 0;
        color.ColorSaved += (_, _) => notifications++;
        type.TypeSaved += (_, _) => notifications++;
        Task pending;
        if (operation.EndsWith("Color", StringComparison.Ordinal))
        {
            color.Name = "Borrador";
            color.Hex = "#ABCDEF";
            pending = operation == "GetColor" ? color.LoadCurrentAsync() : color.SaveCommand.ExecuteAsync();
            color.Dispose();
        }
        else
        {
            type.Name = "Borrador";
            pending = operation == "GetType" ? type.LoadCurrentAsync() : type.SaveCommand.ExecuteAsync();
            type.Dispose();
        }
        Assert.True(requestToken.IsCancellationRequested);
        if (failLate)
        {
            fake.Failure = new ApiException("HTTP_503", 503);
        }
        release.SetResult();
        await pending;
        Assert.Equal(0, notifications);
        Assert.Empty(color.ErrorMessage);
        Assert.Empty(type.ErrorMessage);
        Assert.Empty(color.SuccessMessage);
        Assert.Empty(type.SuccessMessage);
    }
}
