using Serilog;
using Serilog.Events;

namespace MiniLipila.Extensions;

public static class SerilogExtensions
{
    // Sets up Serilog: console + Seq, with the app name on every log line.
    public static WebApplicationBuilder AddSerilogLogging(this WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog((context, services, loggerConfig) => loggerConfig
            .ReadFrom.Configuration(context.Configuration)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "MiniLipila")
            .WriteTo.Console()
            .WriteTo.Seq(context.Configuration["Seq:ServerUrl"] ?? "http://localhost:5341"));

        return builder;
    }
    
    // Logs one line per web request. The Hangfire dashboard polls constantly,
    // so its requests are hidden unless they fail.
    public static WebApplication UseRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (ctx, elapsed, ex) =>
                ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
                : ctx.Request.Path.StartsWithSegments("/hangfire") ? LogEventLevel.Verbose
                : LogEventLevel.Information;
        });

        return app;
    }
}