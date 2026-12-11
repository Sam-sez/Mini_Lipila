using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;

namespace MiniLipila.Modules.Merchants.Endpoints;

// The admin's review queue: one call, only the applications that
// are waiting for a decision, nothing else.
public class ListPendingMerchantsEndpoint(AppDbContext db)
    : EndpointWithoutRequest<List<MerchantResponse>>
{
    public override void Configure()
    {
        Get("pending");
        Group<MerchantsGroup>();
        Summary(s =>
        {
            s.Description = "`this lists only the merchants waiting for an approval decision`";
            s.Summary = "List pending merchant applications";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var merchants = await db.Merchants
            .AsNoTracking()
            .Where(m => m.Status == MerchantStatus.PendingApproval)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new MerchantResponse
            {
                Id = m.Id,
                Name = m.Name,
                AccountNumber = m.AccountNumber,
                Email = m.Email,
                Type = m.Type,
                Status = m.Status,
                Wallets = m.Wallets.Select(w => new WalletResponse
                {
                    Id = w.Id,
                    Balance = w.Balance
                }).ToList()
            })
            .ToListAsync(ct);

        await Send.OkAsync(merchants, ct);
    }
}
