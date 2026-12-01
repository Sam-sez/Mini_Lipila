using System.Text.Json.Serialization;
using PostgresEnumExtension;

namespace MiniLipila.Models;

public class Merchant : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    public List<Wallet> Wallets { get; set; } = new();
    public List<Customer> Customers { get; set; } = new();

    public MerchantType Type { get; set; }
}

[PostgresEnum]
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MerchantType
{
    SoleProprietor,
    Partnership
}