namespace MiniLipila.Extensions;

public static class HangfireTokenBridgeExtensions
{
    // Lets the Hangfire dashboard use our JWT login.
    // A browser tab can't send an Authorization header, so we take the token
    // from ?access_token=..., remember it in a cookie, and add the header ourselves.
    // Must run BEFORE UseAuthentication.
    public static WebApplication UseHangfireTokenBridge(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments("/hangfire"))
            {
                var token = ctx.Request.Query["access_token"].FirstOrDefault();
                if (!string.IsNullOrEmpty(token))
                    ctx.Response.Cookies.Append("hf_token", token, new CookieOptions
                    {
                        HttpOnly = true,
                        SameSite = SameSiteMode.Strict,
                        Path = "/hangfire",
                        Expires = DateTimeOffset.UtcNow.AddMinutes(30)
                    });
                else
                    token = ctx.Request.Cookies["hf_token"];

                if (!string.IsNullOrEmpty(token) && !ctx.Request.Headers.ContainsKey("Authorization"))
                    ctx.Request.Headers.Authorization = $"Bearer {token}";
            }

            await next();
        });

        return app;
    }
}