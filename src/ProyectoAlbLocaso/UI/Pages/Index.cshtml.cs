using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace FrontUI.Pages;

[Authorize]
[ResponseCache(Duration = 0,Location = ResponseCacheLocation.None,NoStore = true)]
public class IndexModel : PageModel
{
    private readonly IWebHostEnvironment _environment;

    public IndexModel(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public IReadOnlyList<string> ImportedAlbums { get; private set; } = [];

    public void OnGet()
    {
        var albumRoot = Path.Combine(_environment.WebRootPath, "album");
        if (!Directory.Exists(albumRoot))
            return;

        ImportedAlbums = Directory.EnumerateDirectories(albumRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && !name.StartsWith(".import-", StringComparison.Ordinal))
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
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
