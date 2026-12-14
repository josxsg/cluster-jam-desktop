using System.IO;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels.Orders;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Orders;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class OrderManufacturingTests
{
    [Fact]
    public void ArtifactFileNameSanitizerBuildsSafeNamesAndBlocksUnsafePaths()
    {
        var id = FakeOrdersClient.OriginalArtifactId;
        var suggested = ArtifactFileNameSanitizer.BuildSuggestedFileName(
            "../JAM/000124:test", "original", "FRENTE/pecho..centro", id, "image/png");
        Assert.Equal("jam-000124-test-original-frente-pecho-centro-12121212.png", suggested);

        var jpeg = ArtifactFileNameSanitizer.BuildSuggestedFileName("CON", "vista-previa", null, id, "image/jpeg");
        Assert.Equal("vista-previa-12121212.jpg", jpeg);

        var fallback = ArtifactFileNameSanitizer.BuildSuggestedFileName("///", null, null, id, "application/octet-stream");
        Assert.Equal("12121212.bin", fallback);

        var veryLong = ArtifactFileNameSanitizer.BuildSuggestedFileName(
            new string('a', 100), "original", "zone", id, "image/png");
        Assert.True(veryLong.Length <= 84);
        Assert.EndsWith(".png", veryLong, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => ArtifactFileNameSanitizer.ValidateDestinationPath(""));
        Assert.Throws<ArgumentException>(() => ArtifactFileNameSanitizer.ValidateDestinationPath("relative\\file.png"));
        Assert.Throws<ArgumentException>(() => ArtifactFileNameSanitizer.ValidateDestinationPath(@"C:\temp\..\evil.png"));
        Assert.Throws<ArgumentException>(() => ArtifactFileNameSanitizer.ValidateDestinationPath(@"C:\temp\CON.png"));
        Assert.Throws<ArgumentException>(() => ArtifactFileNameSanitizer.ValidateDestinationPath(@"C:\temp\bad."));

        var valid = ArtifactFileNameSanitizer.ValidateDestinationPath(@"C:\temp\jam-original.png");
        Assert.EndsWith("jam-original.png", valid, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AtomicWriterPreventsSilentOverwriteAndSupportsConfirmedSave()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "clusterjam-artifact-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var filePath = Path.Combine(tempDir, "original.png");
            var initial = new byte[] { 1, 2, 3, 4 };
            var updated = new byte[] { 9, 8, 7, 6, 5 };

            await WpfOrderArtifactInteractionService.WriteAtomicallyAsync(filePath, initial, allowOverwrite: false);
            Assert.Equal(initial, await File.ReadAllBytesAsync(filePath));

            // Refuses silent overwrite when allowOverwrite is false.
            await Assert.ThrowsAsync<IOException>(() =>
                WpfOrderArtifactInteractionService.WriteAtomicallyAsync(filePath, updated, allowOverwrite: false));
            Assert.Equal(initial, await File.ReadAllBytesAsync(filePath));

            // Replaces cleanly when user explicitly confirmed overwrite.
            await WpfOrderArtifactInteractionService.WriteAtomicallyAsync(filePath, updated, allowOverwrite: true);
            Assert.Equal(updated, await File.ReadAllBytesAsync(filePath));

            var missingDirFile = Path.Combine(tempDir, "does-not-exist", "file.png");
            await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
                WpfOrderArtifactInteractionService.WriteAtomicallyAsync(missingDirFile, initial, allowOverwrite: false));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ManufacturingViewModelLoadsDownloadsCancelsAndHandlesErrors()
    {
        var fake = new FakeOrdersClient();
        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var interactions = new FakeOrderArtifactInteractionService();
        var service = new OrdersService(fake, downloader);

        using var workspace = new OrdersWorkspaceViewModel(service, interactions);
        await workspace.OpenOrderDetailAsync(FakeOrdersClient.CreateSampleSummary());
        var detail = Assert.IsType<OrderDetailViewModel>(workspace.ActiveView);
        Assert.NotNull(detail.SelectedLine);
        Assert.True(detail.OpenManufacturingCommand.CanExecute(null));

        detail.OpenManufacturingCommand.Execute(null);
        await WaitUntilAsync(() => workspace.ActiveView is OrderLineManufacturingViewModel { HasManufacturing: true });

        var mfg = Assert.IsType<OrderLineManufacturingViewModel>(workspace.ActiveView);
        Assert.Contains("JAM-000124", mfg.HeaderTitle);
        Assert.Contains("Playera Manga Corta", mfg.LineSummary);
        Assert.Contains("Diseño v2", mfg.DesignSummary);
        var app = Assert.Single(mfg.Applications);
        Assert.Equal("Frente", app.FaceLabel);
        Assert.Equal("pecho-centro", app.ZoneCode);
        Assert.Equal("X: 80.5 mm · Y: 100 mm", app.PositionMmText);
        Assert.Equal("Centro: X 180.5 · Y 200 mm", app.CenterMmText);
        Assert.Equal("200 × 200 mm", app.DimensionsMmText);
        Assert.Equal("20 × 20 cm", app.DimensionsCmText);
        Assert.Equal(0m, app.RotationDegrees);
        Assert.Equal("0°", app.RotationText);
        Assert.Single(mfg.FrontApplications);
        Assert.Empty(mfg.BackApplications);
        Assert.Contains("PNG", app.OriginalSummary);
        Assert.Contains("2.15 MB", app.OriginalSummary);
        Assert.Single(mfg.Originals);
        var preview = Assert.Single(mfg.Previews);
        Assert.Contains("Frente", preview.KindLabel);
        Assert.Equal("245 KB", preview.SizeText);
        Assert.Equal("1200 × 1400 px", preview.DimensionsPxText);

        // User cancels save dialog -> zero download calls.
        interactions.NextSelection = null;
        await mfg.DownloadArtifactAsync(mfg.Originals[0]);
        Assert.Empty(fake.DownloadLinkCalls);
        Assert.Empty(interactions.SavedFiles);

        // Download from application row succeeds.
        interactions.NextSelection = new ArtifactSaveSelection(@"C:\exports\jam-original.png", AllowOverwrite: true);
        mfg.DownloadArtifactCommand.Execute(app);
        await WaitUntilAsync(() => !mfg.IsDownloading && interactions.SavedFiles.Count == 1);
        Assert.Contains("jam-original.png", mfg.StatusMessage);
        Assert.Empty(mfg.ErrorMessage);
        Assert.Equal(FakeMediaDownloader.MinimalValidPng, interactions.SavedFiles[0].Content);

        // Expired link error maps cleanly.
        downloader.DownloadHandler = (_, _) => throw new ApiException("HTTP_403", 403);
        await mfg.DownloadArtifactAsync(preview);
        Assert.Contains("venció", mfg.ErrorMessage);
        Assert.Empty(mfg.StatusMessage);

        // File save IO error maps cleanly.
        downloader.DownloadHandler = null;
        interactions.SaveException = new IOException("Disco lleno.");
        await mfg.DownloadArtifactAsync(preview);
        Assert.Contains("No se pudo guardar", mfg.ErrorMessage);
        interactions.SaveException = null;

        // Back command returns to OrderDetailViewModel without losing it.
        mfg.BackCommand.Execute(null);
        Assert.Same(detail, workspace.ActiveView);
    }

    [Fact]
    public async Task ManufacturingCancelsActiveDownloadAndSessionLogoutBlocksLateWrites()
    {
        var downloadBlocker = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var downloadCancelled = false;
        var fake = new FakeOrdersClient();
        var downloader = new BlockingMediaDownloader(async (_, _, token) =>
        {
            token.Register(() =>
            {
                downloadCancelled = true;
                downloadBlocker.TrySetCanceled(token);
            });
            return await downloadBlocker.Task;
        });
        var interactions = new FakeOrderArtifactInteractionService
        {
            NextSelection = new ArtifactSaveSelection(@"C:\exports\cancel-me.png", AllowOverwrite: true)
        };
        var service = new OrdersService(fake, downloader);

        using var workspace = new OrdersWorkspaceViewModel(service, interactions);
        var order = FakeOrdersClient.CreateSamplePickupDetail();
        await workspace.OpenLineManufacturingAsync(order, order.Lines[0]);
        var mfg = Assert.IsType<OrderLineManufacturingViewModel>(workspace.ActiveView);

        // User cancels active download via CancelDownloadCommand.
        var downloadTask = mfg.DownloadArtifactAsync(mfg.Originals[0]);
        await WaitUntilAsync(() => mfg.IsDownloading);
        Assert.True(mfg.CancelDownloadCommand.CanExecute(null));
        mfg.CancelDownloadCommand.Execute(null);
        await downloadTask;

        Assert.True(downloadCancelled);
        Assert.Equal("Descarga cancelada.", mfg.StatusMessage);
        Assert.Empty(interactions.SavedFiles);

        // Logout during active download cancels immediately and returns to list.
        downloadBlocker = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        downloadCancelled = false;
        var secondDownload = mfg.DownloadArtifactAsync(mfg.Originals[0]);
        await WaitUntilAsync(() => mfg.IsDownloading);

        workspace.OnSessionEnded();
        await secondDownload;

        Assert.True(downloadCancelled);
        Assert.Same(workspace.List, workspace.ActiveView);
        Assert.Empty(interactions.SavedFiles);
    }

    [Fact]
    public async Task ManufacturingHandlesLoadErrorsAndFormatsHelpers()
    {
        var fake = new FakeOrdersClient
        {
            GetLineManufacturingAsyncHandler = (_, _, _) => throw new ApiException("NOT_FOUND", 404)
        };
        var service = new OrdersService(fake, new FakeMediaDownloader());
        var order = FakeOrdersClient.CreateSamplePickupDetail();
        using var mfg = new OrderLineManufacturingViewModel(service, order.OrderId, order.Folio, order.Lines[0],
            new FakeOrderArtifactInteractionService());

        await mfg.LoadAsync();
        Assert.False(mfg.HasManufacturing);
        Assert.Contains("información de fabricación", mfg.ErrorMessage);

        Assert.Equal("Espalda", OrderManufacturingApplicationRowViewModel.FormatFace(ManufacturingFace.Back));
        Assert.Equal("CUSTOM", OrderManufacturingApplicationRowViewModel.FormatFace("CUSTOM"));
        Assert.Equal("JPEG", OrderManufacturingApplicationRowViewModel.FormatMime("image/jpeg"));
        Assert.Equal("512 B", OrderManufacturingApplicationRowViewModel.FormatBytes(512));

        Assert.Contains("venció", OrdersErrorMessages.For(new ApiException("ARTIFACT_LINK_EXPIRED", 410), OrdersOperation.DownloadArtifact));
        Assert.Contains("tamaño máximo", OrdersErrorMessages.For(new ApiException("PAYLOAD_TOO_LARGE", 413), OrdersOperation.DownloadArtifact));
        Assert.Contains("venció", OrdersErrorMessages.For(new ApiException("HTTP_410", 410), OrdersOperation.DownloadArtifact));
        Assert.Contains("tamaño máximo", OrdersErrorMessages.For(new ApiException("HTTP_413", 413), OrdersOperation.DownloadArtifact));
        Assert.Contains("archivo de fabricación", OrdersErrorMessages.For(new ApiException("NOT_FOUND", 404), OrdersOperation.DownloadArtifact));

        // Cover fallback formatting when Original metadata is absent.
        var orphanApp = new OrderManufacturingApplicationRowViewModel(
            new OrderManufacturingApplication(
                FakeOrdersClient.ApplicationId,
                ManufacturingFace.Back,
                "espalda",
                10m,
                20m,
                100m,
                100m,
                FakeOrdersClient.OriginalArtifactId),
            Original: null);
        Assert.Equal("Original sin información", orphanApp.OriginalSummary);
        var orphanArtifact = orphanApp.ToArtifactRow();
        Assert.Equal("—", orphanArtifact.DimensionsPxText);
        Assert.Equal("—", orphanArtifact.SizeText);
        Assert.Equal("application/octet-stream", orphanArtifact.FormatLabel);

        // ArgumentException during load and unsafe destination path from dialog.
        fake.GetLineManufacturingAsyncHandler = (_, _, _) => throw new ArgumentException("Línea inválida.");
        await mfg.LoadAsync();
        Assert.Equal("Línea inválida.", mfg.ErrorMessage);

        var interactions = new FakeOrderArtifactInteractionService
        {
            NextSelection = new ArtifactSaveSelection("relative/path.png", AllowOverwrite: true)
        };
        using var mfgDownloadErrors = new OrderLineManufacturingViewModel(
            service, order.OrderId, order.Folio, order.Lines[0], interactions);
        await mfgDownloadErrors.DownloadArtifactAsync(orphanArtifact);
        Assert.Contains("ruta absoluta", mfgDownloadErrors.ErrorMessage);

        interactions.PickException = new ArgumentException("Selección rechazada.");
        await mfgDownloadErrors.DownloadArtifactAsync(orphanArtifact);
        Assert.Equal("Selección rechazada.", mfgDownloadErrors.ErrorMessage);

        // Ignored command parameter and disposed guards.
        mfgDownloadErrors.DownloadArtifactCommand.Execute("ignored");
        mfgDownloadErrors.Dispose();
        mfgDownloadErrors.Dispose();
        await mfgDownloadErrors.LoadAsync();
        await mfgDownloadErrors.DownloadArtifactAsync(orphanArtifact);
    }

    [Fact]
    public async Task ManufacturingPreservesRotatedPlacementCenterDimensionsAndSchematicFaceSplit()
    {
        var backAppId = Guid.NewGuid();
        var rotatedFront = new OrderManufacturingApplication(
            FakeOrdersClient.ApplicationId,
            ManufacturingFace.Front,
            "front-lower",
            190m,
            370m,
            120m,
            90m,
            FakeOrdersClient.OriginalArtifactId,
            12.5m);
        var rotatedBack = new OrderManufacturingApplication(
            backAppId,
            ManufacturingFace.Back,
            "back-large",
            125m,
            150m,
            250m,
            300m,
            FakeOrdersClient.OriginalArtifactId,
            -15m);

        var manifest = FakeOrdersClient.CreateSampleManufacturing() with
        {
            Applications = [rotatedFront, rotatedBack]
        };
        var fake = new FakeOrdersClient
        {
            GetLineManufacturingAsyncHandler = (_, _, _) => Task.FromResult(manifest)
        };
        var service = new OrdersService(fake, new FakeMediaDownloader());
        var order = FakeOrdersClient.CreateSamplePickupDetail();
        using var mfg = new OrderLineManufacturingViewModel(service, order.OrderId, order.Folio, order.Lines[0],
            new FakeOrderArtifactInteractionService());

        await mfg.LoadAsync();

        Assert.Equal(2, mfg.Applications.Count);
        Assert.Single(mfg.FrontApplications);
        Assert.Single(mfg.BackApplications);

        var frontRow = mfg.Applications[0];
        Assert.Equal("Frente", frontRow.FaceLabel);
        Assert.Equal("front-lower", frontRow.ZoneCode);
        Assert.Equal(250m, frontRow.CenterXMm);
        Assert.Equal(415m, frontRow.CenterYMm);
        Assert.Equal("X: 190 mm · Y: 370 mm", frontRow.PositionMmText);
        Assert.Equal("Centro: X 250 · Y 415 mm", frontRow.CenterMmText);
        Assert.Equal("120 × 90 mm", frontRow.DimensionsMmText);
        Assert.Equal("12 × 9 cm", frontRow.DimensionsCmText);
        Assert.Equal(12.5m, frontRow.RotationDegrees);
        Assert.Equal("12.5°", frontRow.RotationText);

        var backRow = mfg.Applications[1];
        Assert.Equal("Espalda", backRow.FaceLabel);
        Assert.Equal("back-large", backRow.ZoneCode);
        Assert.Equal(250m, backRow.CenterXMm);
        Assert.Equal(300m, backRow.CenterYMm);
        Assert.Equal("-15°", backRow.RotationText);

        Assert.Contains("esquemática", mfg.SchematicDisclaimer);
        Assert.Contains("fotomontaje", mfg.PreviewsSchematicNote);
        var bounds = ClusterJAM.Desktop.App.Views.Orders.ManufacturingFaceDiagram.ComputePlaneBounds([rotatedFront]);
        Assert.Equal((500.0, 700.0), bounds);
        var expanded = ClusterJAM.Desktop.App.Views.Orders.ManufacturingFaceDiagram.ComputePlaneBounds(
            [rotatedFront with { XMm = 450m, WidthMm = 150m, YMm = 600m, HeightMm = 200m }]);
        Assert.Equal((600.0, 800.0), expanded);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (condition())
            {
                return;
            }
            await Task.Delay(10);
        }
    }

    private sealed class FakeOrderArtifactInteractionService : IOrderArtifactInteractionService
    {
        public ArtifactSaveSelection? NextSelection
        {
            get; set;
        }

        public Exception? PickException
        {
            get; set;
        }

        public Exception? SaveException
        {
            get; set;
        }

        public List<(string Path, byte[] Content, bool AllowOverwrite)> SavedFiles { get; } = [];

        public ArtifactSaveSelection? PickSaveDestination(string suggestedFileName, string mimeType)
        {
            if (PickException is not null)
            {
                throw PickException;
            }
            return NextSelection;
        }

        public Task SaveFileAsync(
            string destinationPath,
            byte[] content,
            bool allowOverwrite,
            CancellationToken cancellationToken = default)
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }
            SavedFiles.Add((destinationPath, content, allowOverwrite));
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingMediaDownloader(
        Func<Uri, int, CancellationToken, Task<byte[]>> handler) : ClusterJAM.Desktop.Business.Common.IMediaDownloader
    {
        public Task<byte[]> DownloadAsync(Uri uri, int maxBytes, CancellationToken cancellationToken = default) =>
            handler(uri, maxBytes, cancellationToken);
    }
}
