using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Application.Auth;
using RiqsiySunat.Contracts.Auth;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(
    IAuthService authService,
    IValidator<RegisterTenantRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IHostEnvironment env) : ControllerBase
{
    private const string RefreshCookieName = "riqsiy_rt";

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-limit")]
    public async Task<IActionResult> Register([FromBody] RegisterTenantRequest request, CancellationToken ct)
    {
        var validation = await registerValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage, errors = validation.Errors.Select(e => e.ErrorMessage) });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (response, error) = await authService.RegisterTenantAsync(request, ip, ct);

        if (response is null)
            return BadRequest(new { error });

        SetRefreshCookie(response.RefreshToken);
        return Ok(response);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-limit")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var validation = await loginValidator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return BadRequest(new { error = validation.Errors.First().ErrorMessage });

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (response, error) = await authService.LoginAsync(request, ip, ct);

        if (response is null)
            return Unauthorized(new { error });

        SetRefreshCookie(response.RefreshToken);
        return Ok(response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-limit")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest? body, CancellationToken ct)
    {
        var rawToken = Request.Cookies[RefreshCookieName] ?? body?.RefreshToken ?? string.Empty;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var (response, error) = await authService.RefreshTokenAsync(rawToken, ip, ct);
        if (response is null)
        {
            ClearRefreshCookie();
            return Unauthorized(new { error });
        }

        SetRefreshCookie(response.RefreshToken);
        return Ok(response);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? body, CancellationToken ct)
    {
        var rawToken = Request.Cookies[RefreshCookieName] ?? body?.RefreshToken ?? string.Empty;
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        await authService.RevokeTokenAsync(rawToken, ip, ct);
        ClearRefreshCookie();
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdStr, out var userId))
            return Unauthorized();

        var profile = await authService.GetProfileAsync(userId, ct);
        return profile is null ? Unauthorized() : Ok(profile);
    }

    private void SetRefreshCookie(string refreshToken)
    {
        Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = !env.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
            Path = "/api/v1/auth"
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = !env.IsDevelopment(),
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/auth"
        });
    }
}
