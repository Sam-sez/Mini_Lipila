using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;

namespace MiniLipila.Modules.Merchants.Endpoints;

// The off-switch: freezes a live merchant. All money endpoints check
// merchant status on every request, so suspension takes effect instantly.
public class SuspendMerchantEndpoint(AppDbContext db, ILogger<SuspendMerchantEndpoint> logger)
    : EndpointWithoutRequest<MerchantResponse>
{
    public override void Configure()
    {
        Post("{id}/suspend");
        Group<MerchantsGroup>();
        Summary(s =>
        {
            s.Description = "`this suspends a live merchant. Collections and disbursements are refused immediately`";
            s.Summary = "Suspend a merchant";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<Guid>("id");

        var changed = await db.Merchants
            .Where(m => m.Id == id && m.Status == MerchantStatus.Active)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, MerchantStatus.Suspended), ct);

        if (changed == 0)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var merchant = await db.Merchants
            .AsNoTracking()
            .Include(m => m.Wallets)
            .FirstAsync(m => m.Id == id, ct);

        logger.LogWarning(
            "[Merchant] Suspended: name={Name} merchantId={MerchantId}", merchant.Name, merchant.Id);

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
