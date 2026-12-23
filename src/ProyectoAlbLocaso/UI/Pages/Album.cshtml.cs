using FrontUI.Models;
using FrontUI.Services;
using FrontUI.Services.Album;
using FrontUI.Services.Cloud;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages;

[AllowAnonymous]
public sealed class AlbumModel(AlbumCatalog catalog, AlbumTV tv, AlbumStoragePaths storage) : PageModel
{

    public string Code { get; private set; } = string.Empty;
    public string AlbumName { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string code)
    {
        var album = await FindAlbumAsync(code);
        if (album == null) return NotFound();
        Code = album.Code;
        AlbumName = album.FolderName;
        return Page();
    }

    public async Task<IActionResult> OnGetAlbumAsync(string code, int proporcion, int ancho, int alto)
    {
        var record = await FindAlbumAsync(code);
        if (record == null) return NotFound();
        await catalog.EnsureMetadataAsync(record, HttpContext.RequestAborted);
        Response.Headers.CacheControl = "no-store";
        var album = await tv.Preparar(record, proporcion, ancho, alto, HttpContext.RequestAborted);
        return new JsonResult(new
        {
            fotos = album.Hojas.Sum(hoja => hoja.Count),
            album.Omitidas,
            album.Ancho,
            album.Alto,
            hojas = album.Hojas.Select((grupo, index) => new
            {
                panoramica = grupo[0].Ratio >= 1.55,
                archivos = grupo.Select(foto => foto.Archivo.Name),
                titulo = string.Join(", ", grupo.Select(foto => foto.Titulo)),
                url = Url.Page("/Album", "Hoja", new { code = record.Code, version = album.Version, numero = index + 1 })
            })
        });
    }

    public async Task<IActionResult> OnGetAlbumProgresoAsync(string code, int proporcion, int ancho, int alto)
    {
        var record = await FindAlbumAsync(code);
        if (record == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return new EmptyResult();
        }
        await catalog.EnsureMetadataAsync(record, HttpContext.RequestAborted);

        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Accel-Buffering"] = "no";
        Response.ContentType = "application/x-ndjson; charset=utf-8";
        var eventos = Channel.CreateUnbounded<object>();
        var ct = HttpContext.RequestAborted;
        var logger = HttpContext.RequestServices.GetRequiredService<ILogger<AlbumModel>>();
        await Response.WriteAsync("{\"progreso\":0}\n", ct);
        await Response.Body.FlushAsync(ct);

        var preparacion = Task.Run(async () =>
        {
            try
            {
                var album = await tv.Preparar(record, proporcion, ancho, alto, ct,
                    valor => eventos.Writer.TryWrite(new { progreso = valor }));
                eventos.Writer.TryWrite(album);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                eventos.Writer.TryWrite(new { error = "No se pudo preparar el álbum." });
                // The client receives the error event; the server keeps the diagnostic details.
                logger.LogError(error, "No se pudo preparar el álbum {Code}", code);
            }
            finally { eventos.Writer.TryComplete(); }
        }, ct);

        await foreach (var evento in eventos.Reader.ReadAllAsync(ct))
        {
            object mensaje = evento is AlbumTV.Album album
                ? new
                {
                    hojas = album.Hojas.Select((grupo, index) => new
                    {
                        panoramica = grupo[0].Ratio >= 1.55,
                        archivos = grupo.Select(foto => foto.Archivo.Name),
                        titulo = string.Join(", ", grupo.Select(foto => foto.Titulo)),
                        url = Url.Page("/Album", "Hoja", new { code = record.Code, version = album.Version, numero = index + 1 })
                    }),
                    album.Omitidas
                }
                : evento;
            await Response.WriteAsync(JsonSerializer.Serialize(mensaje, new JsonSerializerOptions(JsonSerializerDefaults.Web)) + "\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        await preparacion;
        return new EmptyResult();
    }

    public async Task<IActionResult> OnGetHojaAsync(string code, string? version, int numero)
    {
        if (version?.Length != 64 || !version.All(Uri.IsHexDigit)) return NotFound();
        var record = await FindAlbumAsync(code);
        if (record == null) return NotFound();
        var jpeg = await tv.ObtenerHoja(record, version, numero, HttpContext.RequestAborted);
        if (jpeg == null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=86400, immutable";
        return File(jpeg, "image/jpeg");
    }

    private async Task<AlbumRecord?> FindAlbumAsync(string code)
    {
        var album = await catalog.FindByCodeAsync(code, HttpContext.RequestAborted);
        return album != null && Directory.Exists(storage.ForAlbum(album.UserId, album.FolderName))
            ? album
            : null;
    }

}
