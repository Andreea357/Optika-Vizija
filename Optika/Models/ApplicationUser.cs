using Microsoft.AspNetCore.Identity;

namespace Optika.Models;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string? City { get; set; }
    public string? Address { get; set; }
}
