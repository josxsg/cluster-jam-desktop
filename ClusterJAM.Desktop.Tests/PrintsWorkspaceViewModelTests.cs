using System.Windows.Media.Imaging;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels;
using ClusterJAM.Desktop.App.ViewModels.Personalization;
using ClusterJAM.Desktop.Business.Authentication;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class PrintsWorkspaceViewModelTests
{
    [Fact]
    public async Task ActivationLoadsPageCursorNavigationSelectsDetailAndDecodesThumbnail()
    {
        var print1 = FakePersonalizationPrintsClient.CreateSamplePrint(FakePersonalizationPrintsClient.PrintId, "Estrella");
        var print2 = FakePersonalizationPrintsClient.CreateSamplePrint(FakePersonalizationPrintsClient.Print2Id, "Montaña", null, false, 2, 0);
        var fake = new FakePersonalizationPrintsClient
        {
            ListPrintsHandler = (_, cursor, _) => Task.FromResult(cursor is null
                ? new CursorPage<AdminPrint>([print1], "cursor-page-2")
                : new CursorPage<AdminPrint>([print2], null)),
            GetPrintHandler = (id, _) => Task.FromResult(new VersionedResource<AdminPrint>(
                id == print1.Id ? print1 : print2, "\"etag-1\""))
        };
        var downloader = new StubMediaDownloader(_ => Task.FromResult(FakePersonalizationPrintsClient.MinimalPngBytes));
        var service = new PersonalizationPrintsService(fake, downloader);
        using var vm = new PrintsWorkspaceViewModel(service, new FakePhotoInteractions());

        await vm.OnActivatedAsync();
        await WaitUntilAsync(() => vm.SelectedPrintDetail?.Id == print1.Id && vm.HasThumbnailImage);

        Assert.Single(vm.Prints);
        Assert.True(vm.HasNextPage);
        Assert.False(vm.HasPreviousPage);
        Assert.Equal("Estrella", vm.EditName);
        Assert.Equal("v1 (vigente)", vm.Versions[0].VersionLabel);

        await vm.NextPageCommand.ExecuteAsync();
        await WaitUntilAsync(() => vm.SelectedPrintDetail?.Id == print2.Id);
        Assert.True(vm.HasPreviousPage);
        Assert.False(vm.HasNextPage);
        Assert.Equal("Montaña", vm.SelectedPrintDetail!.Name);
        Assert.Equal("Sin descripción", vm.Prints[0].DescriptionPreview);
        Assert.Equal("Inactivo", vm.Prints[0].StatusLabel);

        await vm.PreviousPageCommand.ExecuteAsync();
        await WaitUntilAsync(() => vm.SelectedPrintDetail?.Id == print1.Id);
        Assert.False(vm.HasPreviousPage);
        Assert.True(vm.HasNextPage);
    }

    [Fact]
    public async Task CreateEditVersionPublishAndConflictRecoveryBehaveCorrectly()
    {
        var current = FakePersonalizationPrintsClient.CreateSamplePrint(FakePersonalizationPrintsClient.PrintId, "Sol", "Brillo", true, 1, 4500);
        var versions = new List<PrintVersion> { current.LatestVersion };
        var failNextUpdate412 = true;
        var failNextVersion409 = true;

        var fake = new FakePersonalizationPrintsClient
        {
            ListPrintsHandler = (_, _, _) => Task.FromResult(new CursorPage<AdminPrint>([current], null)),
            GetPrintHandler = (_, _) => Task.FromResult(new VersionedResource<AdminPrint>(current, "\"etag-fresh\"")),
            ListVersionsHandler = (_, _, _, _) => Task.FromResult(new CursorPage<PrintVersion>(versions.ToArray(), null)),
            CreatePrintHandler = (input, _) =>
            {
                current = FakePersonalizationPrintsClient.CreateSamplePrint(
                    FakePersonalizationPrintsClient.Print2Id, input.Name, input.Description, true, 1, input.SurchargeCents);
                versions = [current.LatestVersion];
                return Task.FromResult(new VersionedResource<AdminPrint>(current, "\"etag-created\""));
            },
            UpdatePrintHandler = (_, _, input, _) =>
            {
                if (failNextUpdate412)
                {
                    failNextUpdate412 = false;
                    throw new ApiException("PRINT_PRECONDITION_FAILED", 412);
                }
                current = current with
                {
                    Name = input.Name ?? current.Name,
                    Description = input.HasDescription ? input.Description : current.Description,
                    Active = input.Active ?? current.Active
                };
                return Task.FromResult(new VersionedResource<AdminPrint>(current, "\"etag-updated\""));
            },
            CreateVersionHandler = (_, input, _) =>
            {
                if (failNextVersion409)
                {
                    failNextVersion409 = false;
                    throw new ApiException("PRINT_VERSION_CONFLICT", 409);
                }
                var v2 = FakePersonalizationPrintsClient.CreateSampleVersion(input.ExpectedVersion + 1, input.SurchargeCents);
                versions.Add(v2);
                current = current with
                {
                    LatestVersion = v2
                };
                return Task.FromResult(v2);
            },
            CreateThumbnailLinkHandler = (_, _, _) => throw new ApiException("FILE_NOT_READY", 409)
        };

        var interactions = new FakePhotoInteractions
        {
            NextSelection = new PhotoFileSelection("nuevo.png", FakePersonalizationPrintsClient.MinimalPngBytes)
        };
        var service = new PersonalizationPrintsService(fake, new StubMediaDownloader(_ => Task.FromResult(FakePersonalizationPrintsClient.MinimalPngBytes)));
        using var vm = new PrintsWorkspaceViewModel(service, interactions);

        await vm.OnActivatedAsync();
        await WaitUntilAsync(() => vm.SelectedPrintDetail is not null && !vm.IsLoadingThumbnail);
        Assert.Contains("en generación", vm.ThumbnailStatusText, StringComparison.OrdinalIgnoreCase);

        // Validation blocks empty create form without calling server.
        vm.OpenCreateCommand.Execute(null);
        Assert.True(vm.IsCreatePanelOpen);
        vm.CreateName = "";
        vm.CreateSurchargeText = "-1";
        await vm.CreatePrintCommand.ExecuteAsync();
        Assert.True(vm.HasErrors);
        Assert.NotEmpty(vm.GetFirstError(nameof(vm.CreateName)));
        Assert.NotEmpty(vm.GetFirstError(nameof(vm.CreateSurchargeText)));
        Assert.NotEmpty(vm.GetFirstError(nameof(vm.CreateImageFileName)));

        // Valid creation.
        vm.CreateName = "Nube";
        vm.CreateDescription = "Suave";
        vm.CreateSurchargeText = "30.00";
        vm.PickCreateImageCommand.Execute(null);
        await vm.CreatePrintCommand.ExecuteAsync();
        Assert.False(vm.IsCreatePanelOpen);
        Assert.Contains("creado correctamente", vm.SuccessMessage, StringComparison.OrdinalIgnoreCase);

        // Edit metadata hits 412 stale banner, then reloads and saves.
        vm.EditName = "Nube 2";
        vm.EditActive = false;
        await vm.SavePrintCommand.ExecuteAsync();
        Assert.True(vm.ShowStaleBanner);

        await vm.ReloadDetailCommand.ExecuteAsync();
        Assert.False(vm.ShowStaleBanner);
        vm.EditName = "Nube 2";
        vm.EditActive = false;
        await vm.SavePrintCommand.ExecuteAsync();
        Assert.Equal("Nube 2", vm.SelectedPrintDetail!.Name);
        Assert.False(vm.SelectedPrintDetail.Active);

        // Publish new version hits 409 conflict banner, then succeeds.
        vm.NewVersionSurchargeText = "65.00";
        vm.PickNewVersionImageCommand.Execute(null);
        await vm.PublishVersionCommand.ExecuteAsync();
        Assert.True(vm.ShowStaleBanner);

        await vm.ReloadDetailCommand.ExecuteAsync();
        vm.NewVersionSurchargeText = "65.00";
        vm.PickNewVersionImageCommand.Execute(null);
        await vm.PublishVersionCommand.ExecuteAsync();
        Assert.Equal(2, vm.SelectedPrintDetail!.LatestVersion.Number);
        Assert.Equal(2, vm.Versions.Count);
    }

    [Fact]
    public async Task LogoutCancelsInFlightLoadAndClearsAllWorkspaceState()
    {
        var gate = new TaskCompletionSource<CursorPage<AdminPrint>>();
        var fake = new FakePersonalizationPrintsClient
        {
            ListPrintsHandler = (_, _, token) =>
            {
                token.Register(() => gate.TrySetCanceled(token));
                return gate.Task;
            }
        };

        var auth = new AuthenticationService(new FakeAuthClient());
        await auth.LoginAsync("admin@example.com", "Password123!");
        using var printsWorkspace = new PrintsWorkspaceViewModel(
            new PersonalizationPrintsService(fake),
            new FakePhotoInteractions());
        using var shell = new ShellViewModel(auth, ordersWorkspace: null, printsWorkspace: printsWorkspace);

        Assert.True(shell.HasPrintsModule);
        shell.SelectModuleCommand.Execute("Prints");
        Assert.Equal(AdminModule.Prints, shell.SelectedModule);
        Assert.Equal("Active", shell.PrintsNavTag);
        Assert.Equal("Estampados", shell.ActiveSectionTitle);

        await shell.LogoutCommand.ExecuteAsync();
        Assert.Empty(printsWorkspace.Prints);
        Assert.Null(printsWorkspace.SelectedPrintDetail);
        Assert.False(printsWorkspace.IsBusy);
    }

    [Fact]
    public void ErrorMessagesCoverKnownCodesHttpFallbacksAndFieldValidation()
    {
        Assert.Contains("sesión terminó", PersonalizationErrorMessages.For(new ApiException("SESSION_EXPIRED", 401)));
        Assert.Contains("sesión", PersonalizationErrorMessages.For(new ApiException("SESSION_EXPIRED", 401)));
        Assert.Contains("permisos", PersonalizationErrorMessages.For(new ApiException("FORBIDDEN", 403)));
        Assert.Contains("no existe", PersonalizationErrorMessages.For(new ApiException("PRINT_NOT_FOUND", 404), PrintsOperation.ReadDetail));
        Assert.Contains("miniatura", PersonalizationErrorMessages.For(new ApiException("NOT_FOUND", 404), PrintsOperation.LoadThumbnail));
        Assert.Contains("otra versión", PersonalizationErrorMessages.For(new ApiException("PRINT_VERSION_CONFLICT", 409)));
        Assert.Contains("máximo de versiones", PersonalizationErrorMessages.For(new ApiException("PRINT_VERSION_LIMIT", 409)));
        Assert.Contains("en generación", PersonalizationErrorMessages.For(new ApiException("FILE_NOT_READY", 409), PrintsOperation.LoadThumbnail));
        Assert.Contains("almacenamiento", PersonalizationErrorMessages.For(new ApiException("FILE_NOT_READY", 409), PrintsOperation.UploadFile));
        Assert.Contains("cambió", PersonalizationErrorMessages.For(new ApiException("PRINT_PRECONDITION_FAILED", 412)));
        Assert.Contains("Actualiza los datos", PersonalizationErrorMessages.For(new ApiException("PRINT_PRECONDITION_REQUIRED", 428)));
        Assert.Contains("10 MB", PersonalizationErrorMessages.For(new ApiException("UPLOAD_BODY_TOO_LARGE", 413)));
        Assert.Contains("PNG o JPEG", PersonalizationErrorMessages.For(new ApiException("UNSUPPORTED_MEDIA_TYPE", 415)));
        Assert.Contains("Revisa los datos", PersonalizationErrorMessages.For(new ApiException("INVALID_PRINT_DATA", 422)));
        Assert.Contains("parámetros", PersonalizationErrorMessages.For(new ApiException("INVALID_CURSOR", 400)));
        Assert.Contains("venció", PersonalizationErrorMessages.For(new ApiException("THUMBNAIL_LINK_EXPIRED", 410)));
        Assert.Contains("ocupado", PersonalizationErrorMessages.For(new ApiException("UPLOAD_BUSY", 429)));
        Assert.Contains("tardó demasiado", PersonalizationErrorMessages.For(new ApiException("UPLOAD_TIMEOUT", 408)));
        Assert.Contains("conectar", PersonalizationErrorMessages.For(new ApiException("CONNECTION_FAILED", 0)));
        Assert.Contains("inesperada", PersonalizationErrorMessages.For(new ApiException("INVALID_RESPONSE", 502)));
        Assert.Contains("temporalmente", PersonalizationErrorMessages.For(new ApiException("STORAGE_UNAVAILABLE", 503)));

        var rateLimited = PersonalizationErrorMessages.For(
            new ApiException("HTTP_429", 429, retryAfter: TimeSpan.FromSeconds(12)));
        Assert.Contains("12 segundos", rateLimited);

        Assert.Contains("otra versión", PersonalizationErrorMessages.For(new ApiException("HTTP_409", 409), PrintsOperation.CreateVersion));
        Assert.Contains("10 MB", PersonalizationErrorMessages.For(new ApiException("HTTP_413", 413)));
        Assert.Contains("PNG o JPEG", PersonalizationErrorMessages.For(new ApiException("HTTP_415", 415)));
        Assert.Contains("Actualiza los datos", PersonalizationErrorMessages.For(new ApiException("HTTP_428", 428)));
        Assert.Contains("temporalmente", PersonalizationErrorMessages.For(new ApiException("HTTP_500", 500)));

        Assert.Contains("Nombre", PersonalizationErrorMessages.FormatFieldError("name"));
        Assert.Contains("descripción", PersonalizationErrorMessages.FormatFieldError("description"));
        Assert.Contains("Recargo", PersonalizationErrorMessages.FormatFieldError("surchargeCents"));
        Assert.Contains("Actualiza los datos", PersonalizationErrorMessages.FormatFieldError("expectedVersion"));
        Assert.Contains("imagen", PersonalizationErrorMessages.FormatFieldError("fileId"));
        Assert.Equal("Valor no válido.", PersonalizationErrorMessages.FormatFieldError("unknown"));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (condition())
            {
                return;
            }
            await Task.Delay(10);
        }
    }

    private sealed class StubMediaDownloader(Func<Uri, Task<byte[]>> handler) : IMediaDownloader
    {
        public Task<byte[]> DownloadAsync(Uri signedUrl, int maxBytes, CancellationToken cancellationToken = default) =>
            handler(signedUrl);
    }

    private sealed class FakePhotoInteractions : IPhotoInteractionService
    {
        public PhotoFileSelection? NextSelection
        {
            get; set;
        }

        public PhotoFileSelection? PickImageFile() => NextSelection;

        public bool ConfirmRetirePhoto(string sideLabel, string colorName) => true;

        public void ShowFullImage(string title, BitmapSource image)
        {
            // No-op in automated tests.
        }
    }
}
