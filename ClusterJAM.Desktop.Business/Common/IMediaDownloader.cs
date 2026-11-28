namespace ClusterJAM.Desktop.Business.Common;

public interface IMediaDownloader
{
    Task<byte[]> DownloadAsync(Uri uri, int maxBytes, CancellationToken cancellationToken = default);
}
