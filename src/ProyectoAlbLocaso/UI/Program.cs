using FrontUI.Services.Cloud;
using FrontUI.Services.Cloud.Google;
using FrontUI.Services.Cloud.Memory;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<ICloudConnectionStore,MemoryCloudConnectionStore>();
builder.Services.AddScoped<GoogleOAuthService>();
builder.Services.AddScoped<ICloudStorageService, GoogleDriveService>();

builder.Services.AddAuthentication()
    .AddCookie("GoogleDriveTemp", options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
    })
    .AddOAuth("GoogleDrive", options =>
    {
        options.SignInScheme = "GoogleDriveTemp";

        options.ClientId = builder.Configuration["GoogleOAuth:ClientId"]
            ?? throw new InvalidOperationException("Falta GoogleOAuth:ClientId");
        options.ClientSecret = builder.Configuration["GoogleOAuth:ClientSecret"]
            ?? throw new InvalidOperationException("Falta GoogleOAuth:ClientSecret");

        options.CallbackPath = "/Google/Callback";
        options.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        options.TokenEndpoint = "https://oauth2.googleapis.com/token";

        options.UsePkce = true;
        options.SaveTokens = false;
        options.Scope.Add("https://www.googleapis.com/auth/drive.metadata.readonly");

        //options.Events.OnCreatingTicket = async context =>
        //{
        //    var service = context.HttpContext.RequestServices
        //        .GetRequiredService<GoogleOAuthService>();

        //    await service.AcceptAuthorizationAsync(
        //        context.AccessToken
        //            ?? throw new InvalidOperationException(
        //                "Google no devolvió un token."),
        //        context.ExpiresIn,
        //        context.HttpContext.RequestAborted
        //    );
        //};
        options.Events.OnCreatingTicket = async context =>
        {
            var service = context.HttpContext.RequestServices
                .GetRequiredService<GoogleOAuthService>();

            var connectionId = await service.AcceptAuthorizationAsync(
                context.AccessToken
                    ?? throw new InvalidOperationException(
                        "Google no devolvió un token."),
                context.ExpiresIn,
                context.HttpContext.RequestAborted
            );

            context.Identity!.AddClaim(
                new System.Security.Claims.Claim(
                    "CloudConnectionId",
                    connectionId.ToString()
                )
            );
        };


    });


builder.Services.AddRazorPages();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
