using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using ProfileApi.Services;
using ProfileApi.Data;
using ProfileApi.Infrastructure;
using ProfileApi.Messaging;
using ProfileApi.Repositories;
using ProfileApi.Repositories.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// Controllers
builder.Services.AddControllers(options =>
{
    options.Filters.Add(new ApiExceptionFilter());
});

// CORS
const string FrontendCorsPolicy = "Frontend";

var allowedOrigins =
    builder.Configuration.GetSection("Cors:AllowedOrigins")
        .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
    options.AddPolicy(FrontendCorsPolicy, policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));

// Clerk JWT authentication
var clerkAuthority = builder.Configuration["Clerk:Authority"];

if (string.IsNullOrWhiteSpace(clerkAuthority))
    throw new InvalidOperationException(
        "Clerk:Authority is missing.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = clerkAuthority;
        options.RequireHttpsMetadata = true;

        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = clerkAuthority.TrimEnd('/'),
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            NameClaimType = "sub"
        };
    })
    .AddScheme<AuthenticationSchemeOptions, InternalApiAuthenticationHandler>(
        InternalApiAuthenticationHandler.SchemeName,
        _ => { });

builder.Services.AddAuthorization();

builder.Services.AddHealthChecks();

builder.Services.AddHostedService<MembershipOutboxProcessor>();

// Swagger
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your Clerk JWT token."
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// PostgreSQL
builder.Services.AddDbContext<ProfileDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("ProfileDb"),
        npgsql => npgsql.MigrationsHistoryTable(
            "__EFMigrationsHistory",
            "profile"
        )
    )
);

builder.Services.AddHttpClient<ClerkUserClient>(client =>
{
    client.BaseAddress = new Uri("https://api.clerk.com/v1/");
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddHttpClient<IQueueLookup, QueueLookup>(client =>
    {
        var baseUrl =
            builder.Configuration["Services:QueueApi:BaseUrl"];

        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException(
                "Services:QueueApi:BaseUrl is missing.");

        var apiKey =
            builder.Configuration["InternalApi:ApiKey"];

        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException(
                "InternalApi:ApiKey is missing.");

        client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");

        client.Timeout = TimeSpan.FromSeconds(10);

        client.DefaultRequestHeaders.Add(
            InternalApiAuthenticationHandler.HeaderName,
            apiKey);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false
    });

// Repositories
builder.Services.AddScoped<IUserProfileRepository, UserProfileRepository>();
builder.Services.AddScoped<IOrganizationRepository, OrganizationRepository>();
builder.Services.AddScoped<
    IOrganizationMembershipRepository,
    OrganizationMembershipRepository>();

var app = builder.Build();

if (args.Contains("--bootstrap-superadmin"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ProfileDbContext>();
    var clerkUserIds = app.Configuration.GetSection("Bootstrap:SuperAdminClerkUserIds").Get<string[]>() ?? [];
    var legacyClerkUserId = app.Configuration["Bootstrap:SuperAdminClerkUserId"];

    if (!string.IsNullOrEmpty(legacyClerkUserId))
        clerkUserIds = [legacyClerkUserId, .. clerkUserIds];

    await SuperAdminBootstrap.PromoteAsync(
        db,
        scope.ServiceProvider.GetRequiredService<ClerkUserClient>(),
        clerkUserIds,
        app.Configuration.GetSection("Bootstrap:SuperAdminClerkEmails").Get<string[]>() ?? [],
        app.Configuration["Bootstrap:ClerkSecretKey"]);

    app.Logger.LogInformation("The designated SuperAdmin profiles are ready.");
    return;
}

if (args.Contains("--seed-demo"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ProfileDbContext>();

    await DemoDbSeeder.SeedAsync(
        db,
        app.Configuration["DemoSeed:StaffClerkUserId"]);

    app.Logger.LogInformation("Demo organization and staff membership are ready.");
    return;
}

// Seeder
if (args.Contains("--seed"))
{
    if (!app.Environment.IsDevelopment())
    {
        Console.Error.WriteLine(
            "Seeding is only available in Development.");

        Environment.ExitCode = 1;
        return;
    }

    using var scope = app.Services.CreateScope();

    var db = scope.ServiceProvider
        .GetRequiredService<ProfileDbContext>();

    await ProfileDbSeeder.SeedAsync(db);
    return;
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ProfileDbContext>();
    await db.Database.MigrateAsync();
}

// Swagger
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors(FrontendCorsPolicy);

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// Authentication must come before authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();