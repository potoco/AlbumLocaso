using FrontUI.Models;
using FrontUI.Services;
using FrontUI.Services.Album;
using FrontUI.Services.Cloud;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages;

[AllowAnonymous]
public sealed class AlbumModel(AlbumCatalog catalog, AlbumTV tv, IWebHostEnvironment environment) : PageModel
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png"];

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

    public async Task<IActionResult> OnGetFotosAsync(string code)
    {
        var album = await FindAlbumAsync(code);
        if (album == null) return NotFound();

        var relativePath = RelativePath(album);
        var files = environment.WebRootFileProvider.GetDirectoryContents(relativePath)
            .Where(file => !file.IsDirectory && Extensions.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase))
            .OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Select(file => new
            {
                nombre = file.Name,
                url = Url.Content($"~/album/{Guid.Parse(album.UserId):D}/{Uri.EscapeDataString(album.FolderName)}/{Uri.EscapeDataString(file.Name)}")
            })
            .ToArray();

        Response.Headers.CacheControl = "no-store";
        return new JsonResult(files);
    }

    public async Task<IActionResult> OnGetAlbumAsync(string code, int proporcion, int ancho, int alto)
    {
        var record = await FindAlbumAsync(code);
        if (record == null) return NotFound();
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
        return album != null && Directory.Exists(AlbumStoragePaths.ForAlbum(environment, album.UserId, album.FolderName))
            ? album
            : null;
    }

    private static string RelativePath(AlbumRecord album) =>
        $"album/{Guid.Parse(album.UserId):D}/{album.FolderName}";
}
