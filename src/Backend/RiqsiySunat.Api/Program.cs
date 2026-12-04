using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.IdentityModel.Tokens;
using RiqsiySunat.Api.Hubs;
using RiqsiySunat.Api.Middlewares;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application;
using RiqsiySunat.Domain.Constants;
using RiqsiySunat.Infrastructure;
using RiqsiySunat.Infrastructure.Persistence;
using Serilog;

var webAppOptions = new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : default
};

var builder = WebApplication.CreateBuilder(webAppOptions);

builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "RiqsiySunatApi";
});

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

// Confianza estricta en reverse proxy local (IIS ARR en 127.0.0.1 / ::1)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
});

// Validación Fail-Fast de secretos obligatorios (Regla 1)
var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret must be configured via User Secrets or Environment Variables.");
if (jwtSecret.Length < 32)
    throw new InvalidOperationException("Jwt:Secret must be at least 32 characters long.");

_ = builder.Configuration["Vault:MasterKey"]
    ?? throw new InvalidOperationException("Vault:MasterKey must be configured via User Secrets or Environment Variables.");

builder.Services.AddApplicationServices();
builder.Services.AddInfrastructureServices(builder.Configuration, enableHangfire: true);

builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHostedService<RedisProgressBridgeService>();
builder.Services.AddHealthChecks();

// Rate Limiting diferenciado (Regla 10)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("general-limit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

// JWT Bearer estricto (Regla 4)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is not configured."),
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience is not configured."),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        // Permite autenticación JWT en WebSockets de SignalR (/hubs/sunat)
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/sunat"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

// Políticas granulares de permisos RBAC (Regla 5)
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Permissions.GetAll())
    {
        options.AddPolicy($"Permission:{permission}", policy =>
            policy.Requirements.Add(new PermissionRequirement(permission)));
    }
});
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

// CORS restrictivo (Regla 2)
var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AppCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.WithOrigins("http://localhost:3000", "http://localhost:3002")
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            throw new InvalidOperationException("AllowedOrigins must be configured in Production.");
        }
    });
});

var app = builder.Build();

// Orden obligatorio de middlewares
app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.MapHealthChecks("/health");
app.MapGet("/api/v1/health", async (AppDbContext db, StackExchange.Redis.IConnectionMultiplexer redis, RiqsiySunat.Application.Common.Interfaces.IStickyProxyResolver proxyResolver) =>
{
    var dbOk = await db.Database.CanConnectAsync();
    var redisOk = false;
    try
    {
        var pong = await redis.GetDatabase().PingAsync();
        redisOk = pong.TotalMilliseconds >= 0;
    }
    catch { /* redis degraded */ }

    var allOk = dbOk && redisOk;
    return Results.Ok(new
    {
        status = allOk ? "ok" : "degraded",
        service = "RiqsiySunat.Api",
        checks = new { postgres = dbOk ? "ok" : "error", redis = redisOk ? "ok" : "error", stickyProxyPool = proxyResolver.PoolSize },
        utc = DateTime.UtcNow
    });
});

app.UseCors("AppCors");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapHub<SunatProgressHub>("/hubs/sunat");

app.Run();

public partial class Program;
