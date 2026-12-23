using FrontUI.Data;
using FrontUI.Models.Identity;
using FrontUI.Services.Cloud;
using FrontUI.Services.Cloud.Google;
using FrontUI.Services.Cloud.Memory;
using FrontUI.Services.Cloud.Security;
using FrontUI.Services.Cloud.SqlServer;
using FrontUI.Services;
using FrontUI.Services.Album;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Serilog;


var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .WriteTo.Console()
    .WriteTo.File(
        context.Configuration["Serilog:FilePath"] ?? "logs/album-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        shared: true));

builder.Services.AddHttpContextAccessor();

// ============================================================
// DATABASE
// ============================================================

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    options.UseSqlServer(
        builder.Configuration.GetConnectionString(
            "DefaultConnection"));
});


// ============================================================
// NUEVO: ASP.NET CORE IDENTITY
// ============================================================

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();


// ============================================================
// DATA PROTECTION
// ============================================================

builder.Services.AddDataProtection().SetApplicationName("FrontUI");

builder.Services.AddSingleton<CloudTokenProtector>();


// ============================================================
// CLOUD SERVICES
// ============================================================

builder.Services.AddScoped<GoogleOAuthService>();

builder.Services.AddScoped<
    ICloudConnectionStore,
    SqlCloudConnectionStore>();

builder.Services.AddScoped<
    ICloudStorageService,
    GoogleDriveService>();
builder.Services.AddScoped<AlbumCatalog>();
builder.Services.AddSingleton<AlbumStoragePaths>();
builder.Services.AddSingleton<AlbumTV>();


// ============================================================
// AUTHENTICATION
// ============================================================

builder.Services.AddAuthentication()

    // ========================================================
    // GOOGLE DRIVE - COOKIE TEMPORAL
    // ========================================================

    .AddCookie("GoogleDriveTemp", options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
    })


    // ========================================================
    // GOOGLE DRIVE - OAUTH
    // Solicita acceso y verifica que Drive pertenezca al usuario autenticado.
    // ========================================================

    .AddOAuth("GoogleDrive", options =>
    {
        options.SignInScheme = "GoogleDriveTemp";

        options.ClientId =
            builder.Configuration["GoogleOAuth:ClientId"]
            ?? throw new InvalidOperationException(
                "Falta GoogleOAuth:ClientId");

        options.ClientSecret =
            builder.Configuration["GoogleOAuth:ClientSecret"]
            ?? throw new InvalidOperationException(
                "Falta GoogleOAuth:ClientSecret");

        options.CallbackPath = "/Google/Callback";

        options.AuthorizationEndpoint =
            "https://accounts.google.com/o/oauth2/v2/auth";

        options.TokenEndpoint =
            "https://oauth2.googleapis.com/token";

        options.UsePkce = true;

        options.SaveTokens = false;

        options.Scope.Add(
            "https://www.googleapis.com/auth/drive.readonly");

        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            if (context.Properties.Items.TryGetValue("ExpectedEmail", out var expectedEmail) &&
                !string.IsNullOrWhiteSpace(expectedEmail))
            {
                context.Response.Redirect(QueryHelpers.AddQueryString(
                    context.RedirectUri, "login_hint", expectedEmail));
            }
            else
            {
                context.Response.Redirect(context.RedirectUri);
            }

            return Task.CompletedTask;
        };

        options.Events.OnCreatingTicket = async context =>
        {
            // 1. Recuperamos la sesión principal de nuestra aplicación
            var authResult = await context.HttpContext.AuthenticateAsync(
                IdentityConstants.ApplicationScheme);


            if (!authResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "El usuario no tiene una sesión activa.");
            }

            // 2. Obtenemos el identificador interno del usuario
            var userId = authResult.Principal?
                .FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(userId))
            {
                throw new InvalidOperationException(
                    "No se encontró el identificador del usuario.");
            }

            var signedInEmail = authResult.Principal?.FindFirstValue(ClaimTypes.Email);
            context.Properties.Items.TryGetValue("ExpectedEmail", out var expectedEmail);
            if (string.IsNullOrWhiteSpace(signedInEmail) ||
                !string.Equals(signedInEmail, expectedEmail, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "La sesión cambió durante la autorización de Google Drive.");
            }

            var accessToken = context.AccessToken
                ?? throw new InvalidOperationException("Google no devolvió un token.");

            using var drive = new DriveService(new BaseClientService.Initializer
            {
                HttpClientInitializer = GoogleCredential.FromAccessToken(accessToken),
                ApplicationName = "FrontUI"
            });
            var aboutRequest = drive.About.Get();
            aboutRequest.Fields = "user(emailAddress)";
            var about = await aboutRequest.ExecuteAsync(context.HttpContext.RequestAborted);
            if (!string.Equals(about.User?.EmailAddress, signedInEmail,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "La cuenta de Google Drive no coincide con la sesión iniciada.");
            }

            // 3. Recuperamos nuestro servicio
            var service = context.HttpContext.RequestServices
                .GetRequiredService<GoogleOAuthService>();

            // 4. Guardamos la conexión de Google Drive
            var connectionId = await service.AcceptAuthorizationAsync(
                userId,
                accessToken,
                context.ExpiresIn,
                context.HttpContext.RequestAborted
            );

            // 5. Incorporamos el identificador de la conexión
            context.Identity!.AddClaim(
                new Claim(
                    "CloudConnectionId",
                    connectionId.ToString()
                )
            );
        };

        options.Events.OnRemoteFailure = context =>
        {
            context.Response.Redirect("/Index?driveError=1");
            context.HandleResponse();
            return Task.CompletedTask;
        };


    })


    // ========================================================
    // NUEVO: GOOGLE LOGIN
    // AUTENTICACION DE USUARIOS CON IDENTITY
    // ========================================================

    .AddGoogle("GoogleLogin", options =>
    {
        options.ClientId =
            builder.Configuration[
                "GoogleOAuth:ClientId"]
            ?? throw new InvalidOperationException(
                "Falta GoogleOAuth:ClientId");

        options.ClientSecret =
            builder.Configuration[
                "GoogleOAuth:ClientSecret"]
            ?? throw new InvalidOperationException(
                "Falta GoogleOAuth:ClientSecret");

        // Cookie temporal de ASP.NET Core Identity
        options.SignInScheme =
            IdentityConstants.ExternalScheme;

        // Callback exclusivo para iniciar sesión
        options.CallbackPath = "/signin-google";

        // No necesitamos guardar los tokens de Google
        options.SaveTokens = false;

        // Google Authentication solicita por defecto
        // los scopes openid, profile y email.

        options.ClaimActions.MapJsonKey("email_verified", "verified_email");

        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            if (context.Properties.Items.TryGetValue("ExpectedEmail", out var expectedEmail) &&
                !string.IsNullOrWhiteSpace(expectedEmail))
            {
                context.Response.Redirect(QueryHelpers.AddQueryString(
                    context.RedirectUri, "login_hint", expectedEmail));
            }
            else
            {
                context.Response.Redirect(QueryHelpers.AddQueryString(
                    context.RedirectUri, "prompt", "select_account"));
            }
            return Task.CompletedTask;
        };
    });

// ============================================================
// RAZOR PAGES
// ============================================================

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Login");
    options.Conventions.AllowAnonymousToPage("/EnConstruccion");
    options.Conventions.AllowAnonymousToPage("/Album");
});
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Login";
    options.AccessDeniedPath = "/AccesoDenegado";

    options.Cookie.Name = "MiAplicacion.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;
});

// Autorización
builder.Services.AddAuthorization();


// ============================================================
// BUILD
// ============================================================

var app = builder.Build();
app.Services.GetRequiredService<AlbumStoragePaths>()
    .MigrateLegacy(app.Services.GetRequiredService<ILogger<AlbumStoragePaths>>());


// ============================================================
// MIDDLEWARE
// ============================================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapRazorPages()
   .WithStaticAssets();

app.Run();
