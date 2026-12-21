using FrontUI.Models.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;

namespace FrontUI.Pages;

public class LoginModel : PageModel
{
    public bool ShowSignInError => Request.Query["error"] == "1";
    [BindProperty]
    [Required(ErrorMessage = "Ingresa tu correo electrónico.")]
    [EmailAddress(ErrorMessage = "Ingresa un correo electrónico válido.")]
    [StringLength(256, ErrorMessage = "El correo electrónico es demasiado largo.")]
    public string Email { get; set; } = string.Empty;

    public bool HasCheckedEmail { get; private set; }
    public bool AccountExists { get; private set; }
    public string? RegisteredProvider { get; private set; }
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public LoginModel(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    public IActionResult OnGet()
    {
        return User.Identity?.IsAuthenticated == true
            ? RedirectToPage("/Index")
            : Page();
    }

    public async Task<IActionResult> OnPostCheckEmailAsync()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Index");

        Email = Email?.Trim() ?? string.Empty;

        if (!ModelState.IsValid)
            return Page();

        var user = await _userManager.FindByEmailAsync(Email);
        HasCheckedEmail = true;
        AccountExists = user != null;

        if (user != null)
        {
            var logins = await _userManager.GetLoginsAsync(user);
            RegisteredProvider = logins
                .Select(login => login.LoginProvider)
                .FirstOrDefault(provider => provider is "GoogleLogin" or "MicrosoftLogin" or "AppleLogin");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostGoogleAsync()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Index");

        Email = Email?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(Email))
        {
            if (Email.Length > 256 || !new EmailAddressAttribute().IsValid(Email))
                return RedirectToPage("/Login", new { error = 1 });

            var existingUser = await _userManager.FindByEmailAsync(Email);
            if (existingUser != null)
            {
                var logins = await _userManager.GetLoginsAsync(existingUser);
                if (!logins.Any(login => login.LoginProvider == "GoogleLogin"))
                    return RedirectToPage("/Login", new { error = 1 });
            }
        }

        var redirectUrl = Url.Page(
            "/Login",
            pageHandler: "GoogleCallback"
        );

        var properties =
            _signInManager.ConfigureExternalAuthenticationProperties(
                "GoogleLogin",
                redirectUrl
            );

        if (!string.IsNullOrEmpty(Email))
            properties.Items["ExpectedEmail"] = Email;

        return Challenge(properties, "GoogleLogin");
    }

    public async Task<IActionResult> OnGetGoogleCallbackAsync()
    {
        var info = await _signInManager.GetExternalLoginInfoAsync();

        if (info == null)
            return RedirectToPage("/Login");

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            return RedirectToPage("/Login", new { error = 1 });
        }

        string? expectedEmail = null;
        var hasExpectedEmail = info.AuthenticationProperties?.Items.TryGetValue("ExpectedEmail", out expectedEmail) == true;
        if (hasExpectedEmail && !string.Equals(email, expectedEmail, StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToPage("/Login", new { error = 1 });
        }

        // 1. Buscar si ya existe el usuario vinculado a Google.
        var result = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider,
            info.ProviderKey,
            isPersistent: true,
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
        // 3. Comprobar si ya existe una cuenta con ese correo.
        // No vinculamos identidades automáticamente por email.
        var existingUser = await _userManager.FindByEmailAsync(email);

        if (existingUser != null)
            return RedirectToPage("/Login", new { error = 1 });

        var nombre = info.Principal.FindFirst(ClaimTypes.GivenName)?.Value;

        var apellido = info.Principal.FindFirst(ClaimTypes.Surname)?.Value;

        // 4. Crear usuario interno.
        var user = new ApplicationUser
        {
            UserName = Guid.NewGuid().ToString("N"),
            Email = email,
            FirstName = nombre,
            LastName = apellido,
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
        await _signInManager.SignInAsync(user,isPersistent: true);

        // 7. Entrar a FrontUI.
        return RedirectToPage("/Index");
    }
}
