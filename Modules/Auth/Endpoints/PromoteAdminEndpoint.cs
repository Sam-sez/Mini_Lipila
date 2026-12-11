using FastEndpoints;
using Microsoft.AspNetCore.Identity;
using MiniLipila.Models;
using MiniLipila.Models.Responses;

namespace MiniLipila.Modules.Auth.Endpoints;

// The single purpose left for role assignment after the cleanup:
// an admin makes another user an admin. Merchant users are created
// with their role; nothing converts a user into a merchant user here.
public class PromoteAdminEndpoint(UserManager<ApplicationUser> userManager)
    : EndpointWithoutRequest<UserRolesResponse>
{
    public override void Configure()
    {
        Post("{id}/promote-admin");
        Group<UsersGroup>();
        Summary(s =>
        {
            s.Description = "`this gives a user the Admin role. Admin only`";
            s.Summary = "Promote a user to admin";
        });
        Roles(MiniLipila.Models.Roles.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<string>("id")!;

        var user = await userManager.FindByIdAsync(id);
        if (user is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        if (user.DeletedAt is not null)
        {
            AddError("This account is disabled.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        if (await userManager.IsInRoleAsync(user, MiniLipila.Models.Roles.Admin))
        {
            AddError("This user is already an admin.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        var result = await userManager.AddToRoleAsync(user, MiniLipila.Models.Roles.Admin);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                AddError(error.Description);
            await Send.ErrorsAsync(400, ct);
            return;
        }

        var roles = await userManager.GetRolesAsync(user);

        await Send.OkAsync(new UserRolesResponse
        {
            Id = user.Id,
            Email = user.Email!,
            Roles = roles.ToList()
        }, ct);
    }
}
