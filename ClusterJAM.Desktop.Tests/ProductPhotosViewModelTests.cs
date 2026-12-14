using System.Buffers.Binary;
using System.Windows.Media.Imaging;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

[Collection("WpfUi")]
public sealed class ProductPhotosViewModelTests(WpfUiFixture wpf)
{
    [Fact]
    public Task ColorOptionsOnlyIncludeColorsUsedByProductVariantsAndLoadInitialSlots() => wpf.RunAsync(async () =>
    {
        var fake = new FakeCatalogClient
        {
            TrackPhotosBySlot = true,
            References = new CatalogReferences(
                [new CatalogTypeRef(1, "Playera")],
                [new CatalogSizeRef(1, "S", 1)],
                [
                    new CatalogColorRef(1, "Azul", "#1D4ED8"),
                    new CatalogColorRef(2, "Negro", "#111111"),
                    new CatalogColorRef(3, "Rojo", "#DC2626")
                ]),
            ListVariantsHandler = (productId, _, _) => new PagedResult<CatalogVariant>(
                [new CatalogVariant(FakeCatalogClient.VariantId, productId, 1, 2, "CORE-S-BLK", 24950, "MXN", CatalogStatus.Published)],
                null)
        };
        fake.PhotosBySlot[(FakeCatalogClient.ProductId, 2, PhotoSide.Front)] = new VersionedResource<ProductPhoto>(
            new ProductPhoto(FakeCatalogClient.PhotoId, FakeCatalogClient.ProductId, 2, PhotoSide.Front, true),
            "\"ph-front-1\"");

        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var service = new CatalogService(fake, downloader);
        var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        var interactions = new FakePhotoInteractionService();
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants, interactions);

        await vm.EnsureInitializedAsync();

        // Only Negro has a variant; unrelated reference colors must not be offered.
        Assert.Single(vm.Colors);
        Assert.Equal(2, vm.Colors[0].ColorId);
        Assert.True(vm.Colors[0].UsedByVariants);
        Assert.Equal("Negro", vm.Colors[0].DisplayLabel);
        Assert.Equal(2, vm.SelectedColor?.ColorId);

        // FRONT is active with decoded thumbnail; BACK is empty (404) and never requests signed links.
        Assert.Equal(PhotoSlotState.Active, vm.FrontSlot.State);
        Assert.True(vm.FrontSlot.HasThumbnail);
        Assert.NotNull(vm.FrontSlot.ThumbnailImage);
        Assert.True(vm.FrontSlot.CanRetire);
        Assert.True(vm.FrontSlot.CanViewFull);

        Assert.Equal(PhotoSlotState.Empty, vm.BackSlot.State);
        Assert.False(vm.BackSlot.HasThumbnail);
        Assert.False(vm.BackSlot.CanRetire);
        Assert.False(vm.BackSlot.CanViewFull);
        Assert.Equal(1, fake.CreatePhotoLinksCallCount);
    });

    [Fact]
    public Task NoVariantsDisablesPhotoActionsAndAddingAColorMakesItAvailable() => wpf.RunAsync(async () =>
    {
        var fake = new FakeCatalogClient
        {
            TrackPhotosBySlot = true,
            ListVariantsHandler = (_, _, _) => new PagedResult<CatalogVariant>([], null)
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants,
            new FakePhotoInteractionService());

        await vm.EnsureInitializedAsync();

        Assert.Empty(vm.Colors);
        Assert.Null(vm.SelectedColor);
        Assert.True(vm.HasNoColors);
        Assert.False(vm.FrontSlot.UploadCommand.CanExecute(null));
        Assert.False(vm.BackSlot.UploadCommand.CanExecute(null));

        fake.ListVariantsHandler = (productId, _, _) => new PagedResult<CatalogVariant>(
            [new CatalogVariant(FakeCatalogClient.VariantId, productId, 1, 1, "CORE-S-BLK", 24950, "MXN", CatalogStatus.Draft)], null);
        await variants.LoadInitialAsync();

        Assert.Single(vm.Colors);
        Assert.Equal(1, vm.SelectedColor?.ColorId);
        Assert.True(vm.FrontSlot.UploadCommand.CanExecute(null));

        fake.ListVariantsHandler = (_, _, _) => new PagedResult<CatalogVariant>([], null);
        await variants.LoadInitialAsync();

        Assert.Null(vm.SelectedColor);
        Assert.False(vm.FrontSlot.UploadCommand.CanExecute(null));
        Assert.False(vm.BackSlot.UploadCommand.CanExecute(null));
    });

    [Fact]
    public Task PhotoColorsIncludeVariantsFromLaterPages() => wpf.RunAsync(async () =>
    {
        var cursor = Guid.NewGuid();
        var fake = new FakeCatalogClient
        {
            TrackPhotosBySlot = true,
            ListVariantsHandler = (productId, _, after) => new PagedResult<CatalogVariant>(
                after is null ? [] : [new CatalogVariant(FakeCatalogClient.VariantId, productId, 1, 1,
                    "CORE-S-BLK", 24950, "MXN", CatalogStatus.Draft)], after is null ? cursor : null)
        };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        using var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants,
            new FakePhotoInteractionService());

        await vm.EnsureInitializedAsync();

        Assert.Single(vm.Colors);
        Assert.Equal(1, vm.SelectedColor?.ColorId);
        Assert.False(variants.HasMorePages);
    });

    [Fact]
    public Task SlotLifecycleHandlesEmptyCreateReplaceRetireAndReactivateWithCorrectPreconditions() => wpf.RunAsync(async () =>
    {
        var fake = new FakeCatalogClient { TrackPhotosBySlot = true };
        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var service = new CatalogService(fake, downloader);
        var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        var interactions = new FakePhotoInteractionService
        {
            NextSelection = new PhotoFileSelection("front.png", FakeMediaDownloader.MinimalValidPng),
            ConfirmRetireResult = false
        };
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants, interactions);

        await vm.EnsureInitializedAsync();
        var front = vm.FrontSlot;
        Assert.Equal(PhotoSlotState.Empty, front.State);
        Assert.Equal("Subir foto", front.UploadButtonLabel);

        // 1. Empty -> Create (If-None-Match: *)
        await front.UploadCommand.ExecuteAsync();
        Assert.Equal(PhotoSlotState.Active, front.State);
        Assert.Equal(1, fake.CreatePhotoCallCount);
        Assert.Equal(0, fake.ReplacePhotoCallCount);
        Assert.Equal("\"ph-front-1\"", front.ETag);
        Assert.Equal("Reemplazar foto", front.UploadButtonLabel);
        Assert.True(front.HasThumbnail);
        Assert.Contains("cargada", front.SuccessMessage);

        // 2. Active -> Replace (If-Match)
        await front.UploadCommand.ExecuteAsync();
        Assert.Equal(1, fake.CreatePhotoCallCount);
        Assert.Equal(1, fake.ReplacePhotoCallCount);
        Assert.Equal("\"ph-front-1\"", fake.LastIfMatch);
        Assert.Equal("\"ph-2\"", front.ETag);

        // 3. Retire cancelled -> no HTTP call
        await front.RetireCommand.ExecuteAsync();
        Assert.Equal(0, fake.RetirePhotoCallCount);
        Assert.Equal(PhotoSlotState.Active, front.State);

        // 4. Retire confirmed -> Retired state keeps ETag, clears thumbnail, disables retire/view
        interactions.ConfirmRetireResult = true;
        await front.RetireCommand.ExecuteAsync();
        Assert.Equal(1, fake.RetirePhotoCallCount);
        Assert.Equal("\"ph-2\"", fake.LastIfMatch);
        Assert.Equal(PhotoSlotState.Retired, front.State);
        Assert.Equal("\"ph-retired\"", front.ETag);
        Assert.False(front.HasThumbnail);
        Assert.False(front.CanRetire);
        Assert.False(front.CanViewFull);

        // 5. Re-upload into Retired slot MUST call Replace (If-Match), never Create (If-None-Match: *)
        await front.UploadCommand.ExecuteAsync();
        Assert.Equal(1, fake.CreatePhotoCallCount);
        Assert.Equal(2, fake.ReplacePhotoCallCount);
        Assert.Equal("\"ph-retired\"", fake.LastIfMatch);
        Assert.Equal(PhotoSlotState.Active, front.State);
        Assert.True(front.HasThumbnail);
    });

    [Fact]
    public Task LocalValidationBlocksInvalidFormatOversizeAndExcessiveDimensionsWithoutHttpCalls() => wpf.RunAsync(async () =>
    {
        var fake = new FakeCatalogClient { TrackPhotosBySlot = true };
        var service = new CatalogService(fake, new FakeMediaDownloader());
        var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        var interactions = new FakePhotoInteractionService();
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants, interactions);

        await vm.EnsureInitializedAsync();

        // Unsupported signature
        interactions.NextSelection = new PhotoFileSelection("notes.txt", [0x01, 0x02, 0x03, 0x04]);
        await vm.FrontSlot.UploadCommand.ExecuteAsync();
        Assert.Contains("PNG o JPEG", vm.FrontSlot.ErrorMessage);
        Assert.True(vm.FrontSlot.ShowGeneralError);
        Assert.Equal(0, fake.CreatePhotoCallCount);

        // Dimensions > 8192 px
        interactions.NextSelection = new PhotoFileSelection("wide.png", CreatePngHeader(9000, 100));
        await vm.FrontSlot.UploadCommand.ExecuteAsync();
        Assert.Contains("8192", vm.FrontSlot.ErrorMessage);
        Assert.Equal(0, fake.CreatePhotoCallCount);

        // Total megapixels > 16 MP
        interactions.NextSelection = new PhotoFileSelection("huge.png", CreatePngHeader(5000, 4000));
        await vm.FrontSlot.UploadCommand.ExecuteAsync();
        Assert.Contains("16", vm.FrontSlot.ErrorMessage);
        Assert.Equal(0, fake.CreatePhotoCallCount);
    });

    [Fact]
    public Task ViewFullImageRefreshesExpiringSignedLinksAndRetriesOnceOn403() => wpf.RunAsync(async () =>
    {
        var start = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var fake = new FakeCatalogClient
        {
            TrackPhotosBySlot = true,
            CreatePhotoLinksHandler = (_, _, _) => new PhotoLinks(
                new Uri($"https://demo.supabase.co/storage/v1/object/sign/catalog-photos/full-{clock.GetUtcNow().ToUnixTimeSeconds()}.png"),
                new Uri($"https://demo.supabase.co/storage/v1/object/sign/catalog-photos/thumb-{clock.GetUtcNow().ToUnixTimeSeconds()}.png"),
                clock.GetUtcNow().AddSeconds(60))
        };
        fake.PhotosBySlot[(FakeCatalogClient.ProductId, 1, PhotoSide.Front)] = new VersionedResource<ProductPhoto>(
            new ProductPhoto(FakeCatalogClient.PhotoId, FakeCatalogClient.ProductId, 1, PhotoSide.Front, true),
            "\"ph-front-1\"");

        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var service = new CatalogService(fake, downloader, clock);
        var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        var interactions = new FakePhotoInteractionService();
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants, interactions);

        await vm.EnsureInitializedAsync();
        Assert.Equal(1, fake.CreatePhotoLinksCallCount);

        // Fresh links (< 50s elapsed): reuses cached signed URL without issuing a new POST /links.
        await vm.FrontSlot.ViewFullImageCommand.ExecuteAsync();
        Assert.Equal(1, fake.CreatePhotoLinksCallCount);
        Assert.Single(interactions.ShownImages);

        // Advance past 50s (within 10s expiry window of 60s TTL): automatically requests new links.
        clock.Advance(TimeSpan.FromSeconds(52));
        await vm.FrontSlot.ViewFullImageCommand.ExecuteAsync();
        Assert.Equal(2, fake.CreatePhotoLinksCallCount);
        Assert.Equal(2, interactions.ShownImages.Count);

        // Simulate 403 expired URL right at download time: retries once with fresh links.
        var failedOnce = false;
        downloader.DownloadHandler = (_, _) =>
        {
            if (!failedOnce)
            {
                failedOnce = true;
                throw new ApiException("FORBIDDEN", 403);
            }
            return FakeMediaDownloader.MinimalValidPng;
        };
        await vm.FrontSlot.ViewFullImageCommand.ExecuteAsync();
        Assert.Equal(3, fake.CreatePhotoLinksCallCount);
        Assert.Equal(3, interactions.ShownImages.Count);
        Assert.Empty(vm.FrontSlot.ErrorMessage);
    });

    [Fact]
    public Task PreconditionConflict412ShowsStaleBannerAndReloadRestoresLatestEtag() => wpf.RunAsync(async () =>
    {
        var fake = new FakeCatalogClient { TrackPhotosBySlot = true };
        fake.PhotosBySlot[(FakeCatalogClient.ProductId, 1, PhotoSide.Front)] = new VersionedResource<ProductPhoto>(
            new ProductPhoto(FakeCatalogClient.PhotoId, FakeCatalogClient.ProductId, 1, PhotoSide.Front, true),
            "\"ph-v1\"");
        fake.ReplacePhotoHandler = (_, _, _, _) => throw new ApiException("PRECONDITION_FAILED", 412);

        var downloader = new FakeMediaDownloader { Payload = FakeMediaDownloader.MinimalValidPng };
        var service = new CatalogService(fake, downloader);
        var variants = new ProductVariantsViewModel(service, FakeCatalogClient.ProductId, fake.References);
        var interactions = new FakePhotoInteractionService
        {
            NextSelection = new PhotoFileSelection("updated.png", FakeMediaDownloader.MinimalValidPng)
        };
        using var vm = new ProductPhotosViewModel(service, FakeCatalogClient.ProductId, fake.References, variants, interactions);

        await vm.EnsureInitializedAsync();
        await vm.FrontSlot.UploadCommand.ExecuteAsync();

        Assert.True(vm.FrontSlot.IsStaleConflict);
        Assert.False(vm.FrontSlot.ShowGeneralError);
        Assert.Contains("Recarga", vm.FrontSlot.ErrorMessage);

        // Backend advanced ETag in the meantime; Reload clears stale banner and loads fresh ETag.
        fake.PhotosBySlot[(FakeCatalogClient.ProductId, 1, PhotoSide.Front)] = new VersionedResource<ProductPhoto>(
            new ProductPhoto(FakeCatalogClient.PhotoId, FakeCatalogClient.ProductId, 1, PhotoSide.Front, true),
            "\"ph-v2\"");
        await vm.FrontSlot.ReloadCommand.ExecuteAsync();

        Assert.False(vm.FrontSlot.IsStaleConflict);
        Assert.Empty(vm.FrontSlot.ErrorMessage);
        Assert.Equal("\"ph-v2\"", vm.FrontSlot.ETag);
    });

    private static byte[] CreatePngHeader(int width, int height)
    {
        var bytes = new byte[32];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        sig.CopyTo(bytes, 0);
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private sealed class FakePhotoInteractionService : IPhotoInteractionService
    {
        public PhotoFileSelection? NextSelection
        {
            get; set;
        }

        public bool ConfirmRetireResult { get; set; } = true;

        public List<(string Title, BitmapSource Image)> ShownImages { get; } = [];

        public PhotoFileSelection? PickImageFile() => NextSelection;

        public bool ConfirmRetirePhoto(string sideLabel, string colorName) => ConfirmRetireResult;

        public void ShowFullImage(string title, BitmapSource image) => ShownImages.Add((title, image));
    }

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
