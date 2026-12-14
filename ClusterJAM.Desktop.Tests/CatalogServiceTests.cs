using System.Buffers.Binary;
using ClusterJAM.Desktop.App.ViewModels.Catalog;
using ClusterJAM.Desktop.Business.Catalog;
using ClusterJAM.Desktop.Business.Errors;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class CatalogServiceTests
{
    [Theory]
    [InlineData("0.01", true, 1)]
    [InlineData("249.50", true, 24950)]
    [InlineData("100000", true, 10_000_000)]
    [InlineData("100000.00", true, 10_000_000)]
    [InlineData("0", false, 0)]
    [InlineData("-10", false, 0)]
    [InlineData("100000.01", false, 0)]
    [InlineData("19.999", false, 0)]
    [InlineData("abc", false, 0)]
    public void MxnToCentsConversionUsesExactDecimalArithmetic(string input, bool expectedValid, long expectedCents)
    {
        var valid = CatalogValidation.TryParseMxnToCents(input, out var cents, out var error);
        Assert.Equal(expectedValid, valid);
        Assert.Equal(expectedCents, cents);
        Assert.Equal(expectedValid, error is null);
        if (expectedValid)
        {
            Assert.NotEmpty(CatalogValidation.FormatCentsAsMxnInput(cents));
        }
    }

    [Theory]
    [InlineData("CORE-BLK-M", true)]
    [InlineData("A", true)]
    [InlineData("SKU_1.2-3", true)]
    [InlineData("core-blk-m", false)]
    [InlineData("-BAD", false)]
    [InlineData("WITH SPACE", false)]
    [InlineData("", false)]
    public void VariantSkuValidationEnforcesContractPattern(string sku, bool expectedValid)
    {
        if (expectedValid)
        {
            Assert.Equal(sku, CatalogValidation.VariantSku(sku));
        }
        else
        {
            Assert.Throws<ArgumentException>(() => CatalogValidation.VariantSku(sku));
        }
    }

    [Theory]
    [InlineData(CatalogStatus.Draft, CatalogStatus.Draft, true)]
    [InlineData(CatalogStatus.Draft, CatalogStatus.Published, true)]
    [InlineData(CatalogStatus.Draft, CatalogStatus.Retired, true)]
    [InlineData(CatalogStatus.Published, CatalogStatus.Retired, true)]
    [InlineData(CatalogStatus.Retired, CatalogStatus.Published, true)]
    [InlineData(CatalogStatus.Published, CatalogStatus.Draft, false)]
    [InlineData(CatalogStatus.Retired, CatalogStatus.Draft, false)]
    public void StatusTransitionsPreventReturningToDraft(CatalogStatus current, CatalogStatus next, bool allowed)
    {
        Assert.Equal(allowed, CatalogValidation.IsValidStatusTransition(current, next));
        if (!allowed)
        {
            Assert.Throws<ArgumentException>(() => CatalogValidation.EnsureValidStatusTransition(current, next));
        }
    }

    [Fact]
    public void ProductAndInventoryValidationsRejectControlCharsAndInvalidBounds()
    {
        Assert.Equal("Playera", CatalogValidation.ProductName("  Playera  "));
        Assert.Throws<ArgumentException>(() => CatalogValidation.ProductName("Nombre\ncon salto"));
        Assert.Null(CatalogValidation.ProductDescription(""));
        Assert.Equal("Línea 1\nLínea 2", CatalogValidation.ProductDescription("Línea 1\nLínea 2"));
        Assert.Throws<ArgumentException>(() => CatalogValidation.ProductDescription("Texto\u0007control"));

        Assert.Throws<ArgumentException>(() => CatalogValidation.AdjustmentDelta(0));
        Assert.Throws<ArgumentException>(() => CatalogValidation.AdjustmentDelta(1_000_001));
        Assert.Throws<ArgumentException>(() => CatalogValidation.AdjustmentReason("   "));
        Assert.Throws<ArgumentException>(() => CatalogValidation.AdjustmentReason("Motivo\u200Boculto"));
        Assert.Equal("Conteo físico", CatalogValidation.AdjustmentReason("  Conteo físico  "));
    }

    [Fact]
    public void PhotoValidationParsesPngAndJpegDimensionsAndEnforcesLimits()
    {
        var validPng = CreatePngHeader(800, 600);
        var png = CatalogValidation.ValidatePhoto(validPng, "front.png");
        Assert.Equal("image/png", png.ContentType);
        Assert.Equal(800, png.Width);
        Assert.Equal(600, png.Height);

        var validJpeg = CreateJpegHeader(1200, 900);
        var jpeg = CatalogValidation.ValidatePhoto(validJpeg, "back.jpg");
        Assert.Equal("image/jpeg", jpeg.ContentType);
        Assert.Equal(1200, jpeg.Width);
        Assert.Equal(900, jpeg.Height);

        Assert.Throws<ArgumentException>(() => CatalogValidation.ValidatePhoto([], "empty.png"));
        Assert.Throws<ArgumentException>(() => CatalogValidation.ValidatePhoto([0x01, 0x02, 0x03], "bad.bin"));
        Assert.Throws<ArgumentException>(() => CatalogValidation.ValidatePhoto(CreatePngHeader(9000, 100), "wide.png"));
        Assert.Throws<ArgumentException>(() => CatalogValidation.ValidatePhoto(CreatePngHeader(5000, 4000), "20mp.png"));
        Assert.Throws<ArgumentException>(() =>
            CatalogValidation.ValidatePhoto(new byte[CatalogValidation.MaxPhotoBytes + 1], "huge.png"));
    }

    [Fact]
    public async Task ReferencesAreCachedAcrossConcurrentCallersAndInvalidatedOnDemand()
    {
        var fake = new FakeCatalogClient();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.BeforeReferences = () => release.Task;
        var service = new CatalogService(fake, new FakeMediaDownloader());

        var tasks = Enumerable.Range(0, 6).Select(_ => service.GetReferencesAsync()).ToArray();
        release.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, fake.ReferencesCallCount);
        Assert.All(results, item => Assert.Equal(2, item.Types.Count));

        fake.BeforeReferences = null;
        _ = await service.GetReferencesAsync();
        Assert.Equal(1, fake.ReferencesCallCount);

        service.InvalidateReferencesCache();
        _ = await service.GetReferencesAsync();
        Assert.Equal(2, fake.ReferencesCallCount);
    }

    [Fact]
    public async Task PhotoSlotLifecycleUsesIfNoneMatchForEmptyAndIfMatchForActiveAndRetired()
    {
        var fake = new FakeCatalogClient();
        var downloader = new FakeMediaDownloader();
        var service = new CatalogService(fake, downloader);
        var png = CreatePngHeader(400, 400);

        var emptySlot = await service.GetPhotoSlotAsync(FakeCatalogClient.ProductId, 1, PhotoSide.Front);
        Assert.Equal(PhotoSlotState.Empty, emptySlot.State);

        var created = await service.UploadPhotoAsync(
            FakeCatalogClient.ProductId, 1, PhotoSide.Front, emptySlot, png, "front.png");
        Assert.Equal(PhotoSlotState.Active, created.State);
        Assert.Equal(1, fake.CreatePhotoCallCount);
        Assert.Equal(0, fake.ReplacePhotoCallCount);

        var replaced = await service.UploadPhotoAsync(
            FakeCatalogClient.ProductId, 1, PhotoSide.Front, created, png, "front2.png");
        Assert.Equal(PhotoSlotState.Active, replaced.State);
        Assert.Equal(1, fake.ReplacePhotoCallCount);
        Assert.Equal("\"ph-1\"", fake.LastIfMatch);

        var retired = await service.RetirePhotoAsync(
            FakeCatalogClient.ProductId, 1, PhotoSide.Front, replaced.ETag!);
        Assert.Equal(PhotoSlotState.Retired, retired.State);
        Assert.Equal(1, fake.RetirePhotoCallCount);

        // Re-uploading into a previously retired slot MUST use If-Match (Replace), never If-None-Match: *.
        var reactivated = await service.UploadPhotoAsync(
            FakeCatalogClient.ProductId, 1, PhotoSide.Front, retired, png, "front3.png");
        Assert.Equal(PhotoSlotState.Active, reactivated.State);
        Assert.Equal(1, fake.CreatePhotoCallCount);
        Assert.Equal(2, fake.ReplacePhotoCallCount);
        Assert.Equal("\"ph-retired\"", fake.LastIfMatch);
    }

    [Fact]
    public async Task SignedLinkExpiryCheckAndMediaDownloadRespectTimeProviderAndCap()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var fake = new FakeCatalogClient();
        var downloader = new FakeMediaDownloader();
        var service = new CatalogService(fake, downloader, clock);

        var links = await service.GetPhotoLinksAsync(FakeCatalogClient.ProductId, 1, PhotoSide.Front);
        Assert.False(service.AreLinksExpiringSoon(links));

        clock.Advance(TimeSpan.FromSeconds(51));
        Assert.True(service.AreLinksExpiringSoon(links));

        var bytes = await service.DownloadPhotoBytesAsync(links.ThumbnailUrl);
        Assert.Equal(downloader.Payload, bytes);
        Assert.Equal(CatalogService.MaxSignedImageDownloadBytes, downloader.LastMaxBytes);
    }

    [Fact]
    public void CatalogErrorMessagesMapAllContractStatusesAndFieldLabels()
    {
        Assert.Contains("SKU", CatalogErrorMessages.For(
            new ApiException("CONFLICT", 409), CatalogOperation.CreateVariant));
        Assert.Contains("reservado", CatalogErrorMessages.For(
            new ApiException("CONFLICT", 409), CatalogOperation.AdjustInventory));
        Assert.Contains("borrador", CatalogErrorMessages.For(
            new ApiException("CONFLICT", 409), CatalogOperation.EditProduct));
        Assert.Contains("Recarga", CatalogErrorMessages.For(
            new ApiException("PRECONDITION_FAILED", 412), CatalogOperation.EditProduct));
        Assert.Contains("Actualiza los datos", CatalogErrorMessages.For(
            new ApiException("PRECONDITION_REQUIRED", 428), CatalogOperation.EditProduct));
        Assert.Contains("10 MB", CatalogErrorMessages.For(
            new ApiException("PAYLOAD_TOO_LARGE", 413), CatalogOperation.UploadPhoto));
        Assert.Contains("PNG o JPEG", CatalogErrorMessages.For(
            new ApiException("UNSUPPORTED_MEDIA_TYPE", 415), CatalogOperation.UploadPhoto));
        Assert.Contains("30 segundos", CatalogErrorMessages.For(
            new ApiException("TOO_MANY_REQUESTS", 429, retryAfter: TimeSpan.FromSeconds(30))));
        Assert.Contains("precio", CatalogErrorMessages.FormatFieldError("basePriceCents", "invalid value"));
        Assert.Contains("SKU", CatalogErrorMessages.FormatFieldError("sku", "invalid value"));
    }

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

    private static byte[] CreateJpegHeader(int width, int height)
    {
        var bytes = new byte[20];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xC0; // SOF0
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4, 2), 11);
        bytes[6] = 8; // precision
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(7, 2), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(9, 2), (ushort)width);
        return bytes;
    }

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
