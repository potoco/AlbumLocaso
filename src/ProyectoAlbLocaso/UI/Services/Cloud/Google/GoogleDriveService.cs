using FrontUI.Models.Cloud;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Download;
using System.Security.Claims;
using System.Text.Json;
using System.Diagnostics;
using FrontUI.Models;

namespace FrontUI.Services.Cloud.Google;

public class GoogleDriveService : ICloudStorageService
{
    private readonly ICloudConnectionStore _connectionStore;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly AlbumStoragePaths _storage;
    private readonly ILogger<GoogleDriveService> _logger;



    public GoogleDriveService(ICloudConnectionStore connectionStore, IHttpContextAccessor httpContextAccessor, AlbumStoragePaths storage, ILogger<GoogleDriveService> logger)
    {
        _connectionStore = connectionStore;
        _httpContextAccessor = httpContextAccessor; 
        _storage = storage;
        _logger = logger;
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

    public async Task<AlbumImportResult> ImportFolderAsync(
        Guid connectionId, string folderId, CancellationToken cancellationToken)
    {
        var reloj = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(folderId))
            throw new InvalidOperationException("Elegí una carpeta de Google Drive para importar.");

        var userId = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            throw new UnauthorizedAccessException("El usuario no está autenticado.");

        var connection = await _connectionStore.GetAsync(connectionId, userId);
        if (connection == null || connection.Provider != "Google" || connection.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("La conexión con Google Drive venció. Volvé a conectarla desde Inicio.");

        using var driveService = new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = GoogleCredential.FromAccessToken(connection.AccessToken),
            ApplicationName = "AlbumKra"
        });

        var folderRequest = driveService.Files.Get(folderId);
        folderRequest.Fields = "id, name, mimeType, trashed";
        var folder = await folderRequest.ExecuteAsync(cancellationToken);
        if (folder.MimeType != "application/vnd.google-apps.folder" || folder.Trashed == true)
            throw new InvalidOperationException("La carpeta seleccionada ya no está disponible.");

        var folderName = SafeName(folder.Name);
        var albumRoot = _storage.ForUser(userId);
        var destination = Path.Combine(albumRoot, folderName);
        if (Directory.Exists(destination))
            throw new InvalidOperationException($"Ya existe un álbum llamado «{folderName}». No se importó para evitar reemplazar fotos.");

        var escapedFolderId = folderId.Replace("\\", "\\\\").Replace("'", "\\'");
        var request = driveService.Files.List();
        request.Q = $"'{escapedFolderId}' in parents and trashed = false and (mimeType = 'image/jpeg' or mimeType = 'image/png')";
        request.Fields = "nextPageToken, files(id, name, mimeType)";
        request.PageSize = 100;
        var images = new List<global::Google.Apis.Drive.v3.Data.File>();
        do
        {
            var page = await request.ExecuteAsync(cancellationToken);
            if (page.Files != null)
                images.AddRange(page.Files.Where(file => IsAllowedImage(file.Name, file.MimeType)));
            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));

        if (images.Count == 0)
            throw new InvalidOperationException("La carpeta no contiene archivos JPG o PNG en su nivel principal.");
        var listadoMs = reloj.ElapsedMilliseconds;
        _logger.LogInformation("Importación de {Folder}: {Count} fotos encontradas en {ListMs} ms", folderName, images.Count, listadoMs);

        Directory.CreateDirectory(albumRoot);
        var staging = Path.Combine(albumRoot, $".import-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jobs = images.Select(image => (Image: image, Name: UniqueName(SafeName(image.Name), usedNames))).ToArray();
            var metadata = new AlbumPhotoMetadata?[jobs.Length];
            long descargaTotalMs = 0;
            long dimensionesTotalMs = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0, jobs.Length),
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
                async (index, ct) =>
            {
                var (image, imageName) = jobs[index];
                var imagePath = Path.Combine(staging, imageName);
                var archivoReloj = Stopwatch.StartNew();
                try
                {
                    await using (var stream = new FileStream(imagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        var download = await driveService.Files.Get(image.Id).DownloadAsync(stream, ct);
                        if (download.Status != DownloadStatus.Completed)
                            throw new IOException($"No se pudo descargar {image.Name}.", download.Exception);
                    }
                    var descargaMs = archivoReloj.ElapsedMilliseconds;
                    Interlocked.Add(ref descargaTotalMs, descargaMs);
                    var bytes = new FileInfo(imagePath).Length;
                    if (descargaMs >= 1000)
                        _logger.LogWarning("Descarga lenta {File} en {Folder}: {ElapsedMs} ms, {Bytes} bytes", imageName, folderName, descargaMs, bytes);
                    else
                        _logger.LogTrace("Descarga {File} en {Folder}: {ElapsedMs} ms, {Bytes} bytes", imageName, folderName, descargaMs, bytes);

                    var dimensionesReloj = Stopwatch.StartNew();
                    if (!HasImageSignature(imagePath, image.MimeType))
                        throw new InvalidOperationException($"«{image.Name}» no contiene una imagen JPG o PNG válida.");
                    metadata[index] = AlbumMetadataReader.Read(imagePath)
                        ?? throw new InvalidOperationException($"«{image.Name}» no tiene dimensiones válidas.");
                    var dimensionesMs = dimensionesReloj.ElapsedMilliseconds;
                    Interlocked.Add(ref dimensionesTotalMs, dimensionesMs);
                    if (dimensionesMs >= 200)
                        _logger.LogWarning("Lectura lenta de dimensiones {File} en {Folder}: {ElapsedMs} ms, {Width}x{Height}", imageName, folderName, dimensionesMs, metadata[index]!.Width, metadata[index]!.Height);
                    else
                        _logger.LogTrace("Dimensiones {File} en {Folder}: {ElapsedMs} ms, {Width}x{Height}", imageName, folderName, dimensionesMs, metadata[index]!.Width, metadata[index]!.Height);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    _logger.LogError(error, "Error importando {File} en {Folder} tras {ElapsedMs} ms", imageName, folderName, archivoReloj.ElapsedMilliseconds);
                    throw;
                }
            });

            Directory.Move(staging, destination);
            _logger.LogInformation("Importación {Folder}: {Count} fotos; listado {ListMs} ms, fase paralela {ParallelMs} ms, suma descargas {DownloadMs} ms, suma dimensiones {DimensionsMs} ms, total {TotalMs} ms",
                folderName, images.Count, listadoMs, reloj.ElapsedMilliseconds - listadoMs, descargaTotalMs, dimensionesTotalMs, reloj.ElapsedMilliseconds);
            return new AlbumImportResult(folderName, images.Count, JsonSerializer.Serialize(metadata));
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }

    }

    private static bool IsAllowedImage(string? name, string? mimeType)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var extension = Path.GetExtension(name);
        return (mimeType == "image/jpeg" && (extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                              extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))) ||
               (mimeType == "image/png" && extension.Equals(".png", StringComparison.OrdinalIgnoreCase));
    }

    private static string SafeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("El nombre de la carpeta o la foto no es válido.");
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(character =>
            char.IsControl(character) || "<>:\"/\\|?*".Contains(character) || invalid.Contains(character)
                ? '_'
                : character).ToArray()).Trim().Trim('.');
        if (string.IsNullOrWhiteSpace(clean))
            throw new InvalidOperationException("El nombre de la carpeta o la foto no es válido.");
        var stem = Path.GetFileNameWithoutExtension(clean).ToUpperInvariant();
        if (System.Text.RegularExpressions.Regex.IsMatch(stem, "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$"))
            clean = "_" + clean;
        return clean;
    }

    private static string UniqueName(string name, HashSet<string> usedNames)
    {
        var candidate = name;
        var suffix = 2;
        while (!usedNames.Add(candidate))
        {
            candidate = $"{Path.GetFileNameWithoutExtension(name)} ({suffix++}){Path.GetExtension(name)}";
        }
        return candidate;
    }

    private static bool HasImageSignature(string path, string mimeType)
    {
        Span<byte> signature = stackalloc byte[8];
        using var file = System.IO.File.OpenRead(path);
        var count = file.Read(signature);
        return mimeType == "image/png"
            ? count >= 8 && signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            : count >= 3 && signature[0] == 0xFF && signature[1] == 0xD8 && signature[2] == 0xFF;
    }

}
