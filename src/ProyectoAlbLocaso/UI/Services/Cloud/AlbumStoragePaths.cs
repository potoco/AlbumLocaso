using Microsoft.Extensions.FileProviders;

namespace FrontUI.Services.Cloud;

public sealed class AlbumStoragePaths : IDisposable
{
    private readonly IWebHostEnvironment environment;
    private readonly PhysicalFileProvider files;

    public string RootPath { get; }
    public string AlbumsRoot => Path.Combine(RootPath, "Albums");
    public string PresentationCacheRoot => Path.Combine(RootPath, "PresentationCache");

    public AlbumStoragePaths(IWebHostEnvironment environment, IConfiguration configuration)
    {
        this.environment = environment;
        var configured = configuration["AlbumStorage:RootPath"];
        RootPath = Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? "Storage" : configured,
            environment.ContentRootPath);
        var webRoot = Path.GetFullPath(environment.WebRootPath)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (RootPath.Equals(webRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            RootPath.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("El almacenamiento de álbumes debe estar fuera de wwwroot.");
        Directory.CreateDirectory(AlbumsRoot);
        Directory.CreateDirectory(PresentationCacheRoot);
        files = new PhysicalFileProvider(AlbumsRoot);
    }

    public string ForUser(string? userId)
    {
        if (!Guid.TryParse(userId, out var accountId))
            throw new UnauthorizedAccessException("La cuenta no tiene un identificador válido.");
        return Path.Combine(AlbumsRoot, accountId.ToString("D"));
    }

    public string ForAlbum(string? userId, string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName) || folderName is "." or ".." ||
            folderName.IndexOfAny(['/', '\\']) >= 0)
            throw new InvalidOperationException("El nombre del álbum no es válido.");
        return Path.Combine(ForUser(userId), folderName);
    }

    public IEnumerable<IFileInfo> GetAlbumFiles(string? userId, string folderName)
    {
        var path = Path.GetRelativePath(AlbumsRoot, ForAlbum(userId, folderName)).Replace('\\', '/');
        return files.GetDirectoryContents(path).Where(file => !file.IsDirectory);
    }

    public void MigrateLegacy(ILogger logger)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        foreach (var legacyRoot in new[] { Path.Combine(environment.WebRootPath, "album"),
                                           Path.Combine(environment.WebRootPath, "Album") }.Distinct(comparer))
        {
            if (!Directory.Exists(legacyRoot)) continue;
            foreach (var oldUser in Directory.EnumerateDirectories(legacyRoot).ToArray())
            {
                if (!Guid.TryParse(Path.GetFileName(oldUser), out var userId)) continue;
                var newUser = ForUser(userId.ToString("D"));
                if (!Directory.Exists(newUser))
                {
                    Directory.Move(oldUser, newUser);
                    logger.LogInformation("Álbumes trasladados a {Path}", newUser);
                    continue;
                }
                foreach (var oldAlbum in Directory.EnumerateDirectories(oldUser).ToArray())
                {
                    var target = Path.Combine(newUser, Path.GetFileName(oldAlbum));
                    if (Directory.Exists(target))
                        throw new IOException($"Hay un álbum tanto en {oldAlbum} como en {target}. No se reemplazó ninguno.");
                    Directory.Move(oldAlbum, target);
                    logger.LogInformation("Álbum trasladado a {Path}", target);
                }
                if (!Directory.EnumerateFileSystemEntries(oldUser).Any()) Directory.Delete(oldUser);
            }
            if (!Directory.EnumerateFileSystemEntries(legacyRoot).Any()) Directory.Delete(legacyRoot);
        }

        var oldCache = Path.Combine(environment.ContentRootPath, "AlbumPresentationCache");
        if (!Directory.Exists(oldCache)) return;
        foreach (var oldAlbum in Directory.EnumerateDirectories(oldCache).ToArray())
        {
            var target = Path.Combine(PresentationCacheRoot, Path.GetFileName(oldAlbum));
            if (Directory.Exists(target)) continue; // La caché puede regenerarse sin tocar la anterior.
            Directory.Move(oldAlbum, target);
        }
        if (!Directory.EnumerateFileSystemEntries(oldCache).Any()) Directory.Delete(oldCache);
    }

    public void Dispose() => files.Dispose();
}
