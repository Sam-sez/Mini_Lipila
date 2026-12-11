using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Services;

namespace MiniLipila.Services;

// PaymentSettlementGrain calls this on every reminder tick. It finds old-enough
// pending payments and settles each one. The next tick is the retry.
public class PaymentStatusJob(
    AppDbContext db,
    LipilaClient lipila,
    ILogger<PaymentStatusJob> logger)
{
    public async Task CheckPendingPaymentsAsync()
    {
        // skip payments created in the last 30 seconds, Lipila may still be processing them
        var cutoff = DateTimeOffset.UtcNow.AddSeconds(-30);

        var pendingIds = await db.Payments
            .AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < cutoff)
            .Select(p => p.Id)
            .ToListAsync();

        logger.LogInformation(
            "[Settlement] Run started: {Count} pending payments to check", pendingIds.Count);

        foreach (var id in pendingIds)
            await SettleAsync(id);

        logger.LogInformation("[Settlement] Run finished");
    }

    private async Task SettleAsync(Guid id)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (payment is null || payment.Status != PaymentStatus.Pending)
            return;
        if (payment.CreatedAt < DateTimeOffset.UtcNow.AddHours(-24))
            logger.LogError(
                "[{Type}] Payment {PaymentId} has been Pending for more than 24 hours",
                payment.Type, payment.Id);

        using var scope = logger.BeginScope(new Dictionary<string, object> { ["PaymentId"] = payment.Id });

        // 1. ask Lipila what happened
        var result = await lipila.CheckStatusAsync(payment, CancellationToken.None);

        // 2. no decision yet: leave it Pending, the next tick asks again
        if (result.Outcome != LipilaCallOutcome.Ok || result.Status == PaymentStatus.Pending)
            return;

        var newStatus = result.Status;

        // 3. settle: only one caller can move the payment away from Pending
        await using var tx = await db.Database.BeginTransactionAsync();

        // collection succeeded -> credit; disbursement failed -> refund
        var moveMoney =
            (payment.Type == PaymentType.Collection && newStatus == PaymentStatus.Successful) ||
            (payment.Type == PaymentType.Disbursement && newStatus == PaymentStatus.Failed);

        var changed = await db.Payments
            .Where(p => p.Id == payment.Id && p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, newStatus)
                .SetProperty(p => p.TransitionNote,
                    $"settle:{newStatus} (Lipila said: {result.RawStatus}), wallet moved: {moveMoney}")
                .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));

        if (changed == 1)
        {
            if (moveMoney)
            {
                await db.Wallets
                    .Where(w => w.Id == payment.WalletId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(w => w.Balance, w => w.Balance + payment.Amount));
            }

            logger.LogInformation(
                "[{Type}] Payment {PaymentId} settled as {Status} (Lipila said: {LipilaStatus}), wallet moved={WalletMoved}",
                payment.Type, payment.Id, newStatus, result.RawStatus, moveMoney);
        }

        await tx.CommitAsync();
    }
}
