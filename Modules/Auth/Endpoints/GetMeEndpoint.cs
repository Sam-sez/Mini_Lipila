using FastEndpoints;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Responses;
using System.Security.Claims;

namespace MiniLipila.Modules.Auth.Endpoints;

// "Who am I?" — any logged-in user. For a merchant user this includes
// their merchant and its status, so a pending applicant can see that
// they are waiting instead of guessing from 403s.
public class GetMeEndpoint(AppDbContext db) : EndpointWithoutRequest<MeResponse>
{
    public override void Configure()
    {
        Get("me");
        Group<UsersGroup>();
        Summary(s =>
        {
            s.Description = "`this shows who you are: your account, your roles, and if you run a merchant, that merchant and its status`";
            s.Summary = "Who am I";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                     ?? User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier)!;

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var response = new MeResponse
        {
            Id = user.Id,
            Email = user.Email!,
            FullName = user.FullName ?? string.Empty,
            Roles = User.Claims
                .Where(c => c.Type == System.Security.Claims.ClaimTypes.Role)
                .Select(c => c.Value)
                .ToList(),
            Deleted = user.DeletedAt is not null
        };

        if (user.MerchantId is not null)
        {
            var merchant = await db.Merchants
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == user.MerchantId, ct);

            if (merchant is not null)
            {
                response.Merchant = new MeMerchant
                {
                    Id = merchant.Id,
                    Name = merchant.Name,
                    Status = merchant.Status
                };
            }
        }

        await Send.OkAsync(response, ct);
    }
}
