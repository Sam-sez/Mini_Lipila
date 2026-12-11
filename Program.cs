using System.Text.Json.Serialization;
using FastEndpoints;
using FastEndpoints.Swagger;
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

            // group the endpoints by what they do, not by first route segment
            settings.OperationProcessors.Add(new SwaggerTagProcessor());
        };
    });

builder.AddSerilogLogging();                       // console + Seq logs
builder.AddOrleansSilo();                          // Orleans silo (grains, reminders)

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


builder.Services.AddAppIdentity();                              // users, passwords, roles
builder.Services.AddJwtAuth(builder.Configuration);             // must come AFTER AddAppIdentity

// Our own services
builder.Services.AddScoped<LipilaClient>();
builder.Services.AddScoped<CustomerResolver>();
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<PaymentStatusJob>();

builder.Services.AddHostedService<ReminderStarter>();   // registers the settlement reminder at startup

var app = builder.Build();

// ---------- Startup: make sure the database is ready ----------

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();                  // create/update tables first
    await RoleSeeder.SeedAsync(scope.ServiceProvider); // then the three roles and the first admin
}

// ---------- Middleware: what happens to each request, in this order ----------

app.UseSwaggerGen();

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

// Enums go in and out of the API as text names
app.UseFastEndpoints(c =>
{
    c.Serializer.Options.Converters.Add(new JsonStringEnumConverter());
});

app.Run();