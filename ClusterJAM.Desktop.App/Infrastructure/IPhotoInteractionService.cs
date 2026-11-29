using System.Windows.Media.Imaging;

namespace ClusterJAM.Desktop.App.Infrastructure;

public sealed record PhotoFileSelection(string FileName, byte[] Content);

public interface IPhotoInteractionService
{
    PhotoFileSelection? PickImageFile();
    bool ConfirmRetirePhoto(string sideLabel, string colorName);
    void ShowFullImage(string title, BitmapSource image);
}
