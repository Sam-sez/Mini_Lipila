using Flurl;
using Flurl.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Lipila;


namespace MiniLipila.Services;

public class PaymentStatusJob(
    AppDbContext db,
    IConfiguration config,
    IOptions<LipilaSettings> lipila,
    ILogger<PaymentStatusJob> logger)
{
    // PaymentSettlementGrain calls this on every reminder tick. It finds old-enough
    // pending payments and settles each one. The next tick is the retry.
    public async Task CheckPendingPaymentsAsync()
    {
        // skip payments created in the last 30 seconds, Lipila may still be processing them
        var cutoff = DateTimeOffset.UtcNow.AddSeconds(-30);

        var pendingIds = await db.Payments
            .AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < cutoff)
            .Select(p => p.Id)
            .ToListAsync();

        logger.LogInformation("Found {Count} pending payments to check", pendingIds.Count);

        foreach (var id in pendingIds)
            await SettleAsync(id);
    }

    private async Task SettleAsync(Guid id)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (payment is null || payment.Status != PaymentStatus.Pending)
            return;
        if (payment.CreatedAt < DateTimeOffset.UtcNow.AddHours(-24))
            logger.LogError("Payment {PaymentId} has been Pending for more than 24 hours", payment.Id);
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["PaymentId"] = payment.Id });

        var apiKey = config["Lipila:ApiKey"]
                     ?? throw new InvalidOperationException("Lipila:ApiKey is not set");

        var path = payment.Type == PaymentType.Collection
            ? lipila.Value.CollectionStatusPath
            : lipila.Value.DisbursementStatusPath;

        LipilaPaymentResponse result;
        try
        {
            result = await $"{lipila.Value.BaseUrl}{path}"
                .SetQueryParam("referenceId", payment.Id.ToString())
                .WithHeader("x-api-key", apiKey)
                .GetJsonAsync<LipilaPaymentResponse>();
        }
        catch (FlurlHttpException ex) when (ex.StatusCode == 404)
        {
            logger.LogInformation(
                "Lipila has no record of payment {PaymentId} yet (404), leaving Pending",
                payment.Id);
            return;
        }
        catch (FlurlHttpException ex)
        {
            // one bad payment must not stop the others; it stays Pending for the next run
            logger.LogWarning(ex, "Status check failed for payment {PaymentId}", payment.Id);
            return;
        }

        var newStatus = result.Status switch
        {
            "Successful" => PaymentStatus.Successful,
            "Failed" => PaymentStatus.Failed,
            _ => PaymentStatus.Pending
        };

        if (newStatus == PaymentStatus.Pending)
            return;

        await using var tx = await db.Database.BeginTransactionAsync();

        // only one caller can move it away from Pending (same guard as your endpoints)
        var changed = await db.Payments
            .Where(p => p.Id == payment.Id && p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, newStatus)
                .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow));

        if (changed == 1)
        {
            // collection succeeded -> credit; disbursement failed -> refund
            var moveMoney =
                (payment.Type == PaymentType.Collection && newStatus == PaymentStatus.Successful) ||
                (payment.Type == PaymentType.Disbursement && newStatus == PaymentStatus.Failed);

            if (moveMoney)
            {
                await db.Wallets
                    .Where(w => w.Id == payment.WalletId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(w => w.Balance, w => w.Balance + payment.Amount));
            }

            logger.LogInformation("Payment {PaymentId} settled as {Status}", payment.Id, newStatus);
        }

        await tx.CommitAsync();
    }
}