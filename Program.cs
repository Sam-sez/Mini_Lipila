using System.Text.Json.Serialization;
using FastEndpoints;
using FastEndpoints.Swagger;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using MiniLipila.Data;
using MiniLipila.Extensions;
using MiniLipila.Models.Lipila;
using MiniLipila.Services;
using Npgsql;
using PostgresEnumExtension;

var builder = WebApplication.CreateBuilder(args);

// ---------- Services: what the app can do ----------

// Endpoints and the Swagger page (with the "Authorize" button for the JWT token)
builder.Services
    .AddFastEndpoints()
    .SwaggerDocument(options =>
    {
        options.DocumentSettings = settings =>
        {
            settings.Title = "MiniLipila API";
            settings.Version = "v1";
            settings.Description = "MiniLipila API Documentation";

            settings.AddAuth("Bearer", new()
            {
                Type = NSwag.OpenApiSecuritySchemeType.Http,
                Scheme = JwtBearerDefaults.AuthenticationScheme,
                BearerFormat = "JWT"
            });
        };
    });

builder.AddSerilogLogging();                       // console + Seq logs

// Database: the driver and Entity Framework both need to know about our enums
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.MapAllEnums();
var dataSource = dataSourceBuilder.Build();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(dataSource, npgsql => npgsql.MapAllEnums()));

// The "Lipila" section of appsettings becomes LipilaSettings
builder.Services.Configure<LipilaSettings>(builder.Configuration.GetSection("Lipila"));

builder.Services.AddHangfireWithRedis(builder.Configuration);   // background jobs, stored in Redis
builder.Services.AddAppIdentity();                              // users, passwords, roles
builder.Services.AddJwtAuth(builder.Configuration);             // must come AFTER AddAppIdentity

// Our own services
builder.Services.AddScoped<LipilaKycService>();
builder.Services.AddScoped<CustomerResolver>();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<PaymentStatusJob>();

var app = builder.Build();

// ---------- Startup: make sure the database is ready ----------

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();                  // create/update tables first
    await RoleSeeder.SeedAsync(scope.ServiceProvider); // then the three roles and the first admin
}

// Check pending payments every minute. The id identifies the job,
// so registering again updates it and never creates a duplicate.
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<PaymentStatusJob>(
        "check-pending-payments",
        job => job.CheckPendingPaymentsAsync(),
        Cron.Minutely);

// ---------- Middleware: what happens to each request, in this order ----------

app.UseSwaggerGen();
app.UseHangfireTokenBridge();                          // must run BEFORE UseAuthentication

app.UseExceptionHandler(errorApp => errorApp.Run(async ctx =>
{
    ctx.Response.StatusCode = 500;
    ctx.Response.ContentType = "application/json";
    await ctx.Response.WriteAsJsonAsync(new { error = "Something went wrong. Please try again." });
}));

app.UseRequestLogging();

// Who is calling, then what are they allowed to do. This order matters.
app.UseAuthentication();
app.UseAuthorization();

app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new HangfireAdminFilter()]        // admins only
});

// Enums go in and out of the API as text names
app.UseFastEndpoints(c =>
{
    c.Serializer.Options.Converters.Add(new JsonStringEnumConverter());
});

app.Run();