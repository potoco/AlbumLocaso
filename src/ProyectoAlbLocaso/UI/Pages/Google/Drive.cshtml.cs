using FrontUI.Models.Cloud;
using FrontUI.Services.Cloud;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages.Google;

public class DriveModel : PageModel
{
    private readonly ICloudStorageService _cloudStorage;
    
    public IEnumerable<CloudFile> MediaFiles { get; set; } = Enumerable.Empty<CloudFile>();
    public string? CurrentFolderId { get; private set; }
    public string CurrentFolderName { get; private set; } = "Carpeta";

    public DriveModel(ICloudStorageService cloudStorage)
    {
        _cloudStorage = cloudStorage;
    }

    public IEnumerable<CloudFolder> Folders { get; set; }
        = Enumerable.Empty<CloudFolder>();

    public async Task<IActionResult> OnGetAsync(
        string? folderId, string? folderName)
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
}
