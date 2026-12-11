namespace MiniLipila.Models.Requests;

// A business applying to join the platform on its own.
// The applicant also becomes the merchant's first (owner) user.
public class MerchantApplicationRequest
{
    // the business
    public string Name { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public MerchantType? Type { get; set; }

    // the owner's login, chosen by the applicant
    public string OwnerEmail { get; set; } = string.Empty;
    public string OwnerPassword { get; set; } = string.Empty;

    // the owner's actual name, so people are not just emails
    public string OwnerFullName { get; set; } = string.Empty;
}
