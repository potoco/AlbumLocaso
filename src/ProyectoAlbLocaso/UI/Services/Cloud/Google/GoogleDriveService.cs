using FrontUI.Models.Cloud;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using System.Security.Claims;

namespace FrontUI.Services.Cloud.Google;

public class GoogleDriveService : ICloudStorageService
{
    private readonly ICloudConnectionStore _connectionStore;
    private readonly IHttpContextAccessor _httpContextAccessor;



    public GoogleDriveService(ICloudConnectionStore connectionStore, IHttpContextAccessor httpContextAccessor)
    {
        _connectionStore = connectionStore;
        _httpContextAccessor = httpContextAccessor; 
    }

    public async Task<IEnumerable<CloudFolder>> GetFoldersAsync(
        Guid connectionId,
        string? parentFolderId = null)
    {

        var userId = _httpContextAccessor.HttpContext?
            .User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            throw new UnauthorizedAccessException(
                "El usuario no está autenticado.");
        }

        var connection = await _connectionStore.GetAsync(
            connectionId,
            userId);



        if (connection == null || connection.Provider != "Google")
        {
            throw new InvalidOperationException(
                "Conexión de Google no encontrada.");
        }

        if (connection.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException(
                "El token ha caducado. Vuelve a conectar Google.");
        }

        using var driveService = new DriveService(
            new BaseClientService.Initializer
            {
                HttpClientInitializer =
                    GoogleCredential.FromAccessToken(
                        connection.AccessToken),

                ApplicationName = "FrontUI"
            });

        var folderId = string.IsNullOrEmpty(parentFolderId)
            ? "root"
            : parentFolderId;

        var escapedFolderId = folderId
            .Replace("\\", "\\\\")
            .Replace("'", "\\'");

        var request = driveService.Files.List();

        request.Q =
            $"mimeType = 'application/vnd.google-apps.folder' " +
            $"and '{escapedFolderId}' in parents " +
            $"and trashed = false";

        request.Fields =
            "nextPageToken, files(id, name, parents)";

        request.PageSize = 100;

        var folders = new List<CloudFolder>();

        do
        {
            var response = await request.ExecuteAsync();

            if (response.Files != null)
            {
                folders.AddRange(
                    response.Files.Select(folder => new CloudFolder
                    {
                        Id = folder.Id,
                        Name = folder.Name,
                        ParentId = folder.Parents?.FirstOrDefault()
                    })
                );
            }

            request.PageToken = response.NextPageToken;

        } while (!string.IsNullOrEmpty(request.PageToken));

        return folders;
    }


    public async Task<IEnumerable<CloudFile>> GetMediaFilesAsync(
        Guid connectionId,
        string? parentFolderId = null)
    {

        var userId = _httpContextAccessor.HttpContext?
            .User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            throw new UnauthorizedAccessException(
                "El usuario no está autenticado.");
        }

        var connection = await _connectionStore.GetAsync(connectionId, userId);

        if (connection == null || connection.Provider != "Google")
        {
            throw new InvalidOperationException(
                "Conexión de Google no encontrada.");
        }

        if (connection.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException(
                "El token ha caducado.");
        }

        using var driveService = new DriveService(
            new BaseClientService.Initializer
            {
                HttpClientInitializer =
                    GoogleCredential.FromAccessToken(
                        connection.AccessToken),

                ApplicationName = "FrontUI"
            });

        var folderId = string.IsNullOrEmpty(parentFolderId)
            ? "root"
            : parentFolderId;

        var escapedFolderId = folderId
            .Replace("\\", "\\\\")
            .Replace("'", "\\'");

        var request = driveService.Files.List();

        request.Q =
            $"'{escapedFolderId}' in parents " +
            "and trashed = false " +
            "and (mimeType contains 'image/' " +
            "or mimeType contains 'video/')";

        request.Fields =
            "nextPageToken, files(id, name, mimeType, size, parents, webViewLink)";

        request.PageSize = 100;

        var files = new List<CloudFile>();

        do
        {
            var response = await request.ExecuteAsync();

            if (response.Files != null)
            {
                files.AddRange(
                    response.Files.Select(file => new CloudFile
                    {
                        Id = file.Id,
                        Name = file.Name,
                        MimeType = file.MimeType,
                        ParentId = file.Parents?.FirstOrDefault(),
                        Size = file.Size,
                        WebViewLink = file.WebViewLink
                    })
                );
            }

            request.PageToken = response.NextPageToken;

        } while (!string.IsNullOrEmpty(request.PageToken));

        return files;
    }

}