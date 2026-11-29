using System.IO;
using System.Windows.Media.Imaging;

namespace ClusterJAM.Desktop.App.Infrastructure;

public static class BitmapImageDecoder
{
    public static BitmapSource? Decode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is NotSupportedException or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
