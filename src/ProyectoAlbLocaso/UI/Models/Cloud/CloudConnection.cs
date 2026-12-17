namespace FrontUI.Models.Cloud;

public class CloudConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Provider { get; set; } = string.Empty;

    public string? AccountEmail { get; set; }

    public string AccessToken { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }
}