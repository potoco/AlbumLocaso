using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages;

public class IndexModel : PageModel
{
    public void OnGet()
    {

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
