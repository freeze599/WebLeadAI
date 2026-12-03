
using Microsoft.AspNetCore.Identity;

namespace WebLeadAI.Models;

public class ApplicationUser : IdentityUser
{
    public DateTime CreatedAtUtc { get; set; }
        = DateTime.UtcNow;
}
