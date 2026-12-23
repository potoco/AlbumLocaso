using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using SkiaSharp;
using FrontUI.Models;
using FrontUI.Services.Cloud;

namespace FrontUI.Services.Album;

public sealed class AlbumTV(IWebHostEnvironment entorno, ILogger<AlbumTV> log) : IDisposable
{
    public record Foto(IFileInfo Archivo, double Ratio, SKEncodedOrigin Orientacion)
    {
        public string Titulo => Path.GetFileNameWithoutExtension(Archivo.Name).Replace('_', ' ').Replace('-', ' ');
    }
    public record Album(string Code, string Version, int Ancho, int Alto, List<List<Foto>> Hojas, int Omitidas);

    // Se conservan JPEG comprimidos, nunca los mapas de bits de los originales.
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 48 * 1024 * 1024 });
    private readonly SemaphoreSlim turno = new(1, 1);

    public async Task<Album> Preparar(AlbumRecord registro, int proporcion, int anchoDisponible, int altoDisponible, CancellationToken ct)
    {
        // Los clientes anteriores solo envían la proporción.
        bool medidas = anchoDisponible > 0 && altoDisponible > 0;
        double aspecto = Math.Clamp(medidas ? (double)anchoDisponible / altoDisponible
            : proporcion / 100d, 1.6, 2.6);
        var ruta = Path.GetRelativePath(entorno.WebRootPath,
            AlbumStoragePaths.ForAlbum(entorno, registro.UserId, registro.FolderName)).Replace('\\', '/');
        var archivos = entorno.WebRootFileProvider.GetDirectoryContents(ruta)
            .Where(f => !f.IsDirectory && Path.GetExtension(f.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")
            .OrderBy(f => f.Name, StringComparer.Create(CultureInfo.InvariantCulture,
                CompareOptions.NumericOrdering | CompareOptions.IgnoreCase))
            .ThenBy(f => f.Name, StringComparer.Ordinal).ToArray();
        var clave = $"tv6-{registro.Id}-{anchoDisponible}x{altoDisponible}-{(medidas ? 0 : proporcion)}" + string.Concat(archivos.Select(f =>
            $"|{f.Name}:{f.Length}:{f.LastModified.UtcTicks}"));
        string version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(clave)));
        await turno.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(version, out Album? existente) && existente != null) return existente;
            var fotos = new List<Foto>();
            foreach (var archivo in archivos)
            {
                ct.ThrowIfCancellationRequested();
                using var stream = archivo.CreateReadStream();
                using var codec = SKCodec.Create(stream);
                if (codec == null || codec.Info.Height <= 0 || codec.Info.Width <= 0)
                {
                    log.LogWarning("Imagen ilegible: {Foto}", archivo.Name);
                    continue;
                }
                double ratio = (double)codec.Info.Width / codec.Info.Height;
                if ((int)codec.EncodedOrigin >= 5) ratio = 1 / ratio;
                fotos.Add(new Foto(archivo, ratio, codec.EncodedOrigin));
            }
            var hojas = Compaginar(fotos, aspecto);
            // Aproximadamente 96 MiB de píxeles para el álbum típico de 30 hojas.
            int ancho = Math.Clamp((int)Math.Sqrt(96d * 1024 * 1024 / 4 * aspecto /
                Math.Max(1, hojas.Count)), 960, 1600);
            if (medidas) ancho = Math.Min(ancho, Math.Max(320, anchoDisponible));
            var album = new Album(registro.Code, version, ancho, (int)Math.Round(ancho / aspecto), hojas, archivos.Length - fotos.Count);
            return cache.Set(version, album, new MemoryCacheEntryOptions()
                .SetSize(1024 + archivos.Length * 1024L).SetSlidingExpiration(TimeSpan.FromHours(1)));
        }
        finally { turno.Release(); }
    }

    // Mismo barrido que en PC: panorámicas solas y hasta cuatro fotos por grupo.
    private static List<List<Foto>> Compaginar(List<Foto> fotos, double aspecto)
    {
        var hojas = new List<List<Foto>>();
        double ideal = Math.Max(2.25, aspecto * 1.12);
        double tolerancia = Math.Max(2.70, aspecto * 1.32);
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

    public async Task<byte[]?> ObtenerHoja(string code, string version, int numero, CancellationToken ct)
    {
        if (!cache.TryGetValue(version, out Album? album) || album == null ||
            album.Code != code ||
            numero < 1 || numero > album.Hojas.Count) return null;
        var clave = (version, numero);
        await turno.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(clave, out byte[]? jpeg)) return jpeg;
            jpeg = Dibujar(album, album.Hojas[numero - 1]);
            return cache.Set(clave, jpeg, new MemoryCacheEntryOptions()
                .SetSize(jpeg.Length).SetSlidingExpiration(TimeSpan.FromMinutes(30)));
        }
        finally { turno.Release(); }
    }

    private static byte[] Dibujar(Album album, List<Foto> fotos)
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

    private static void DibujarFoto(SKCanvas lienzo, Foto foto, float ancho, float alto)
    {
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
    }

    public void Dispose()
    {
        cache.Dispose();
        turno.Dispose();
    }
}
