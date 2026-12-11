using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Merchants.Endpoints;

public class GetMerchantWalletsEndpoint(AppDbContext db) : EndpointWithoutRequest<List<WalletResponse>>
{
    public override void Configure()
    {
        Get("{id}/wallets");
        Group<WalletsGroup>();
        Summary(s =>
        {
            s.Description = "`this fetches the wallets under this merchant`";
            s.Summary = "Fetch all wallets of merchant";
        });
        Roles(MiniLipila.Models.Roles.Merchant, MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<Guid>("id");

        if (!User.CanAccess(id))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var merchantExists = await db.Merchants.AnyAsync(m => m.Id == id, ct);
        if (!merchantExists)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var wallets = await db.Wallets
            .Where(w => w.MerchantId == id)
            .Select(w => new WalletResponse { Id = w.Id, Balance = w.Balance })
            .ToListAsync(ct);

        await Send.OkAsync(wallets, ct);
    }
}
