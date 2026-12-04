using FastEndpoints;
using Flurl;
using Flurl.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Lipila;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Endpoints;

public class InitiateCollectionEndpoint(
    AppDbContext db,
    IConfiguration config,
    IOptions<LipilaSettings> lipila,
    CustomerResolver resolver,
    ILogger<InitiateCollectionEndpoint> logger)
    : Endpoint<CollectionReq, CollectionResponse>
{
    public override void Configure()
    {
        Post("/collection");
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

        // 1. the request was already checked by CollectionReqValidator
        var phone = Phone.ToLipilaFormat(req.AccountNumber)!;
        var narration = req.Narration.Trim();

        var apiKey = config["Lipila:ApiKey"]
                     ?? throw new InvalidOperationException("Lipila:ApiKey is not set");

        // 2. the wallet must exist AND belong to this merchant (this also proves the merchant exists)
        var walletExists = await db.Wallets
            .AnyAsync(w => w.Id == req.WalletId && w.MerchantId == req.MerchantId, ct);
        if (!walletExists)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        // 3. find or create the customer and link this merchant to them.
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

        // 4. save the payment as Pending
        var payment = new Payment
        {
            MerchantId = req.MerchantId,
            WalletId = req.WalletId,
            CustomerId = customer.Id,
            Amount = req.Amount,
            AccountNumber = phone,
            Narration = narration,
            Status = PaymentStatus.Pending,
            Type = PaymentType.Collection
        };

        await db.Payments.AddAsync(payment, ct);
        await db.SaveChangesAsync(ct);

        // every log line from here on carries the PaymentId
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["PaymentId"] = payment.Id });
        logger.LogInformation(
            "Collection created: {Amount} ZMW for merchant {MerchantId}",
            payment.Amount, payment.MerchantId);

        // 5. send it to Lipila so the customer's phone is asked to approve
        LipilaPaymentResponse result;
        try
        {
            result = await $"{lipila.Value.BaseUrl}{lipila.Value.CollectionPath}"
                .WithHeader("x-api-key", apiKey)
                .PostJsonAsync(new PaymentRequest
                {
                    ReferenceId = payment.Id.ToString(),
                    Amount = payment.Amount,
                    Narration = payment.Narration,
                    AccountNumber = payment.AccountNumber,
                    Currency = "ZMW",
                    Email = customer.Email,
                })
                .ReceiveJson<LipilaPaymentResponse>();

            logger.LogInformation("Collection sent to Lipila, response status {LipilaStatus}", result.Status);
        }
        catch (FlurlHttpException ex)
        {
            var reason = await ex.GetResponseStringAsync();

            payment.Status = PaymentStatus.Failed;
            payment.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            // logged after the status is saved, so the message is true
            logger.LogError(ex, "Lipila rejected collection, marked Failed: {Reason}", reason);

            AddError($"Lipila rejected the request: {reason}");
            await Send.ErrorsAsync(502, ct);
            return;
        }

        // 6. reply. The status stays Pending until the settlement grain (or /status) settles it.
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