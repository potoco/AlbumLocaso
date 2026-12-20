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
    public void OnGet()
    {
        var autenticado = User.Identity?.IsAuthenticated;

        var esquema = User.Identity?.AuthenticationType;

        var userId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);
    }
    public IActionResult OnPostConnectGoogle()
    {
        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Page("/Google/Drive")
        };

        return Challenge(properties, "GoogleDrive");
    }
}
