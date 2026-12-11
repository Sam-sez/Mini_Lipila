using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Transactions.Disbursements.Endpoints;

public class InitiateDisbursementEndpoint(
    AppDbContext db,
    CustomerResolver resolver,
    LipilaClient lipila,
    ILogger<InitiateDisbursementEndpoint> logger)
    : Endpoint<DisbursementReq, DisbursementResponse>
{
    public override void Configure()
    {
        Post("mobile-money");
        Group<DisbursementsGroup>();
        Summary(s =>
        {
            s.Description = "`this takes money out of a merchant's wallet and sends it to any mobile money number through Lipila`";
            s.Summary = "Start a disbursement";
        });
        Roles(MiniLipila.Models.Roles.Merchant, MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(DisbursementReq req, CancellationToken ct)
    {
        // 0. a merchant user may only pay out from their own merchant, checked before anything else
        if (!User.CanAccess(req.MerchantId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        // 1. the merchant must be Active: pending or rejected merchants move no money
        var merchantActive = await db.Merchants
            .AnyAsync(m => m.Id == req.MerchantId && m.Status == MerchantStatus.Active, ct);
        if (!merchantActive)
        {
            AddError("This merchant is not active. Disbursements are locked until an admin approves it.");
            await Send.ErrorsAsync(403, ct);
            return;
        }

        // 2. the request was already checked by DisbursementReqValidator
        var phone = Phone.ToLipilaFormat(req.AccountNumber)!;
        var narration = req.Narration.Trim();

        // 3. the wallet must exist AND belong to this merchant (this also proves the merchant exists)
        var walletExists = await db.Wallets
            .AnyAsync(w => w.Id == req.WalletId && w.MerchantId == req.MerchantId, ct);
        if (!walletExists)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        // 4. find or create the customer, and link this merchant to them.
        //    This runs BEFORE any money moves, so a bad number costs nothing.
        var resolved = await resolver.ResolveAsync(req.MerchantId, phone, ct);
        if (resolved.Customer is null)
        {
            if (resolved.Status == KycStatus.NotFound)
            {
                AddError("This number is not registered on mobile money.");
                await Send.ErrorsAsync(400, ct);
            }
            else
            {
                AddError("We could not verify this number right now. Please try again.");
                await Send.ErrorsAsync(502, ct);
            }
            return;
        }

        // 5. take the money out and save the payment as Pending, together or not at all
        var payment = new Payment
        {
            MerchantId = req.MerchantId,
            WalletId = req.WalletId,
            CustomerId = resolved.Customer.Id,
            Amount = req.Amount,
            AccountNumber = phone,
            Narration = narration,
            Status = PaymentStatus.Pending,
            Type = PaymentType.Disbursement
        };

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // only works if the wallet has enough money
            var taken = await db.Wallets
                .Where(w => w.Id == req.WalletId && w.Balance >= req.Amount)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(w => w.Balance, w => w.Balance - req.Amount), ct);

            if (taken == 0)
            {
                AddError("Not enough money in this wallet");
                await Send.ErrorsAsync(400, ct);
                return;
            }

            await db.Payments.AddAsync(payment, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        // every log line from here on carries the PaymentId
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["PaymentId"] = payment.Id });
        logger.LogInformation(
            "[Disbursement] Created: amount={Amount} ZMW merchantId={MerchantId} walletId={WalletId} phone={Phone} debit=done",
            payment.Amount, payment.MerchantId, payment.WalletId, "260***" + phone[^4..]);

        // 6. send it to Lipila
        var result = await lipila.RequestDisbursementAsync(payment, ct);

        if (result.Outcome == LipilaCallOutcome.Rejected)
        {
            // Lipila clearly refused it: mark Failed and give the money back, once
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var changed = await db.Payments
                .Where(p => p.Id == payment.Id && p.Status == PaymentStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Status, PaymentStatus.Failed)
                    .SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow), ct);

            if (changed == 1)
            {
                await db.Wallets
                    .Where(w => w.Id == payment.WalletId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(w => w.Balance, w => w.Balance + payment.Amount), ct);
            }

            await tx.CommitAsync(ct);

            // logged after the refund is committed, so the message is true
            logger.LogError(
                "[Disbursement] Rejected by Lipila, wallet refunded: status={Status} reason={Reason}",
                result.StatusCode, result.Reason);

            AddError($"Lipila rejected the request (status {result.StatusCode}): {result.Reason}");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        if (result.Outcome == LipilaCallOutcome.Unavailable)
        {
            // no clear answer: we do not know what happened, so leave it Pending
            logger.LogWarning(
                "[Disbursement] Lipila gave no clear answer (status {Status}), payout left Pending, money held",
                result.StatusCode);

            AddError("Lipila did not give a clear answer. The payout is left Pending and the money stays held until it is checked.");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        // 7. reply. The status stays Pending until we check it with Lipila.
        await Send.ResponseAsync(new DisbursementResponse
        {
            PaymentId = payment.Id,
            Status = payment.Status.ToString(),
            Amount = payment.Amount,
            Message = string.IsNullOrWhiteSpace(result.Message)
                ? "Payout request sent."
                : result.Message,
            Created = payment.CreatedAt.ToOffset(TimeSpan.FromHours(2)).ToString("dd MMM yyyy, HH:mm")
        }, 201, ct);
    }
}
