namespace FrontUI.Models.Cloud;

public class CloudConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string UserId { get; set; } = string.Empty;

    public string Provider { get; set; } = string.Empty;

    public string ProviderAccountId { get; set; } = string.Empty;

    public string? AccountEmail { get; set; }

    public string AccessToken { get; set; } = string.Empty;

    public string? RefreshToken { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}