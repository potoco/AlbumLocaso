namespace FrontUI.Models.Cloud;

public class CloudFile
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string MimeType { get; set; } = string.Empty;

    public string? ParentId { get; set; }

    public long? Size { get; set; }

    public string? WebViewLink { get; set; }
}