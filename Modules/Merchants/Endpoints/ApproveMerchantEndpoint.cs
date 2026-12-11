using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;
using MiniLipila.Modules.Merchants;

namespace MiniLipila.Modules.Merchants.Endpoints;

// The admin half of the hybrid onboarding: one call flips a
// PendingApproval merchant into a fully working one.
public class ApproveMerchantEndpoint(AppDbContext db, ILogger<ApproveMerchantEndpoint> logger)
    : EndpointWithoutRequest<MerchantResponse>
{
    public override void Configure()
    {
        Post("{id}/approve");
        Group<MerchantsGroup>();
        Summary(s =>
        {
            s.Description = "`this activates a merchant that applied on its own. Only PendingApproval merchants can be approved`";
            s.Summary = "Approve a merchant";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<Guid>("id");

        var changed = await db.Merchants
            .Where(m => m.Id == id && m.Status == MerchantStatus.PendingApproval)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MerchantStatus.Active), ct);

        if (changed == 0)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var merchant = await db.Merchants
            .AsNoTracking()
            .FirstAsync(m => m.Id == id, ct);

        logger.LogInformation(
            "[Merchant] Approved: name={Name} merchantId={MerchantId}", merchant.Name, merchant.Id);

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
