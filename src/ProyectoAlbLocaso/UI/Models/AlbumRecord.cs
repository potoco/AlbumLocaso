namespace FrontUI.Models;

public sealed class AlbumRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string FolderName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? PhotoMetadataJson { get; set; }
}
