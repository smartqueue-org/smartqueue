using System.Text.Json.Serialization;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QueueApi.Data;
using QueueApi.Infrastructure;
using QueueApi.Messaging;
using QueueApi.Repositories;
using QueueApi.Repositories.Interfaces;
using QueueApi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options =>
{
    options.Filters.Add(new ApiExceptionFilter());
})
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

const string FrontendCorsPolicy = "Frontend";

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
    options.AddPolicy(FrontendCorsPolicy, policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));

var clerkAuthority = builder.Configuration["Clerk:Authority"];

if (string.IsNullOrWhiteSpace(clerkAuthority))
    throw new InvalidOperationException("Clerk:Authority is missing.");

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
builder.Services.AddHostedService<OrganizationDeletionProcessor>();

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

builder.Services.AddDbContext<QueueDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("QueueDb"),
        npgsql => npgsql.MigrationsHistoryTable(
            "__EFMigrationsHistory",
            "queue"
        )
    )
);

builder.Services.AddScoped<IQueueRepository, QueueRepository>();
builder.Services.AddScoped<ICounterRepository, CounterRepository>();
builder.Services.AddScoped<ICounterAssignmentRepository, CounterAssignmentRepository>();
builder.Services.AddScoped<ITicketRepository, TicketRepository>();
builder.Services.AddScoped<IQueueDailyCounterRepository, QueueDailyCounterRepository>();

builder.Services.AddHttpClient<IProfileLookup, ProfileLookup>(client =>
    {
        var baseUrl = builder.Configuration["Services:ProfileApi:BaseUrl"];

        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException(
                "Services:ProfileApi:BaseUrl is missing.");

        var apiKey = builder.Configuration["InternalApi:ApiKey"];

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


var serviceBusConnectionString = builder.Configuration["ServiceBus:ConnectionString"];
var serviceBusNamespace = builder.Configuration["ServiceBus:FullyQualifiedNamespace"];

var serviceBusConfigured = !string.IsNullOrWhiteSpace(serviceBusConnectionString)
    || !string.IsNullOrWhiteSpace(serviceBusNamespace);

if (serviceBusConfigured)
{
    builder.Services.AddSingleton(_ =>
    {
        if (!string.IsNullOrWhiteSpace(serviceBusConnectionString))
            return new ServiceBusClient(serviceBusConnectionString);

        var clientId = builder.Configuration["ServiceBus:ManagedIdentityClientId"];

        var identity = string.IsNullOrWhiteSpace(clientId)
            ? ManagedIdentityId.SystemAssigned
            : ManagedIdentityId.FromUserAssignedClientId(clientId);

        return new ServiceBusClient(
            serviceBusNamespace!,
            new ManagedIdentityCredential(identity));
    });

    builder.Services.AddHostedService<OutboxPublisher>();
}

var signalRConnectionString = builder.Configuration["SignalR:ConnectionString"];

if (!string.IsNullOrWhiteSpace(signalRConnectionString))
{
    builder.Services.AddSingleton(
        new SignalRNegotiateService(signalRConnectionString));
}

var app = builder.Build();

if (!serviceBusConfigured)
{
    app.Logger.LogWarning(
        "Service Bus is not configured. Outbox events will be stored but not published.");
}

if (string.IsNullOrWhiteSpace(signalRConnectionString))
{
    app.Logger.LogWarning(
        "SignalR:ConnectionString is not set. POST /api/signalr/negotiate returns 503.");
}

if (args.Contains("--seed-demo"))
{
    using var scope = app.Services.CreateScope();

    var db = scope.ServiceProvider.GetRequiredService<QueueDbContext>();
    var profiles = scope.ServiceProvider.GetRequiredService<IProfileLookup>();
    

    await DemoDbSeeder.SeedAsync(
        db,
        profiles,
        app.Configuration["DemoSeed:StaffClerkUserId"]);

    app.Logger.LogInformation(
        "Demo queues, counter, and staff assignment are ready.");

    return;
}

if (args.Contains("--seed"))
{
    if (!app.Environment.IsDevelopment())
    {
        Console.Error.WriteLine("Seeding is only available in Development.");
        Environment.ExitCode = 1;
        return;
    }

    using var scope = app.Services.CreateScope();

    var db = scope.ServiceProvider.GetRequiredService<QueueDbContext>();

    await QueueDbSeeder.SeedAsync(db);
    return;
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QueueDbContext>();
    await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Before HTTPS redirection so preflight requests are answered instead of redirected
app.UseCors(FrontendCorsPolicy);

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();