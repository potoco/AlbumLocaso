using FrontUI.Models.Cloud;
using Microsoft.AspNetCore.Identity;

namespace FrontUI.Models.Identity;

public class ApplicationUser : IdentityUser
{
    public DateTimeOffset CreatedAt { get; set; }        = DateTimeOffset.UtcNow;
    public ICollection<CloudConnection> CloudConnections     { get; set; } = new List<CloudConnection>();
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
}