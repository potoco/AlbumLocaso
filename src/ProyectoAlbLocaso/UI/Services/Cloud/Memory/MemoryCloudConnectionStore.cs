
using System.Collections.Concurrent;
using FrontUI.Models.Cloud;

namespace FrontUI.Services.Cloud.Memory;

public class MemoryCloudConnectionStore : ICloudConnectionStore
{
    private readonly ConcurrentDictionary<Guid, CloudConnection>
        _connections = new();

    public Task SaveAsync(CloudConnection connection)
    {
        _connections[connection.Id] = connection;

        return Task.CompletedTask;
    }

    public Task<CloudConnection?> GetAsync(Guid connectionId, string userId)
    {
        _connections.TryGetValue(
            connectionId,
            out var connection
        );
        if (connection?.UserId != userId)
            return Task.FromResult<CloudConnection?>(null);
        return Task.FromResult(connection);
    }
}