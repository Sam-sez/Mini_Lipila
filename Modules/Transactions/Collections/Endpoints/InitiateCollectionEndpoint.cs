using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Transactions.Collections.Endpoints;

public class InitiateCollectionEndpoint(
    AppDbContext db,
    CustomerResolver resolver,
    LipilaClient lipila,
    ILogger<InitiateCollectionEndpoint> logger)
    : Endpoint<CollectionReq, CollectionResponse>
{
    public override void Configure()
    {
        Post("/");
        Group<CollectionsGroup>();
        Summary(s =>
        {
            s.Description = "`this asks Lipila to collect money from a customer's mobile money into a merchant's wallet`";
            s.Summary = "Start a collection";
        });
        Roles(MiniLipila.Models.Roles.Merchant, MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CollectionReq req, CancellationToken ct)
    {
        // 0. a merchant user may only collect into their own merchant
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
            AddError("This merchant is not active. Collections are locked until an admin approves it.");
            await Send.ErrorsAsync(403, ct);
            return;
        }

        // 2. the request was already checked by CollectionReqValidator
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

        // 4. find or create the customer and link this merchant to them.
        //    This runs BEFORE the payment is saved, so a bad number leaves no trace.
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

        var customer = resolved.Customer;

        // 5. save the payment as Pending
        var payment = new Payment
        {
            MerchantId = req.MerchantId,
            WalletId = req.WalletId,
            CustomerId = customer.Id,
            Amount = req.Amount,
            AccountNumber = phone,
            Narration = narration,
            Status = PaymentStatus.Pending,
            Type = PaymentType.Collection,
            TransitionNote = "created:Pending"
        };

        await db.Payments.AddAsync(payment, ct);
        await db.SaveChangesAsync(ct);

        // every log line from here on carries the PaymentId
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["PaymentId"] = payment.Id });
        logger.LogInformation(
            "[Collection] Created: amount={Amount} ZMW merchantId={MerchantId} walletId={WalletId} phone={Phone}",
            payment.Amount, payment.MerchantId, payment.WalletId, "260***" + phone[^4..]);

        // 6. send it to Lipila so the customer's phone is asked to approve
        var result = await lipila.RequestCollectionAsync(payment, customer.Email, ct);

        if (result.Outcome == LipilaCallOutcome.Rejected)
        {
            // Lipila clearly refused: no money will ever arrive, so mark Failed.
            payment.Status = PaymentStatus.Failed;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            payment.TransitionNote = $"rejected:Failed (Lipila {result.StatusCode})";
            await db.SaveChangesAsync(ct);

            logger.LogError(
                "[Collection] Rejected by Lipila, marked Failed: status={Status} reason={Reason}",
                result.StatusCode, result.Reason);

            AddError($"Lipila rejected the request: {result.Reason}");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        if (result.Outcome == LipilaCallOutcome.Unavailable)
        {
            // no clear answer: leave Pending, the settlement job will ask Lipila later
            logger.LogWarning(
                "[Collection] Lipila gave no clear answer (status {Status}), payment left Pending",
                result.StatusCode);

            AddError("Lipila did not give a clear answer. The payment is left Pending and will be checked automatically.");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        // 7. reply. The status stays Pending until the settlement grain (or /status) settles it.
        await Send.ResponseAsync(new CollectionResponse
        {
            PaymentId = payment.Id,
            Status = payment.Status.ToString(),
            Amount = payment.Amount,
            Message = string.IsNullOrWhiteSpace(result.Message)
                ? "Payment request sent. Waiting for the customer to approve."
                : result.Message,
            Created = payment.CreatedAt.ToOffset(TimeSpan.FromHours(2)).ToString("dd MMM yyyy, HH:mm")
        }, 201, ct);
    }
}
