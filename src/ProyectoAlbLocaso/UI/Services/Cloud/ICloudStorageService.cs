using FrontUI.Models.Cloud;

namespace FrontUI.Services.Cloud;

public interface ICloudStorageService
{
    Task<IEnumerable<CloudFolder>> GetFoldersAsync(Guid connectionId,string? parentFolderId = null );
    Task<IEnumerable<CloudFile>> GetMediaFilesAsync(Guid connectionId,string? parentFolderId = null
);
    Task<AlbumImportResult> ImportFolderAsync(Guid connectionId, string folderId, CancellationToken cancellationToken);
}

public record AlbumImportResult(string FolderName, int ImageCount, string PhotoMetadataJson);
