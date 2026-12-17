using FrontUI.Models.Cloud;

namespace FrontUI.Services.Cloud;

public interface ICloudStorageService
{
    Task<IEnumerable<CloudFolder>> GetFoldersAsync(Guid connectionId,string? parentFolderId = null );
    Task<IEnumerable<CloudFile>> GetMediaFilesAsync(Guid connectionId,string? parentFolderId = null
);
}
