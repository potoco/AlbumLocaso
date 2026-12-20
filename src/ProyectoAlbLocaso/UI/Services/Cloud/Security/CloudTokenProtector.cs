using Microsoft.AspNetCore.DataProtection;

namespace FrontUI.Services.Cloud.Security;

public sealed class CloudTokenProtector
{
    private readonly IDataProtector _protector;

    public CloudTokenProtector(
        IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector(
            "FrontUI.CloudStorage.OAuthTokens.v1");
    }

    public string Protect(string token)
    {
        return _protector.Protect(token);
    }

    public string Unprotect(string protectedToken)
    {
        return _protector.Unprotect(protectedToken);
    }
}