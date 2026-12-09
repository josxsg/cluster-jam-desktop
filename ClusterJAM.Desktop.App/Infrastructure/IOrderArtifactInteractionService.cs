namespace ClusterJAM.Desktop.App.Infrastructure;

public sealed record ArtifactSaveSelection(string DestinationPath, bool AllowOverwrite);

public interface IOrderArtifactInteractionService
{
    ArtifactSaveSelection? PickSaveDestination(string suggestedFileName, string mimeType);

    Task SaveFileAsync(
        string destinationPath,
        byte[] content,
        bool allowOverwrite,
        CancellationToken cancellationToken = default);
}
