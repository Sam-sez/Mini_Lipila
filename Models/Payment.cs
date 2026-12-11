using PostgresEnumExtension;

namespace MiniLipila.Models;

public class Payment : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Merchant? Merchant { get; set; }

    public Guid WalletId { get; set; }
    public Wallet? Wallet { get; set; }

    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; }
    public required string AccountNumber { get; set; } // the customer's phone number
    public string Narration { get; set; } = string.Empty;

    public Guid? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public PaymentType Type { get; set; }

    // Disbursements only: set once the wallet debit committed, so a refund
    // can be decided from data instead of being implied.
    public bool IsDebited { get; set; }

    // One line per state transition, e.g. "settle:Successful" or
    // "reject:Failed (Lipila 400)". Readable without the logs.
    public string TransitionNote { get; set; } = string.Empty;
}

[PostgresEnum]
public enum PaymentStatus
{
    Pending,
    Successful,
    Failed
}

[PostgresEnum]
public enum PaymentType
{
    Collection,
    Disbursement
}