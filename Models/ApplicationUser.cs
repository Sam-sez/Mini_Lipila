using Microsoft.AspNetCore.Identity;

namespace MiniLipila.Models;

// A person who can log in to Mini Lipila.
// Identity already provides Id, Email, UserName and PasswordHash.
public class ApplicationUser : IdentityUser
{
    // the merchant this user runs; null for Admins (and platform staff)
    public Guid? MerchantId { get; set; }
    public Merchant? Merchant { get; set; }

    // the person's actual name; users are not just emails
    public string? FullName { get; set; }

    // soft-delete: set when an admin disables the account, never a hard row delete
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}