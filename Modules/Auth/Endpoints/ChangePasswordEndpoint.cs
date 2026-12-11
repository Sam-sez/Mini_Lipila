using FastEndpoints;
using Microsoft.AspNetCore.Identity;
using MiniLipila.Models;
using MiniLipila.Models.Requests;
using MiniLipila.Models.Responses;
using System.Security.Claims;

namespace MiniLipila.Modules.Auth.Endpoints;

// Self-service password change. The account is taken from the JWT,
// never from the request, so nobody can change someone else's password.
public class ChangePasswordEndpoint(UserManager<ApplicationUser> userManager)
    : Endpoint<ChangePasswordRequest, MessageResponse>
{
    public override void Configure()
    {
        Post("change-password");
        Group<AuthGroup>();
        Summary(s =>
        {
            s.Description = "`this changes your own password. Your account comes from your token, and the current password is required`";
            s.Summary = "Change your password";
        });
    }

    public override async Task HandleAsync(ChangePasswordRequest req, CancellationToken ct)
    {
        // the email comes from the token, not the body
        var email = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Email);

        var user = await userManager.FindByEmailAsync(email!);
        if (user is null || user.DeletedAt is not null)
        {
            AddError("Something is wrong with your account.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        // ChangePasswordAsync checks the current password itself
        var result = await userManager.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                AddError(error.Description);
            await Send.ErrorsAsync(400, ct);
            return;
        }

        await Send.OkAsync(new MessageResponse { Message = "Password changed." }, ct);
    }
}
