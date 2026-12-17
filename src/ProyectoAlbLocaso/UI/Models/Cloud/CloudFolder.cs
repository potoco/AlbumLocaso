namespace FrontUI.Models.Cloud;

public class CloudFolder
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? ParentId { get; set; }
}
