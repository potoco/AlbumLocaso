using System.Security.Cryptography;
using FrontUI.Data;
using FrontUI.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using FrontUI.Services.Cloud;
using System.Text.Json;
using System.Diagnostics;

namespace FrontUI.Services;

public sealed class AlbumCatalog(ApplicationDbContext db, AlbumStoragePaths storage, ILogger<AlbumCatalog> log)
{
    public async Task<AlbumRecord> EnsureAsync(string userId, string folderName, CancellationToken ct = default, string? photoMetadataJson = null)
    {
        var existing = await db.Albums.AsNoTracking()
            .SingleOrDefaultAsync(album => album.UserId == userId && album.FolderName == folderName, ct);
        if (existing != null)
        {
            if (photoMetadataJson != null && existing.PhotoMetadataJson != photoMetadataJson)
            {
                await db.Albums.Where(a => a.Id == existing.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.PhotoMetadataJson, photoMetadataJson), ct);
                existing.PhotoMetadataJson = photoMetadataJson;
            }
            return existing;
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var album = new AlbumRecord
            {
                UserId = userId,
                FolderName = folderName,
                Code = NewCode(),
                PhotoMetadataJson = photoMetadataJson
            };
            db.Albums.Add(album);
            try
            {
                await db.SaveChangesAsync(ct);
                return album;
            }
            catch (DbUpdateException error) when (error.InnerException is SqlException sql &&
                                                   sql.Number is 2601 or 2627)
            {
                db.Entry(album).State = EntityState.Detached;
                existing = await db.Albums.AsNoTracking()
                    .SingleOrDefaultAsync(item => item.UserId == userId && item.FolderName == folderName, ct);
                if (existing != null) return existing;
            }
        }

        throw new InvalidOperationException("No se pudo generar un código único para el álbum.");
    }

    public async Task<AlbumRecord> EnsureMetadataAsync(AlbumRecord album, CancellationToken ct)
    {
        var reloj = Stopwatch.StartNew();
        var files = storage.GetAlbumFiles(album.UserId, album.FolderName)
            .Where(file => !file.IsDirectory && Path.GetExtension(file.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")
            .ToArray();
        List<AlbumPhotoMetadata>? metadata = null;
        if (!string.IsNullOrEmpty(album.PhotoMetadataJson))
        {
            try { metadata = JsonSerializer.Deserialize<List<AlbumPhotoMetadata>>(album.PhotoMetadataJson); }
            catch (JsonException) { }
        }
        if (metadata != null && AlbumMetadataReader.Matches(metadata, files))
        {
            log.LogTrace("Metadatos vigentes para álbum {AlbumId}: {Count} fotos en {ElapsedMs} ms", album.Id, files.Length, reloj.ElapsedMilliseconds);
            return album;
        }
        log.LogInformation("Releyendo dimensiones para álbum {AlbumId}: {Count} fotos", album.Id, files.Length);
        metadata = await AlbumMetadataReader.ReadBatchAsync(files, ct, log);
        album.PhotoMetadataJson = JsonSerializer.Serialize(metadata);
        await db.Albums.Where(a => a.Id == album.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.PhotoMetadataJson, album.PhotoMetadataJson), ct);
        log.LogInformation("Metadatos actualizados para álbum {AlbumId} en {ElapsedMs} ms", album.Id, reloj.ElapsedMilliseconds);
        return album;
    }

    public Task<AlbumRecord?> FindByCodeAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return Task.FromResult<AlbumRecord?>(null);
        code = code.ToUpperInvariant();
        if (code.Length != 7 || !code.Take(3).All(c => c is >= 'A' and <= 'Z') ||
            !code.Skip(3).All(c => c is >= '0' and <= '9'))
            return Task.FromResult<AlbumRecord?>(null);

        return db.Albums.AsNoTracking().SingleOrDefaultAsync(album => album.Code == code, ct);
    }

    private static string NewCode()
    {
        Span<char> code = stackalloc char[7];
        for (var i = 0; i < 3; i++) code[i] = (char)('A' + RandomNumberGenerator.GetInt32(26));
        for (var i = 3; i < 7; i++) code[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
        return new string(code);
    }
}
