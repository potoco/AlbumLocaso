using FrontUI.Models.Cloud;

namespace FrontUI.Services.Cloud;

public interface ICloudConnectionStore
{
    Task<CloudConnection?> GetAsync(Guid connectionId,string userId);

    Task SaveAsync(CloudConnection connection);
}
