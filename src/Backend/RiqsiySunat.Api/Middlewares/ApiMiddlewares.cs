using System.Security.Claims;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Api.Middlewares;

public class TenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var tenantClaim = context.User.FindFirst("TenantId")?.Value;
            var userClaim = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var isAdminClaim = context.User.FindFirst("IsPlatformAdmin")?.Value;

            if (Guid.TryParse(tenantClaim, out var tenantId))
            {
                Guid.TryParse(userClaim, out var userId);
                var isPlatformAdmin = string.Equals(isAdminClaim, "true", StringComparison.OrdinalIgnoreCase);
                tenantContext.SetContext(tenantId, userId == Guid.Empty ? null : userId, isPlatformAdmin);
            }
        }

        await next(context);
    }
}

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment env)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";

            var response = new
            {
                error = "Ocurrió un error inesperado al procesar tu solicitud.",
                detail = env.IsDevelopment() ? ex.Message : null,
                traceId = context.TraceIdentifier
            };

            await context.Response.WriteAsJsonAsync(response);
        }
    }
}
