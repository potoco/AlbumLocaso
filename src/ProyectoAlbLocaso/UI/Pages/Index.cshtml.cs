using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;
using FrontUI.Services.Cloud;
using FrontUI.Services;
using FrontUI.Models;

namespace FrontUI.Pages;

[Authorize]
[ResponseCache(Duration = 0,Location = ResponseCacheLocation.None,NoStore = true)]
public class IndexModel : PageModel
{
    private readonly IWebHostEnvironment _environment;
    private readonly AlbumCatalog _catalog;

    public IndexModel(IWebHostEnvironment environment, AlbumCatalog catalog)
    {
        _environment = environment;
        _catalog = catalog;
    }

    public IReadOnlyList<AlbumRecord> ImportedAlbums { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var albumRoot = AlbumStoragePaths.ForUser(_environment, userId);
        if (!Directory.Exists(albumRoot))
            return;

        var folderNames = Directory.EnumerateDirectories(albumRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && !name.StartsWith(".import-", StringComparison.Ordinal))
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        var albums = new List<AlbumRecord>(folderNames.Length);
        foreach (var folderName in folderNames)
            albums.Add(await _catalog.EnsureAsync(userId!, folderName, HttpContext.RequestAborted));
        ImportedAlbums = albums;
    }
    public IActionResult OnPostConnectGoogle()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
            return Forbid();

        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Page("/Google/Drive")
        };
        properties.Items["ExpectedEmail"] = email;

        return Challenge(properties, "GoogleDrive");
    }
}
