namespace FrontUI.Services.Cloud;

public static class AlbumStoragePaths
{
    public static string ForUser(IWebHostEnvironment environment, string? userId)
    {
        if (!Guid.TryParse(userId, out var accountId))
            throw new UnauthorizedAccessException("La cuenta no tiene un identificador válido.");

        return Path.Combine(environment.WebRootPath, "album", accountId.ToString("D"));
    }

    public static string ForAlbum(IWebHostEnvironment environment, string? userId, string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName) || folderName is "." or ".." ||
            folderName.IndexOfAny(['/', '\\']) >= 0)
            throw new InvalidOperationException("El nombre del álbum no es válido.");

        return Path.Combine(ForUser(environment, userId), folderName);
    }
}
