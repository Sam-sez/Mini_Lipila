namespace MiniLipila.Models.Responses;

public class MeResponse
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public List<string> Roles { get; set; } = new();
    public bool Deleted { get; set; }
    public MeMerchant? Merchant { get; set; }
}

public class MeMerchant
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public MerchantStatus Status { get; set; }
}
