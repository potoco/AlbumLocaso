using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using System.Security.Claims;
using FrontUI.Models.Cloud;

namespace FrontUI.Services.Cloud.Google;



public class GoogleOAuthService
{
    private readonly ICloudConnectionStore _connectionStore;

    public GoogleOAuthService(
        ICloudConnectionStore connectionStore)
    {
        _connectionStore = connectionStore;
    }

    public async Task<Guid> AcceptAuthorizationAsync(
        string accessToken,
        TimeSpan? expiresIn,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connection = new CloudConnection
        {
            Id = Guid.NewGuid(),

            Provider = "Google",

            AccessToken = accessToken,

            ExpiresAt = DateTimeOffset.UtcNow.Add(
                expiresIn ?? TimeSpan.FromMinutes(60))
        };

        await _connectionStore.SaveAsync(connection);

        return connection.Id;
    }
}


//public class GoogleOAuthService
//{
//public async Task AcceptAuthorizationAsync(
//    string accessToken,
//    TimeSpan? expiresIn,
//    CancellationToken cancellationToken)
//{

//    using var driveService = new DriveService(
//        new BaseClientService.Initializer
//        {
//            HttpClientInitializer =
//                GoogleCredential.FromAccessToken(accessToken),

//            ApplicationName = "FrontUI"
//        });

//    var request = driveService.Files.List();

//    request.Q =
//        "mimeType = 'application/vnd.google-apps.folder' " +
//        "and 'root' in parents " +
//        "and trashed = false";

//    request.Fields = "files(id, name)";
//    request.PageSize = 1;

//    await request.ExecuteAsync(cancellationToken);
//}
//}
