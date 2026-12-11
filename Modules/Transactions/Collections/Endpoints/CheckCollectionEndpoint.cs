using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Transactions.Collections.Endpoints;

public class CheckCollectionEndpoint(AppDbContext db, LipilaClient lipila)
    : EndpointWithoutRequest<CollectionStatusResponse>
{
    public override void Configure()
    {
        Get("{id}/status");
        Group<CollectionsGroup>();
        Summary(s =>
        {
            s.Description = "`this asks Lipila what happened to a collection, updates it, and credits the wallet once if it succeeded`";
            s.Summary = "Check a collection's status";
        });
        Roles(MiniLipila.Models.Roles.Merchant, MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        // 0. find the payment
        var id = Route<Guid>("id");

        var payment = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.Type == PaymentType.Collection, ct);
        if (payment is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        // 1. a merchant user may only check their own merchant's payments
        if (!User.CanAccess(payment.MerchantId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        // 2. already settled: do not ask again, and never touch the wallet again
        if (payment.Status != PaymentStatus.Pending)
        {
            await Send.OkAsync(new CollectionStatusResponse
            {
                PaymentId = payment.Id,
                OurStatus = payment.Status.ToString(),
                LipilaStatus = "not checked, already settled",
                WalletCredited = false,
                Message = "This payment is already settled."
            }, ct);
            return;
        }

        // 3. ask Lipila
        var result = await lipila.CheckStatusAsync(payment, ct);
        if (result.Outcome != LipilaCallOutcome.Ok)
        {
            if (result.Outcome == LipilaCallOutcome.NoRecord)
                AddError("Lipila has no record of this payment yet. It stays Pending.");
            else
                AddError("Lipila could not be asked right now. The payment stays Pending.");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        // 4. settle it: only one caller can move the payment away from Pending
        var credited = false;
        if (result.Status != PaymentStatus.Pending)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var changed = await db.Payments
                .Where(p => p.Id == payment.Id && p.Status == PaymentStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Status, result.Status)
                    .SetProperty(p => p.TransitionNote,
                        $"settle:{result.Status} (Lipila said: {result.RawStatus})")
                    .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow), ct);

            if (changed == 1 && result.Status == PaymentStatus.Successful)
            {
                await db.Wallets
                    .Where(w => w.Id == payment.WalletId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(w => w.Balance, w => w.Balance + payment.Amount), ct);
                credited = true;
            }

            await tx.CommitAsync(ct);
        }

        // 5. reply
        await Send.OkAsync(new CollectionStatusResponse
        {
            PaymentId = payment.Id,
            OurStatus = result.Status.ToString(),
            LipilaStatus = result.RawStatus,
            WalletCredited = credited,
            Message = result.Message
        }, ct);
    }
}
