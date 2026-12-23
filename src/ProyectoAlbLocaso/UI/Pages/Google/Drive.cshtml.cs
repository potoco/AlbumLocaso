using FrontUI.Models.Cloud;
using FrontUI.Services.Cloud;
using FrontUI.Services;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages.Google;

public class DriveModel : PageModel
{
    private readonly ICloudStorageService _cloudStorage;
    private readonly AlbumCatalog _catalog;
    
    public IEnumerable<CloudFile> MediaFiles { get; set; } = Enumerable.Empty<CloudFile>();
    public string? CurrentFolderId { get; private set; }
    public string CurrentFolderName { get; private set; } = "Carpeta";

    public DriveModel(ICloudStorageService cloudStorage, AlbumCatalog catalog)
    {
        _cloudStorage = cloudStorage;
        _catalog = catalog;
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
        var auth = await HttpContext.AuthenticateAsync("GoogleDriveTemp");
        if (!auth.Succeeded || !Guid.TryParse(auth.Principal?.FindFirst("CloudConnectionId")?.Value, out var connectionId))
            return RedirectToPage("/Index");

        try
        {
            var result = await _cloudStorage.ImportFolderAsync(connectionId, folderId, HttpContext.RequestAborted);
            var album = await _catalog.EnsureAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, result.FolderName, HttpContext.RequestAborted, result.PhotoMetadataJson);
            TempData["ImportSuccess"] = $"Se importaron {result.ImageCount} fotos de «{result.FolderName}» a AlbumKra. Código para TV: {album.Code}.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["ImportError"] = ex.Message;
        }
        catch (IOException)
        {
            TempData["ImportError"] = "No se pudo guardar el álbum. Comprobá el espacio disponible e intentá de nuevo.";
        }
        catch (UnauthorizedAccessException)
        {
            TempData["ImportError"] = "No se pudo guardar el álbum. Comprobá los permisos de la carpeta de destino.";
        }
        catch (global::Google.GoogleApiException)
        {
            TempData["ImportError"] = "No se pudieron descargar las fotos. Volvé a conectar Google Drive e intentá de nuevo.";
        }
        catch (DbUpdateException)
        {
            TempData["ImportError"] = "Las fotos se guardaron, pero no se pudo crear el código. Volvé al inicio para reintentar.";
        }

        return RedirectToPage("/Google/Drive", new { folderId = parentFolderId, folderName = parentFolderName });
    }
}
