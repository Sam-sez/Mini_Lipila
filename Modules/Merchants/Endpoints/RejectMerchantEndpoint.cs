using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;
using MiniLipila.Modules.Merchants;

namespace MiniLipila.Modules.Merchants.Endpoints;

// An application the operator does not want. The merchant row stays
// (audit trail), but the status marks it dead and money endpoints keep refusing it.
public class RejectMerchantEndpoint(AppDbContext db, ILogger<RejectMerchantEndpoint> logger)
    : EndpointWithoutRequest<MerchantResponse>
{
    public override void Configure()
    {
        Post("{id}/reject");
        Group<MerchantsGroup>();
        Summary(s =>
        {
            s.Description = "`this rejects a merchant application. The merchant stays in the database as Rejected, but can never move money`";
            s.Summary = "Reject a merchant application";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<Guid>("id");

        var changed = await db.Merchants
            .Where(m => m.Id == id && m.Status == MerchantStatus.PendingApproval)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MerchantStatus.Rejected), ct);

        if (changed == 0)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var merchant = await db.Merchants
            .AsNoTracking()
            .FirstAsync(m => m.Id == id, ct);

        logger.LogInformation("[Merchant] Rejected: merchantId={MerchantId}", id);

        await Send.OkAsync(new MerchantResponse
        {
            Id = merchant.Id,
            Name = merchant.Name,
            AccountNumber = merchant.AccountNumber,
            Email = merchant.Email,
            Type = merchant.Type,
            Status = merchant.Status,
            Wallets = merchant.Wallets
                .Select(w => new WalletResponse { Id = w.Id, Balance = w.Balance })
                .ToList()
        }, ct);
    }
}
