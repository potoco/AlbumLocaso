using Microsoft.Extensions.FileProviders;
using SkiaSharp;
using System.Diagnostics;

namespace FrontUI.Models;

public sealed record AlbumPhotoMetadata(string Name, int Width, int Height, int Origin, long Length, long ModifiedTicks)
{
    public double Ratio => Width <= 0 || Height <= 0 ? 0 :
        Origin >= 5 ? (double)Height / Width : (double)Width / Height;
}

public static class AlbumMetadataReader
{
    public static AlbumPhotoMetadata? Read(IFileInfo file)
    {
        using var stream = file.CreateReadStream();
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            return new(file.Name, 0, 0, 1, file.Length, file.LastModified.UtcTicks);
        return new(file.Name, codec.Info.Width, codec.Info.Height, (int)codec.EncodedOrigin,
            file.Length, file.LastModified.UtcTicks);
    }

    public static AlbumPhotoMetadata? Read(string path)
    {
        var file = new FileInfo(path);
        using var stream = file.OpenRead();
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.Info.Width <= 0 || codec.Info.Height <= 0) return null;
        return new(file.Name, codec.Info.Width, codec.Info.Height, (int)codec.EncodedOrigin,
            file.Length, file.LastWriteTimeUtc.Ticks);
    }

    public static async Task<List<AlbumPhotoMetadata>> ReadBatchAsync(IFileInfo[] files, CancellationToken ct, ILogger logger)
    {
        var total = Stopwatch.StartNew();
        var result = new AlbumPhotoMetadata?[files.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, files.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
            (index, _) =>
            {
                var file = files[index];
                var reloj = Stopwatch.StartNew();
                try
                {
                    result[index] = Read(file);
                    if (result[index] is { Width: <= 0 } or { Height: <= 0 })
                        logger.LogWarning("Dimensiones inválidas para {File}", file.Name);
                    var ms = reloj.ElapsedMilliseconds;
                    if (ms >= 200)
                        logger.LogWarning("Lectura lenta de dimensiones {File}: {ElapsedMs} ms, {Bytes} bytes", file.Name, ms, file.Length);
                    else
                        logger.LogTrace("Dimensiones {File}: {ElapsedMs} ms, {Width}x{Height}", file.Name, ms, result[index]?.Width, result[index]?.Height);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    logger.LogError(error, "Error leyendo dimensiones de {File} tras {ElapsedMs} ms", file.Name, reloj.ElapsedMilliseconds);
                    throw;
                }
                return ValueTask.CompletedTask;
            });
        logger.LogInformation("Lectura de dimensiones: {Count} archivos en {ElapsedMs} ms", files.Length, total.ElapsedMilliseconds);
        return result.OfType<AlbumPhotoMetadata>().ToList();
    }

    public static bool Matches(IReadOnlyList<AlbumPhotoMetadata> metadata, IFileInfo[] files)
    {
        if (metadata.Count != files.Length) return false;
        var byName = metadata.ToDictionary(item => item.Name, StringComparer.Ordinal);
        return files.All(file => byName.TryGetValue(file.Name, out var item) &&
            item.Length == file.Length && item.ModifiedTicks == file.LastModified.UtcTicks);
    }
}
