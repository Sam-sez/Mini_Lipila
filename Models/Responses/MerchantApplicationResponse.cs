namespace MiniLipila.Models.Responses;

public class MerchantApplicationResponse
{
    public Guid MerchantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public MerchantStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
}
