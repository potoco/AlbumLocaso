using FrontUI.Models.Cloud;
namespace FrontUI.Services.Cloud.Google;
public class GoogleOAuthService
{
    private readonly ICloudConnectionStore _connectionStore;

    public GoogleOAuthService(ICloudConnectionStore connectionStore)
    {
        _connectionStore = connectionStore;
    }

    public async Task<Guid> AcceptAuthorizationAsync(
        string userId,
        string accessToken,TimeSpan? expiresIn,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var connection = new CloudConnection
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Provider = "Google",
            AccessToken = accessToken,
            ExpiresAt = DateTimeOffset.UtcNow.Add(expiresIn ?? TimeSpan.FromMinutes(60))
        };
        await _connectionStore.SaveAsync(connection);
        return connection.Id;
    }
}


