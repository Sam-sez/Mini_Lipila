namespace MiniLipila.Models;

// The role names, written once. Use these everywhere instead of typing the text.
// Admin  = platform operator, created by seeding or promoted by an admin.
// Merchant = a user who runs a merchant (linked by MerchantId).
public static class Roles
{
    public const string Admin = "Admin";
    public const string Merchant = "Merchant";

    public static readonly string[] All = [Admin, Merchant];
}