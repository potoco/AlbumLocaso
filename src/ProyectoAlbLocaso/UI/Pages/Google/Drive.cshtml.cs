using FrontUI.Models.Cloud;
using FrontUI.Services.Cloud;
using FrontUI.Services;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Diagnostics;

namespace FrontUI.Pages.Google;

public class DriveModel : PageModel
{
    private readonly ICloudStorageService _cloudStorage;
    private readonly AlbumCatalog _catalog;
    private readonly ILogger<DriveModel> _logger;
    
    public IEnumerable<CloudFile> MediaFiles { get; set; } = Enumerable.Empty<CloudFile>();
    public string? CurrentFolderId { get; private set; }
    public string CurrentFolderName { get; private set; } = "Carpeta";

    public DriveModel(ICloudStorageService cloudStorage, AlbumCatalog catalog, ILogger<DriveModel> logger)
    {
        _cloudStorage = cloudStorage;
        _catalog = catalog;
        _logger = logger;
    }

    public IEnumerable<CloudFolder> Folders { get; set; }
        = Enumerable.Empty<CloudFolder>();

    public async Task<IActionResult> OnGetAsync(string? folderId, string? folderName)
    {
        CurrentFolderId = folderId;
        if (!string.IsNullOrWhiteSpace(folderName))
            CurrentFolderName = folderName;
        var auth = await HttpContext.AuthenticateAsync(
            "GoogleDriveTemp");

        if (!auth.Succeeded)
            return RedirectToPage("/Index");

        var value = auth.Principal?.FindFirst(
            "CloudConnectionId")?.Value;

        if (!Guid.TryParse(value, out var connectionId))
            return RedirectToPage("/Index");

        try
        {
            Folders = await _cloudStorage.GetFoldersAsync(
                connectionId,
                folderId);

            MediaFiles = await _cloudStorage.GetMediaFilesAsync(
                   connectionId,
                   folderId
               );



            return Page();
        }
        catch (InvalidOperationException)
        {
            // Conexión inexistente o token caducado.
            return RedirectToPage("/Index");
        }
    }

    public async Task<IActionResult> OnPostImportAsync(string folderId, string? parentFolderId, string? parentFolderName)
    {
        var reloj = Stopwatch.StartNew();
        var auth = await HttpContext.AuthenticateAsync("GoogleDriveTemp");
        if (!auth.Succeeded || !Guid.TryParse(auth.Principal?.FindFirst("CloudConnectionId")?.Value, out var connectionId))
            return RedirectToPage("/Index");

        try
        {
            var result = await _cloudStorage.ImportFolderAsync(connectionId, folderId, HttpContext.RequestAborted);
            var album = await _catalog.EnsureAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, result.FolderName, HttpContext.RequestAborted, result.PhotoMetadataJson);
            _logger.LogInformation("Álbum {AlbumId} importado: {Count} fotos en {ElapsedMs} ms", album.Id, result.ImageCount, reloj.ElapsedMilliseconds);
            TempData["ImportSuccess"] = $"Se importaron {result.ImageCount} fotos de «{result.FolderName}» a AlbumKra. Código para TV: {album.Code}.";
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "No se pudo importar la carpeta {FolderId} tras {ElapsedMs} ms", folderId, reloj.ElapsedMilliseconds);
            TempData["ImportError"] = ex.Message;
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "Error de E/S al importar la carpeta {FolderId} tras {ElapsedMs} ms", folderId, reloj.ElapsedMilliseconds);
            TempData["ImportError"] = "No se pudo guardar el álbum. Comprobá el espacio disponible e intentá de nuevo.";
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Acceso denegado al importar la carpeta {FolderId} tras {ElapsedMs} ms", folderId, reloj.ElapsedMilliseconds);
            TempData["ImportError"] = "No se pudo guardar el álbum. Comprobá los permisos de la carpeta de destino.";
        }
        catch (global::Google.GoogleApiException ex)
        {
            _logger.LogError(ex, "Error de Google Drive al importar la carpeta {FolderId} tras {ElapsedMs} ms", folderId, reloj.ElapsedMilliseconds);
            TempData["ImportError"] = "No se pudieron descargar las fotos. Volvé a conectar Google Drive e intentá de nuevo.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Error de base de datos al importar la carpeta {FolderId} tras {ElapsedMs} ms", folderId, reloj.ElapsedMilliseconds);
            TempData["ImportError"] = "Las fotos se guardaron, pero no se pudo crear el código. Volvé al inicio para reintentar.";
        }

        return RedirectToPage("/Google/Drive", new { folderId = parentFolderId, folderName = parentFolderName });
    }
}
