using FastEndpoints;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using MiniLipila.Modules.Merchants;
using MiniLipila.Services;

namespace MiniLipila.Modules.Merchants.Endpoints;

// The self-serve half of the hybrid onboarding.
// Anyone may apply; the merchant only comes alive when an admin approves it.
public class ApplyForMerchantEndpoint(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    ILogger<ApplyForMerchantEndpoint> logger)
    : Endpoint<MerchantApplicationRequest, MerchantApplicationResponse>
{
    public override void Configure()
    {
        Post("apply");
        Group<MerchantsGroup>();
        Summary(s =>
        {
            s.Description = "`this lets a business apply for a merchant account and creates its first (owner) user. The merchant stays PendingApproval until an admin approves it`";
            s.Summary = "Apply to become a merchant";
        });
        AllowAnonymous();
    }

    public override async Task HandleAsync(MerchantApplicationRequest req, CancellationToken ct)
    {
        // 1. the owner's email must not already be an account
        if (await userManager.FindByEmailAsync(req.OwnerEmail) is not null)
        {
            AddError("An account with this email already exists.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        // 2. save the merchant as PendingApproval, with its wallet.
        //    It must exist in the database BEFORE the owner, because the
        //    owner's MerchantId is a foreign key to it.
        var merchant = new Merchant
        {
            Id = Guid.NewGuid(),
            Name = req.Name,
            AccountNumber = req.AccountNumber,
            Email = req.Email,
            Type = req.Type!.Value,
            Status = MerchantStatus.PendingApproval,
            Wallets = [new Wallet { Id = Guid.NewGuid(), Balance = 0 }]
        };

        db.Merchants.Add(merchant);
        await db.SaveChangesAsync(ct);

        // 3. create the owner, already linked to the merchant.
        //    If this fails, remove the merchant again: no orphan rows.
        var owner = new ApplicationUser
        {
            UserName = req.OwnerEmail,
            Email = req.OwnerEmail,
            MerchantId = merchant.Id,
            FullName = req.OwnerFullName.Trim()
        };

        var created = await userManager.CreateAsync(owner, req.OwnerPassword);
        if (!created.Succeeded)
        {
            db.Merchants.Remove(merchant);
            await db.SaveChangesAsync(ct);

            foreach (var error in created.Errors)
                AddError(error.Description);
            await Send.ErrorsAsync(400, ct);
            return;
        }

        var roleResult = await userManager.AddToRoleAsync(owner, MiniLipila.Models.Roles.Merchant);
        if (!roleResult.Succeeded)
        {
            foreach (var error in roleResult.Errors)
                AddError(error.Description);
            await Send.ErrorsAsync(500, ct);
            return;
        }

        logger.LogInformation(
            "[Merchant] Application received: name={Name} merchantId={MerchantId} owner={OwnerEmail} status=PendingApproval",
            merchant.Name, merchant.Id, owner.Email);

        // 5. reply: they may log in, but no money moves until approval
        await Send.ResponseAsync(new MerchantApplicationResponse
        {
            MerchantId = merchant.Id,
            Name = merchant.Name,
            Status = merchant.Status,
            Message = "Application received. You can log in now, but collections and disbursements unlock after an admin approves the merchant."
        }, 201, ct);
    }
}
