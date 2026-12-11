using FastEndpoints;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using MiniLipila.Services;

namespace MiniLipila.Modules.Merchants.Endpoints;

// Staff creation. Two actors share this one endpoint:
//   - an Admin may create a user for any active merchant
//   - a Merchant user may create users only for their own merchant
// A merchant caller is force-bound to their own merchantId, so nobody
// can provision accounts for a business they do not run.
public class CreateMerchantUserEndpoint(UserManager<ApplicationUser> userManager, AppDbContext db)
    : Endpoint<CreateMerchantUserRequest, MerchantUserResponse>
{
    public override void Configure()
    {
        Post("{merchantId}/users");
        Group<MerchantUsersGroup>();
        Summary(s =>
        {
            s.Description = "`this creates a user who runs this merchant, linked to it with the Merchant role. Admin may do this for any active merchant; a merchant user only for their own`";
            s.Summary = "Create a merchant user";
        });
        Roles(MiniLipila.Models.Roles.Merchant, MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CreateMerchantUserRequest req, CancellationToken ct)
    {
        // 0. a merchant user may only add staff to their own merchant;
        //    an admin passes for any merchant
        if (!User.CanAccess(req.MerchantId))
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        // 1. the merchant must exist and be Active
        var merchantExists = await db.Merchants
            .AnyAsync(m => m.Id == req.MerchantId && m.Status == MerchantStatus.Active, ct);
        if (!merchantExists)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        // 2. create the user already linked to the merchant
        var user = new ApplicationUser
        {
            UserName = req.Email,
            Email = req.Email,
            MerchantId = req.MerchantId,
            FullName = string.IsNullOrWhiteSpace(req.FullName) ? null : req.FullName.Trim()
        };

        var result = await userManager.CreateAsync(user, req.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                AddError(error.Description);

            await Send.ErrorsAsync(400, ct);
            return;
        }

        // 3. give them the Merchant role
        var roleResult = await userManager.AddToRoleAsync(user, MiniLipila.Models.Roles.Merchant);
        if (!roleResult.Succeeded)
        {
            foreach (var error in roleResult.Errors)
                AddError(error.Description);

            await Send.ErrorsAsync(500, ct);
            return;
        }

        await Send.ResponseAsync(new MerchantUserResponse
        {
            Id = user.Id,
            Email = user.Email!,
            MerchantId = req.MerchantId,
            Message = "Merchant user created."
        }, 201, ct);
    }
}
