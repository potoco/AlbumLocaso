using FrontUI.Models.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages;

public class LogoutModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;

    public LogoutModel(
        SignInManager<ApplicationUser> signInManager)
    {
        _signInManager = signInManager;
    }


    public async Task<IActionResult> OnPostLogoutAsync()
    {

        await _signInManager.SignOutAsync();
        await HttpContext.SignOutAsync("GoogleDriveTemp");

        return RedirectToPage("/Login");
    }



    public void OnGet()
    {
    }
}
