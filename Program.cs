using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MiniLipila.Data;
using MiniLipila.Models;
using MiniLipila.Models.Lipila;
using MiniLipila.Services;
using Npgsql;
using PostgresEnumExtension;
using Hangfire;
using Hangfire.Redis.StackExchange;
using StackExchange.Redis;
using Hangfire;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Register FastEndpoints and Swagger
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

builder.Host.UseSerilog((context, services, loggerConfig) => loggerConfig
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "MiniLipila")  
    .WriteTo.Console()
    .WriteTo.Seq(context.Configuration["Seq:ServerUrl"] ?? "http://localhost:5341"));


// Read the database connection string from appsettings.json
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is missing.");

// Part 1: tell the database driver about our enums.
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.MapAllEnums();
var dataSource = dataSourceBuilder.Build();

// Part 2: tell Entity Framework about our enums.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(dataSource, npgsql => npgsql.MapAllEnums()));

// Read the "Lipila" section of appsettings into LipilaSettings
builder.Services.Configure<LipilaSettings>(builder.Configuration.GetSection("Lipila"));

// Hangfire: background jobs, stored in Redis so they survive restarts
var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
                            ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");

var redis = ConnectionMultiplexer.Connect(redisConnectionString);
builder.Services.AddSingleton<IConnectionMultiplexer>(redis);

builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseFilter(new JobLoggingFilter())
    .UseRedisStorage(redis, new RedisStorageOptions
    {
        Prefix = "minilipila:hangfire:"
    }));

// Identity: users, passwords and roles, saved through our existing AppDbContext
builder.Services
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

builder.Services.AddHangfireServer(options =>
{
    options.ServerName = "minilipila-worker";
    options.WorkerCount = 2;
    options.Queues = ["default"];
});

// JWT: the server checks the token on every request.
// This comes AFTER AddIdentity, so Bearer replaces Identity's cookie default.
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        var key = builder.Configuration["Jwt:Key"]
                  ?? throw new InvalidOperationException("Jwt:Key is not set");

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ClockSkew = TimeSpan.Zero,   // expire exactly on time

            // pin the claim types so role checks and User identity never depend on defaults
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.NameIdentifier
        };
    });

builder.Services.AddAuthorization();

// Services used by the disbursement and login endpoints
builder.Services.AddScoped<LipilaKycService>();
builder.Services.AddScoped<CustomerResolver>();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<PaymentStatusJob>();

var app = builder.Build();

// Make sure the three roles (and the first admin) exist before the app takes requests
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();   // create/update tables first
    await RoleSeeder.SeedAsync(scope.ServiceProvider);
}
// Run the pending-payments check every minute.
// The id ("check-pending-payments") identifies the job; registering again updates it, never duplicates it.
app.Services.GetRequiredService<IRecurringJobManager>()
    .AddOrUpdate<PaymentStatusJob>(
        "check-pending-payments",
        job => job.CheckPendingPaymentsAsync(),
        Cron.Minutely);
// Enable Swagger UI
app.UseSwaggerGen();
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
app.UseExceptionHandler(errorApp => errorApp.Run(async ctx =>
{
    ctx.Response.StatusCode = 500;
    ctx.Response.ContentType = "application/json";
    await ctx.Response.WriteAsJsonAsync(new { error = "Something went wrong. Please try again." });
}));
app.UseSerilogRequestLogging(options =>
{
    // dashboard polling is noise: log it only if it fails
    options.GetLevel = (ctx, elapsed, ex) =>
        ex is not null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
        : ctx.Request.Path.StartsWithSegments("/hangfire") ? Serilog.Events.LogEventLevel.Verbose
        : Serilog.Events.LogEventLevel.Information;
});
// Who is calling, then what are they allowed to do. This order matters.
app.UseAuthentication();
app.UseAuthorization();
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new HangfireAdminFilter()]
});
// Enable FastEndpoints. Enums go in and out of the API as text names, like production.
app.UseFastEndpoints(c =>
{
    c.Serializer.Options.Converters.Add(new JsonStringEnumConverter());
});

app.Run();
