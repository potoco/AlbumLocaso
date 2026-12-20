using FrontUI.Models.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace FrontUI.Pages;

public class LoginModel : PageModel
{
    public bool ShowSignInError => Request.Query["error"] == "1";
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public LoginModel(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    public IActionResult OnPostGoogle()
    {
        var redirectUrl = Url.Page(
            "/Login",
            pageHandler: "GoogleCallback"
        );

        var properties =
            _signInManager.ConfigureExternalAuthenticationProperties(
                "GoogleLogin",
                redirectUrl
            );

        return Challenge(properties, "GoogleLogin");
    }

    public async Task<IActionResult> OnGetGoogleCallbackAsync()
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();

        if (info == null)
            return RedirectToPage("/Login");

        // 1. Buscar si ya existe el usuario vinculado a Google.
        var result = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider,
            info.ProviderKey,
            isPersistent: false,
            bypassTwoFactor: false
        );

        if (result.Succeeded)
            return RedirectToPage("/Index");

        // No registrar automáticamente si existe un bloqueo
        // u otra condición que impida iniciar sesión.
        if (result.IsLockedOut ||
            result.IsNotAllowed ||
            result.RequiresTwoFactor)
        {
            return RedirectToPage("/Login", new { error = 1 });
        }

        // 2. Obtener el correo.
        var email = info.Principal.FindFirstValue(
            ClaimTypes.Email
        );

        if (string.IsNullOrWhiteSpace(email))
            return RedirectToPage("/Login", new { error = 1 });

        // 3. Comprobar si ya existe una cuenta con ese correo.
        // No vinculamos identidades automáticamente por email.
        var existingUser = await _userManager.FindByEmailAsync(email);

        if (existingUser != null)
            return RedirectToPage("/Login", new { error = 1 });

        // 4. Crear usuario interno.
        var user = new ApplicationUser
        {
            UserName = Guid.NewGuid().ToString("N"),
            Email = email,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user);

        if (!createResult.Succeeded)
            return RedirectToPage("/Login", new { error = 1 });

        // 5. Asociar Google con nuestro usuario.
        var loginResult = await _userManager.AddLoginAsync(
            user,
            info
        );

        if (!loginResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            return RedirectToPage("/Login", new { error = 1 });
        }

        // 6. Crear sesión.
        await _signInManager.SignInAsync(
            user,
            isPersistent: false
        );

        // 7. Entrar a FrontUI.
        return RedirectToPage("/Index");
    }
}
