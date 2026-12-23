using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using SkiaSharp;
using FrontUI.Models;
using FrontUI.Services.Cloud;

namespace FrontUI.Services.Album;

public sealed class AlbumTV(AlbumStoragePaths storage, ILogger<AlbumTV> log) : IDisposable
{
    public record Foto(IFileInfo Archivo, double Ratio, SKEncodedOrigin Orientacion)
    {
        public string Titulo => Path.GetFileNameWithoutExtension(Archivo.Name).Replace('_', ' ').Replace('-', ' ');
    }
    public record Album(string Code, string Version, int Ancho, int Alto, List<List<Foto>> Hojas, int Omitidas);

    // Se conservan JPEG comprimidos, nunca los mapas de bits de los originales.
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 48 * 1024 * 1024 });
    private readonly SemaphoreSlim turno = new(1, 1);
    private readonly string cacheRoot = storage.PresentationCacheRoot;
    private const long MaxDiskBytes = 2L * 1024 * 1024 * 1024;
    private record FotoGuardada(string Nombre, double Ratio, SKEncodedOrigin Orientacion);
    private record PresentacionGuardada(int Ancho, int Alto, int Omitidas, List<List<FotoGuardada>> Hojas);
    private record MetadatosGuardados(List<FotoGuardada> Fotos, int Omitidas);

    public async Task<Album> Preparar(AlbumRecord registro, int proporcion, int anchoDisponible, int altoDisponible, CancellationToken ct, Action<int>? progreso = null)
    {
        var total = Stopwatch.StartNew();
        int ultimoProgreso = -1;
        void Informar(int valor)
        {
            if (valor <= ultimoProgreso) return;
            ultimoProgreso = valor;
            progreso?.Invoke(valor);
        }

        // Los clientes anteriores solo envían la proporción.
        bool medidas = anchoDisponible > 0 && altoDisponible > 0;
        double aspecto = Math.Clamp(medidas ? (double)anchoDisponible / altoDisponible
            : proporcion / 100d, 1.6, 2.6);
        var archivos = storage.GetAlbumFiles(registro.UserId, registro.FolderName)
            .Where(f => Path.GetExtension(f.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")
            .OrderBy(f => f.Name, StringComparer.Create(CultureInfo.InvariantCulture,
                CompareOptions.NumericOrdering | CompareOptions.IgnoreCase))
            .ThenBy(f => f.Name, StringComparer.Ordinal).ToArray();
        Informar(5);
        // Se comparte una hoja entre áreas próximas; el navegador ajusta la imagen al espacio real.
        int anchoClase = medidas ? Math.Clamp((int)Math.Ceiling(anchoDisponible / 160d) * 160, 320, 3840) : 1920;
        double aspectoClase = Math.Round(aspecto * 20, MidpointRounding.AwayFromZero) / 20;
        var huella = $"tv7-{registro.Id}" + string.Concat(archivos.Select(f =>
            $"|{f.Name}:{f.Length}:{f.LastModified.UtcTicks}"));
        string fotosVersion = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(huella)));
        string version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"tv9-{fotosVersion}-{anchoClase}-{aspectoClase.ToString(CultureInfo.InvariantCulture)}")));
        var reloj = Stopwatch.StartNew();
        await turno.WaitAsync(ct);
        var esperaMs = reloj.ElapsedMilliseconds;
        if (esperaMs >= 200)
            log.LogWarning("Espera para preparar álbum {AlbumId}: {ElapsedMs} ms", registro.Id, esperaMs);
        try
        {
            if (cache.TryGetValue(version, out Album? existente) && existente != null)
            {
                log.LogTrace("Presentación {Version}: caché en memoria, {ElapsedMs} ms", version, total.ElapsedMilliseconds);
                Informar(88);
                return existente;
            }
            var carpeta = Path.Combine(cacheRoot, registro.Id.ToString("N"));
            var porNombre = archivos.ToDictionary(f => f.Name, StringComparer.Ordinal);
            var manifiesto = Path.Combine(carpeta, version + ".json");
            var guardada = await LeerJson<PresentacionGuardada>(manifiesto, ct);
            if (guardada != null && guardada.Hojas.All(h => h.All(f => porNombre.ContainsKey(f.Nombre))))
            {
                var hojasGuardadas = guardada.Hojas.Select(h => h.Select(f => new Foto(porNombre[f.Nombre], f.Ratio, f.Orientacion)).ToList()).ToList();
                var lista = new Album(registro.Code, version, guardada.Ancho, guardada.Alto, hojasGuardadas, guardada.Omitidas);
                log.LogInformation("Presentación {Version}: manifiesto en {Ms} ms, total {TotalMs} ms", version, reloj.ElapsedMilliseconds - esperaMs, total.ElapsedMilliseconds);
                Informar(88);
                return GuardarEnMemoria(lista, archivos.Length);
            }
            MetadatosGuardados? metadatos = null;
            if (!string.IsNullOrEmpty(registro.PhotoMetadataJson))
            {
                try
                {
                    var guardados = JsonSerializer.Deserialize<List<AlbumPhotoMetadata>>(registro.PhotoMetadataJson);
                    if (guardados != null && AlbumMetadataReader.Matches(guardados, archivos))
                    {
                        var porFoto = guardados.ToDictionary(f => f.Name, StringComparer.Ordinal);
                        metadatos = new MetadatosGuardados(archivos.Select(f => porFoto[f.Name])
                            .Where(f => f.Width > 0 && f.Height > 0)
                            .Select(f => new FotoGuardada(f.Name, f.Ratio, (SKEncodedOrigin)f.Origin)).ToList(), 0);
                        metadatos = metadatos with { Omitidas = archivos.Length - metadatos.Fotos.Count };
                    }
                }
                catch (JsonException error) { log.LogWarning(error, "Metadatos JSON inválidos para álbum {AlbumId}", registro.Id); }
            }
            if (metadatos == null)
                throw new InvalidOperationException("Faltan los metadatos del álbum en la base de datos.");
            if (metadatos.Omitidas > 0)
                log.LogWarning("Álbum {AlbumId}: {Count} fotos omitidas por dimensiones inválidas", registro.Id, metadatos.Omitidas);
            Informar(88);
            long metadatosMs = reloj.ElapsedMilliseconds;
            var fotos = metadatos.Fotos.Select(f => new Foto(porNombre[f.Nombre], f.Ratio, f.Orientacion)).ToList();
            var hojas = Compaginar(fotos, aspectoClase);
            // Solo se decodifican las hojas próximas, por eso el tamaño no depende del número de hojas.
            int ancho = anchoClase;
            var album = new Album(registro.Code, version, ancho, (int)Math.Round(ancho / aspectoClase), hojas, metadatos.Omitidas);
            await EscribirJson(manifiesto, new PresentacionGuardada(album.Ancho, album.Alto, album.Omitidas,
                hojas.Select(h => h.Select(f => new FotoGuardada(f.Archivo.Name, f.Ratio, f.Orientacion)).ToList()).ToList()), ct);
            log.LogInformation("Presentación {Version}: {Photos} fotos, {Sheets} hojas; metadatos {MetadatosMs} ms, composición y guardado {ComposicionMs} ms, total {TotalMs} ms",
                version, fotos.Count, hojas.Count, metadatosMs - esperaMs, reloj.ElapsedMilliseconds - metadatosMs, total.ElapsedMilliseconds);
            return GuardarEnMemoria(album, archivos.Length);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            log.LogError(error, "Error preparando álbum {AlbumId} tras {ElapsedMs} ms", registro.Id, total.ElapsedMilliseconds);
            throw;
        }
        finally { turno.Release(); }
    }

    private Album GuardarEnMemoria(Album album, int cantidad) => cache.Set(album.Version, album,
        new MemoryCacheEntryOptions().SetSize(1024 + cantidad * 1024L).SetSlidingExpiration(TimeSpan.FromHours(1)));

    private async Task<T?> LeerJson<T>(string ruta, CancellationToken ct)
    {
        if (!File.Exists(ruta)) return default;
        try
        {
            await using var stream = File.OpenRead(ruta);
            return await JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: ct);
        }
        catch (JsonException error)
        {
            log.LogWarning(error, "Manifiesto inválido {File}", Path.GetFileName(ruta));
            return default;
        }
        catch (IOException error)
        {
            log.LogWarning(error, "No se pudo leer el manifiesto {File}", Path.GetFileName(ruta));
            return default;
        }
    }

    private static async Task EscribirJson<T>(string ruta, T valor, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var temporal = ruta + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = File.Create(temporal))
                await JsonSerializer.SerializeAsync(stream, valor, cancellationToken: ct);
            File.Move(temporal, ruta, true);
        }
        finally { if (File.Exists(temporal)) File.Delete(temporal); }
    }

    // Mismo barrido que en PC: panorámicas solas y hasta cuatro fotos por grupo.
    private static List<List<Foto>> Compaginar(List<Foto> fotos, double aspecto)
    {
        var hojas = new List<List<Foto>>();
        double ideal = Math.Max(2.25, aspecto * 1.12);
        // Dos fotos 3:2 deben caber juntas también en una pantalla 16:9.
        double tolerancia = Math.Max(3.10, aspecto * 1.32);
        var usadas = new bool[fotos.Count];
        for (int i = 0; i < fotos.Count; i++)
        {
            if (usadas[i]) continue;
            var grupo = new List<Foto> { fotos[i] };
            hojas.Add(grupo);
            double suma = fotos[i].Ratio;
            if (suma >= 1.55) continue;
            int reserva = -1;
            for (int j = i + 1; j < fotos.Count; j++)
            {
                if (usadas[j] || fotos[j].Ratio >= 1.55) continue;
                double total = suma + fotos[j].Ratio;
                if (reserva < 0 && total <= tolerancia) reserva = j;
                if (total <= ideal && grupo.Count < (total <= aspecto * 1.05 ? 4 : 3))
                {
                    grupo.Add(fotos[j]);
                    usadas[j] = true;
                    suma = total;
                }
                if (suma >= ideal * 0.88) break;
            }
            if (grupo.Count == 1 && reserva >= 0)
            {
                grupo.Add(fotos[reserva]);
                usadas[reserva] = true;
            }
        }
        return hojas;
    }

    public async Task<byte[]?> ObtenerHoja(AlbumRecord registro, string version, int numero, CancellationToken ct)
    {
        if (version.Length != 64 || !version.All(Uri.IsHexDigit)) return null;
        var total = Stopwatch.StartNew();
        await turno.WaitAsync(ct);
        var esperaMs = total.ElapsedMilliseconds;
        if (esperaMs >= 200)
            log.LogWarning("Espera para hoja {Numero} de {Version}: {ElapsedMs} ms", numero, version, esperaMs);
        try
        {
            var carpeta = Path.Combine(cacheRoot, registro.Id.ToString("N"));
            if (!cache.TryGetValue(version, out Album? album) || album == null)
            {
                var guardada = await LeerJson<PresentacionGuardada>(Path.Combine(carpeta, version + ".json"), ct);
                if (guardada == null) return null;
                var archivos = storage.GetAlbumFiles(registro.UserId, registro.FolderName)
                    .ToDictionary(f => f.Name, StringComparer.Ordinal);
                if (guardada.Hojas.Any(h => h.Any(f => !archivos.ContainsKey(f.Nombre)))) return null;
                var hojas = guardada.Hojas.Select(h => h.Select(f => new Foto(archivos[f.Nombre], f.Ratio, f.Orientacion)).ToList()).ToList();
                album = GuardarEnMemoria(new Album(registro.Code, version, guardada.Ancho, guardada.Alto, hojas, guardada.Omitidas), archivos.Count);
            }
            if (album.Code != registro.Code || numero < 1 || numero > album.Hojas.Count) return null;
            var clave = (version, numero);
            if (cache.TryGetValue(clave, out byte[]? jpeg))
            {
                log.LogTrace("Hoja {Numero} de {Version}: caché en memoria, {ElapsedMs} ms", numero, version, total.ElapsedMilliseconds);
                return jpeg;
            }
            var archivoJpeg = Path.Combine(carpeta, version, $"{numero:D4}.jpg");
            if (File.Exists(archivoJpeg))
            {
                jpeg = await File.ReadAllBytesAsync(archivoJpeg, ct);
                File.SetLastWriteTimeUtc(archivoJpeg, DateTime.UtcNow);
                log.LogTrace("Hoja {Numero} de {Version}: caché en disco, {ElapsedMs} ms", numero, version, total.ElapsedMilliseconds);
                return GuardarHojaEnMemoria(clave, jpeg);
            }
            var reloj = Stopwatch.StartNew();
            jpeg = Dibujar(album, album.Hojas[numero - 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(archivoJpeg)!);
            var temporal = archivoJpeg + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporal, jpeg, ct);
                File.Move(temporal, archivoJpeg, true);
            }
            finally { if (File.Exists(temporal)) File.Delete(temporal); }
            log.LogInformation("Hoja {Numero} de {Version}: generación {Ms} ms, total {TotalMs} ms, {Bytes} bytes",
                numero, version, reloj.ElapsedMilliseconds, total.ElapsedMilliseconds, jpeg.Length);
            LimpiarDisco(archivoJpeg);
            return GuardarHojaEnMemoria(clave, jpeg);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            log.LogError(error, "Error generando hoja {Numero} de {Version} tras {ElapsedMs} ms", numero, version, total.ElapsedMilliseconds);
            throw;
        }
        finally { turno.Release(); }
    }

    private byte[] GuardarHojaEnMemoria((string, int) clave, byte[] jpeg) => cache.Set(clave, jpeg,
        new MemoryCacheEntryOptions().SetSize(jpeg.Length).SetSlidingExpiration(TimeSpan.FromMinutes(30)));

    private void LimpiarDisco(string activo)
    {
        try
        {
            var hojas = new DirectoryInfo(cacheRoot).EnumerateFiles("*.jpg", SearchOption.AllDirectories)
                .OrderBy(f => f.LastWriteTimeUtc).ToList();
            long total = hojas.Sum(f => f.Length);
            foreach (var hoja in hojas)
            {
                if (total <= MaxDiskBytes) break;
                if (string.Equals(hoja.FullName, activo, StringComparison.OrdinalIgnoreCase)) continue;
                total -= hoja.Length;
                hoja.Delete();
            }
        }
        catch (IOException error) { log.LogWarning(error, "No se pudo limpiar la caché de presentaciones"); }
        catch (UnauthorizedAccessException error) { log.LogWarning(error, "No se pudo limpiar la caché de presentaciones"); }
    }

    private byte[] Dibujar(Album album, List<Foto> fotos)
    {
        int w = album.Ancho, h = album.Alto;
        using var imagen = new SKBitmap(w, h);
        using var lienzo = new SKCanvas(imagen);
        lienzo.Clear(new SKColor(64, 38, 20)); // #402614, igual que el fondo de Galeria.css
        using var pincel = new SKPaint { IsAntialias = true };
        bool panoramica = fotos[0].Ratio >= 1.55;
        float margen = w / (panoramica ? 165f : 140f);
        float radio = margen * 1.65f;
        float suma = (float)fotos.Sum(f => f.Ratio);
        float alto = panoramica ? h - 2 * margen :
            Math.Min(h - 5 * margen, (w - fotos.Count * 4 * margen) / suma);
        float x = panoramica ? 0 : (w - alto * suma - fotos.Count * 4 * margen) / 2 + margen;
        for (int i = 0; i < fotos.Count; i++)
        {
            var foto = fotos[i];
            float ancho = panoramica ? w - 2 * margen : alto * (float)foto.Ratio;
            float marco = ancho + 2 * margen;
            float altura = alto + 2 * margen;
            float y = (h - altura) / 2;
            lienzo.Save();
            lienzo.Translate(x, y);
            if (!panoramica) lienzo.RotateDegrees(i % 2 == 0 ? -0.65f : 0.6f, marco / 2, altura / 2);
            pincel.Color = new SKColor(70, 42, 18, 55);
            lienzo.DrawRoundRect(2, 5, marco, altura, radio, radio, pincel);
            pincel.Color = new SKColor(250, 246, 238);
            lienzo.DrawRoundRect(0, 0, marco, altura, radio, radio, pincel);
            lienzo.Translate(margen, margen);
            using var interior = new SKRoundRect(SKRect.Create(ancho, alto), radio - margen);
            lienzo.ClipRoundRect(interior, SKClipOperation.Intersect, true);
            DibujarFoto(lienzo, foto, ancho, alto);
            float lado = w / 55f;
            float retiro = w / 220f;
            pincel.Color = new SKColor(49, 39, 31);
            foreach (float cx in new[] { 0f, ancho })
            foreach (float cy in new[] { 0f, alto })
            {
                float dx = cx == 0 ? 1 : -1, dy = cy == 0 ? 1 : -1;
                float bordeX = cx + dx * retiro, bordeY = cy + dy * retiro;
                lienzo.DrawRect(bordeX - (dx < 0 ? lado : 0), bordeY - (dy < 0 ? 4 : 0), lado, 4, pincel);
                lienzo.DrawRect(bordeX - (dx < 0 ? 4 : 0), bordeY - (dy < 0 ? lado : 0), 4, lado, pincel);
            }
            lienzo.Restore();
            x += marco + 2 * margen;
        }
        using var datos = imagen.Encode(SKEncodedImageFormat.Jpeg, 90);
        return datos.ToArray();
    }

    private void DibujarFoto(SKCanvas lienzo, Foto foto, float ancho, float alto)
    {
        var reloj = Stopwatch.StartNew();
        using var stream = foto.Archivo.CreateReadStream();
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException(foto.Archivo.Name);
        bool rotada = (int)foto.Orientacion >= 5;
        float escala = Math.Max(ancho / (rotada ? codec.Info.Height : codec.Info.Width),
            alto / (rotada ? codec.Info.Width : codec.Info.Height));
        var tam = codec.GetScaledDimensions(Math.Min(1, escala * 1.25f));
        using var bitmap = SKBitmap.Decode(codec, new SKImageInfo(tam.Width, tam.Height))
            ?? throw new InvalidDataException(foto.Archivo.Name);
        float factor = Math.Max(ancho / (rotada ? bitmap.Height : bitmap.Width),
            alto / (rotada ? bitmap.Width : bitmap.Height));
        float altura = factor * (rotada ? bitmap.Width : bitmap.Height);
        lienzo.Save();
        lienzo.ClipRect(SKRect.Create(ancho, alto));
        lienzo.Translate(ancho / 2, altura / 2 + (alto - altura) * 0.25f);
        switch (foto.Orientacion)
        {
            case SKEncodedOrigin.TopRight: lienzo.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: lienzo.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: lienzo.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: lienzo.RotateDegrees(90); lienzo.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: lienzo.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: lienzo.RotateDegrees(90); lienzo.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: lienzo.RotateDegrees(-90); break;
        }
        lienzo.Scale(factor);
        using var original = SKImage.FromBitmap(bitmap);
        lienzo.DrawImage(original, -bitmap.Width / 2f, -bitmap.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear));
        lienzo.Restore();
        if (reloj.ElapsedMilliseconds >= 200)
            log.LogWarning("Decodificación y dibujo lentos de {File}: {ElapsedMs} ms", foto.Archivo.Name, reloj.ElapsedMilliseconds);
        else
            log.LogTrace("Decodificación y dibujo de {File}: {ElapsedMs} ms", foto.Archivo.Name, reloj.ElapsedMilliseconds);
    }

    public void Dispose()
    {
        cache.Dispose();
        turno.Dispose();
    }
}
