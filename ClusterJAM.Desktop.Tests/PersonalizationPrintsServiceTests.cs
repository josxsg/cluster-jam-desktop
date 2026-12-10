using System.Net;
using System.Net.Http;
using ClusterJAM.Desktop.Business.Common;
using ClusterJAM.Desktop.Business.Errors;
using ClusterJAM.Desktop.Business.Personalization;
using ClusterJAM.Desktop.Data.Http;
using Xunit;

namespace ClusterJAM.Desktop.Tests;

public sealed class PersonalizationPrintsServiceTests
{
    [Fact]
    public void ValidationCoversLimitsCursorsPricesNamesAndImageSignatures()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PersonalizationValidation.ValidateLimit(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PersonalizationValidation.ValidateLimit(101));
        PersonalizationValidation.ValidateLimit(20);

        Assert.Null(PersonalizationValidation.NormalizeCursor("   "));
        Assert.Equal("abc", PersonalizationValidation.NormalizeCursor(" abc "));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.NormalizeCursor(new string('x', 257)));

        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateId(Guid.Empty, "id", "estampado"));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateIfMatch("  "));
        Assert.Equal("\"e1\"", PersonalizationValidation.ValidateIfMatch(" \"e1\" "));

        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateName(""));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateName(new string('a', 121)));
        Assert.Equal("Sol", PersonalizationValidation.ValidateName(" Sol "));

        Assert.Null(PersonalizationValidation.NormalizeDescription("   "));
        Assert.Equal("Detalle", PersonalizationValidation.NormalizeDescription(" Detalle "));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.NormalizeDescription(new string('d', 2001)));

        Assert.Throws<ArgumentOutOfRangeException>(() => PersonalizationValidation.ValidateSurchargeCents(-1));
        Assert.Equal(0, PersonalizationValidation.ValidateSurchargeCents(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PersonalizationValidation.ValidateExpectedVersion(0));

        Assert.False(PersonalizationValidation.TryParseSurchargeCents("", out _, out _));
        Assert.False(PersonalizationValidation.TryParseSurchargeCents("-5", out _, out _));
        Assert.False(PersonalizationValidation.TryParseSurchargeCents("12.345", out _, out _));
        Assert.True(PersonalizationValidation.TryParseSurchargeCents("0", out var zeroCents, out _));
        Assert.Equal(0, zeroCents);
        Assert.True(PersonalizationValidation.TryParseSurchargeCents("45,50", out var cents, out _));
        Assert.Equal(4550, cents);

        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateImageUpload("a.png", []));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateImageUpload(
            "big.png", new byte[PersonalizationValidation.MaxUploadBytes + 1]));
        Assert.Throws<ArgumentException>(() => PersonalizationValidation.ValidateImageUpload(
            "fake.png", [0x01, 0x02, 0x03, 0x04]));

        var png = PersonalizationValidation.ValidateImageUpload("", FakePersonalizationPrintsClient.MinimalPngBytes);
        Assert.Equal("image/png", png.ContentType);
        Assert.Equal("estampado.png", png.FileName);
        Assert.Contains("image/png", png.ToString(), StringComparison.Ordinal);

        var jpeg = PersonalizationValidation.ValidateImageUpload(
            "foto.jpg", FakePersonalizationPrintsClient.MinimalJpegHeaderBytes);
        Assert.Equal("image/jpeg", jpeg.ContentType);
        Assert.Equal("foto.jpg", jpeg.FileName);
    }

    [Fact]
    public async Task CreatePrintAndVersionUploadFirstAndRejectUnavailableFiles()
    {
        var fake = new FakePersonalizationPrintsClient();
        var service = new PersonalizationPrintsService(fake);

        var created = await service.CreatePrintAsync(
            "  Luna  ", "  Noche  ", 0, "luna.png", FakePersonalizationPrintsClient.MinimalPngBytes);
        Assert.Equal("Luna", created.Value.Name);

        var version = await service.CreatePrintVersionAsync(
            FakePersonalizationPrintsClient.PrintId, 1, 2500, "luna2.png", FakePersonalizationPrintsClient.MinimalPngBytes);
        Assert.Equal(2, version.Number);
        Assert.Equal(2500, version.SurchargeCents);

        var readVersion = await service.GetPrintVersionAsync(
            FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id);
        Assert.Equal(1, readVersion.Number);

        var thumbMeta = await service.GetThumbnailMetadataAsync(
            FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id);
        Assert.Equal("image/png", thumbMeta.MimeType);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.UpdatePrintAsync(FakePersonalizationPrintsClient.PrintId, "\"e1\""));

        fake.UploadFileHandler = (_, _) => Task.FromResult(
            FakePersonalizationPrintsClient.CreateSampleFile(state: PersonalizationFileState.PendingUpload));
        var notReady = await Assert.ThrowsAsync<ApiException>(() =>
            service.UploadImageAsync("luna.png", FakePersonalizationPrintsClient.MinimalPngBytes));
        Assert.Equal("FILE_NOT_READY", notReady.Code);
    }

    [Fact]
    public async Task ThumbnailDownloadOmitsBearerRetriesOnceOn403AndHandlesFileNotReady()
    {
        var fake = new FakePersonalizationPrintsClient();
        var linkRequests = 0;
        fake.CreateThumbnailLinkHandler = (_, _, _) =>
        {
            linkRequests++;
            return Task.FromResult(new SignedDownloadLink(
                FakePersonalizationPrintsClient.File1Id,
                new Uri($"https://storage.clusterjam.example/t{linkRequests}.png?token=sig-{linkRequests}"),
                DateTimeOffset.UtcNow.AddMinutes(5)));
        };

        var storageCalls = 0;
        var storageHandler = new DelegateHandler((request, _) =>
        {
            Assert.Null(request.Headers.Authorization);
            storageCalls++;
            if (storageCalls == 1)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(FakePersonalizationPrintsClient.MinimalPngBytes)
            });
        });

        using var mediaHttp = new HttpClient(storageHandler);
        var downloader = new SignedMediaHttpClient(mediaHttp);
        var service = new PersonalizationPrintsService(fake, downloader);

        var bytes = await service.TryDownloadThumbnailAsync(
            FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id);

        Assert.Equal(FakePersonalizationPrintsClient.MinimalPngBytes, bytes);
        Assert.Equal(2, linkRequests);
        Assert.Equal(2, storageCalls);

        fake.CreateThumbnailLinkHandler = (_, _, _) => throw new ApiException("FILE_NOT_READY", 409);
        Assert.Null(await service.TryDownloadThumbnailAsync(
            FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id));

        var noDownloaderService = new PersonalizationPrintsService(fake);
        Assert.Null(await noDownloaderService.TryDownloadThumbnailAsync(
            FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id));
    }

    [Fact]
    public async Task ThumbnailDownloadThrowsExpiredWhenRefreshedLinkIsStillExpired()
    {
        var fake = new FakePersonalizationPrintsClient
        {
            CreateThumbnailLinkHandler = (_, _, _) => Task.FromResult(new SignedDownloadLink(
                FakePersonalizationPrintsClient.File1Id,
                new Uri("https://storage.clusterjam.example/expired.png?token=old"),
                DateTimeOffset.UtcNow.AddMinutes(-1)))
        };

        using var mediaHttp = new HttpClient(new DelegateHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        var service = new PersonalizationPrintsService(fake, new SignedMediaHttpClient(mediaHttp));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            service.TryDownloadThumbnailAsync(
                FakePersonalizationPrintsClient.PrintId, FakePersonalizationPrintsClient.Version1Id));
        Assert.Equal("THUMBNAIL_LINK_EXPIRED", error.Code);
    }

    private sealed class DelegateHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}
