using System.IO;
using ClusterJAM.Desktop.Business.Orders;
using Microsoft.Win32;

namespace ClusterJAM.Desktop.App.Infrastructure;

public sealed class WpfOrderArtifactInteractionService : IOrderArtifactInteractionService
{
    public ArtifactSaveSelection? PickSaveDestination(string suggestedFileName, string mimeType)
    {
        var extension = ArtifactFileNameSanitizer.ExtensionForMimeType(mimeType);
        var filter = extension switch
        {
            ".png" => "Imagen PNG (*.png)|*.png|Todos los archivos (*.*)|*.*",
            ".jpg" => "Imagen JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg|Todos los archivos (*.*)|*.*",
            _ => "Todos los archivos (*.*)|*.*"
        };

        var dialog = new SaveFileDialog
        {
            Title = "Guardar archivo de fabricación",
            FileName = suggestedFileName,
            DefaultExt = extension,
            Filter = filter,
            AddExtension = true,
            OverwritePrompt = true,
            ValidateNames = true
        };

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        return new ArtifactSaveSelection(dialog.FileName, AllowOverwrite: true);
    }

    public Task SaveFileAsync(
        string destinationPath,
        byte[] content,
        bool allowOverwrite,
        CancellationToken cancellationToken = default) =>
        WriteAtomicallyAsync(destinationPath, content, allowOverwrite, cancellationToken);

    public static async Task WriteAtomicallyAsync(
        string destinationPath,
        byte[] content,
        bool allowOverwrite,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var safePath = ArtifactFileNameSanitizer.ValidateDestinationPath(destinationPath);
        var directory = Path.GetDirectoryName(safePath)
            ?? throw new ArgumentException("La carpeta de destino no es válida.", nameof(destinationPath));

        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException("La carpeta de destino seleccionada no existe.");
        }

        if (!allowOverwrite && File.Exists(safePath))
        {
            throw new IOException("El archivo ya existe y no se sobrescribirá sin confirmación.");
        }

        var tempPath = Path.Combine(directory, $".clusterjam-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 16 * 1024,
                useAsync: true))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!allowOverwrite && File.Exists(safePath))
            {
                throw new IOException("El archivo ya existe y no se sobrescribirá sin confirmación.");
            }

            File.Move(tempPath, safePath, overwrite: allowOverwrite);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // Best-effort temporary file cleanup.
                }
            }
        }
    }
}
