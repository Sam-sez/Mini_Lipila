using Microsoft.AspNetCore.Identity;
using MiniLipila.Data;
using MiniLipila.Models;

namespace MiniLipila.Extensions;

public static class IdentityExtensions
{
    // Sets up users, passwords and roles, saved through AppDbContext.
    public static IServiceCollection AddAppIdentity(this IServiceCollection services)
    {
        services
            .AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;   // no two accounts with the same email
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }
}