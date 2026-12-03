using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Auth;
using RiqsiySunat.Domain.Constants;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Auth;

public interface IAuthService
{
    Task<(AuthResponse? Response, string? Error)> RegisterTenantAsync(RegisterTenantRequest request, string? ipAddress, CancellationToken ct = default);
    Task<(AuthResponse? Response, string? Error)> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken ct = default);
    Task<(AuthResponse? Response, string? Error)> RefreshTokenAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default);
    Task RevokeTokenAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default);
    Task<UserProfileDto?> GetProfileAsync(Guid userId, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private readonly IAppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwt;
    private readonly IAuditService _audit;
    private readonly ILogger<AuthService> _logger;

    // Dummy hash precalculado para respuestas timing-constant cuando el correo no existe
    private static readonly string DummyBcryptHash =
        "$2a$12$R9h/cIPz0gi.URNNX3kh2OPST9/PgBkqquzi.Ss7KIUgO2t0jWMUW";

    public AuthService(
        IAppDbContext db,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwt,
        IAuditService audit,
        ILogger<AuthService> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwt = jwt;
        _audit = audit;
        _logger = logger;
    }

    public async Task<(AuthResponse? Response, string? Error)> RegisterTenantAsync(
        RegisterTenantRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var emailExists = await _db.Usuarios
            .IgnoreQueryFilters()
            .AnyAsync(u => u.Email == normalizedEmail, ct);

        if (emailExists)
        {
            return (null, "Ya existe una cuenta registrada con este correo electrónico.");
        }

        // Asegurar que existen los permisos base en BD
        var existingPerms = await _db.Permisos.ToListAsync(ct);
        var permMap = existingPerms.ToDictionary(p => p.Codigo, StringComparer.OrdinalIgnoreCase);

        foreach (var code in Permissions.GetAll())
        {
            if (!permMap.ContainsKey(code))
            {
                var p = new Permiso { Codigo = code, Descripcion = code };
                _db.Permisos.Add(p);
                permMap[code] = p;
            }
        }

        var slugBase = Regex.Replace(request.NombreEstudio.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slugBase)) slugBase = "estudio";
        var slug = $"{slugBase}-{Guid.NewGuid().ToString("N")[..6]}";

        var tenant = new Tenant
        {
            Nombre = request.NombreEstudio.Trim(),
            Slug = slug,
            PlanCodigo = "TRIAL",
            Estado = TenantStatus.Trial,
            CreditosDisponibles = 1000
        };
        _db.Tenants.Add(tenant);

        var ownerRole = new Rol
        {
            TenantId = tenant.Id,
            Nombre = "OWNER",
            Descripcion = "Propietario del estudio contable con acceso completo"
        };
        _db.Roles.Add(ownerRole);

        foreach (var code in Permissions.GetTenantOwnerPermissions())
        {
            _db.RolPermisos.Add(new RolPermiso
            {
                Rol = ownerRole,
                Permiso = permMap[code]
            });
        }

        var usuario = new Usuario
        {
            TenantId = tenant.Id,
            Nombres = request.Nombres.Trim(),
            Apellidos = request.Apellidos.Trim(),
            Email = normalizedEmail,
            Telefono = request.Telefono?.Trim(),
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            IsActive = true
        };
        _db.Usuarios.Add(usuario);

        _db.UsuarioRoles.Add(new UsuarioRol
        {
            Usuario = usuario,
            Rol = ownerRole
        });

        _db.CreditoMovimientos.Add(new CreditoMovimiento
        {
            TenantId = tenant.Id,
            Cantidad = 1000,
            SaldoResultante = 1000,
            Modulo = "Onboarding",
            Descripcion = "Créditos iniciales de bienvenida (Plan Trial)"
        });

        var rawRefreshToken = _jwt.GenerateSecureRefreshToken();
        var refreshEntity = new RefreshToken
        {
            TenantId = tenant.Id,
            Usuario = usuario,
            TokenHash = _jwt.ComputeTokenHash(rawRefreshToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedByIp = ipAddress
        };
        _db.RefreshTokens.Add(refreshEntity);

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("AUTH_REGISTER_TENANT", "Tenant", $"Estudio registrado: {tenant.Nombre}", tenant.Id, usuario.Id, ct);

        var roles = new[] { ownerRole.Nombre };
        var perms = Permissions.GetTenantOwnerPermissions();
        var (accessToken, expiresAt) = _jwt.GenerateAccessToken(usuario, roles, perms);

        var profile = new UserProfileDto(
            usuario.Id, tenant.Id, tenant.Nombre, tenant.PlanCodigo, tenant.Estado.ToString(),
            tenant.CreditosDisponibles, usuario.Nombres, usuario.Apellidos, usuario.Email,
            usuario.IsPlatformAdmin, roles, perms);

        return (new AuthResponse(accessToken, rawRefreshToken, expiresAt, profile), null);
    }

    public async Task<(AuthResponse? Response, string? Error)> LoginAsync(
        LoginRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var usuario = await _db.Usuarios
            .IgnoreQueryFilters()
            .Include(u => u.Tenant)
            .Include(u => u.UsuarioRoles).ThenInclude(ur => ur.Rol).ThenInclude(r => r.RolPermisos).ThenInclude(rp => rp.Permiso)
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (usuario is null)
        {
            // Timing-constant verification (Regla 7: prevención de user enumeration)
            _passwordHasher.VerifyPassword(request.Password, DummyBcryptHash);
            await _audit.LogAsync("AUTH_LOGIN_FAILED", "Usuario", $"Intento fallido para correo desconocido", null, null, ct);
            return (null, "Credenciales inválidas.");
        }

        if (usuario.LockoutEndUtc.HasValue && usuario.LockoutEndUtc.Value > DateTime.UtcNow)
        {
            await _audit.LogAsync("AUTH_LOGIN_LOCKED", "Usuario", "Cuenta bloqueada temporalmente", usuario.TenantId, usuario.Id, ct);
            return (null, "Tu cuenta está bloqueada temporalmente por múltiples intentos fallidos. Intenta en 15 minutos.");
        }

        if (!usuario.IsActive || usuario.Tenant.Estado == TenantStatus.Suspended)
        {
            return (null, "Tu cuenta o estudio se encuentra suspendido. Contacta a soporte.");
        }

        if (!_passwordHasher.VerifyPassword(request.Password, usuario.PasswordHash))
        {
            usuario.FailedLoginAttempts++;
            if (usuario.FailedLoginAttempts >= MaxFailedAttempts)
            {
                usuario.LockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
                usuario.FailedLoginAttempts = 0;
            }
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("AUTH_LOGIN_FAILED", "Usuario", "Contraseña incorrecta", usuario.TenantId, usuario.Id, ct);
            return (null, "Credenciales inválidas.");
        }

        usuario.FailedLoginAttempts = 0;
        usuario.LockoutEndUtc = null;

        var roles = usuario.UsuarioRoles.Select(ur => ur.Rol.Nombre).Distinct().ToList();
        var perms = usuario.UsuarioRoles
            .SelectMany(ur => ur.Rol.RolPermisos)
            .Select(rp => rp.Permiso.Codigo)
            .Distinct()
            .ToList();

        if (usuario.IsPlatformAdmin)
        {
            foreach (var p in Permissions.GetAll())
            {
                if (!perms.Contains(p)) perms.Add(p);
            }
        }

        var rawRefreshToken = _jwt.GenerateSecureRefreshToken();
        var refreshEntity = new RefreshToken
        {
            TenantId = usuario.TenantId,
            UsuarioId = usuario.Id,
            TokenHash = _jwt.ComputeTokenHash(rawRefreshToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedByIp = ipAddress
        };
        _db.RefreshTokens.Add(refreshEntity);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("AUTH_LOGIN_SUCCESS", "Usuario", "Inicio de sesión exitoso", usuario.TenantId, usuario.Id, ct);

        var (accessToken, expiresAt) = _jwt.GenerateAccessToken(usuario, roles, perms);
        var profile = new UserProfileDto(
            usuario.Id, usuario.TenantId, usuario.Tenant.Nombre, usuario.Tenant.PlanCodigo,
            usuario.Tenant.Estado.ToString(), usuario.Tenant.CreditosDisponibles,
            usuario.Nombres, usuario.Apellidos, usuario.Email, usuario.IsPlatformAdmin, roles, perms);

        return (new AuthResponse(accessToken, rawRefreshToken, expiresAt, profile), null);
    }

    public async Task<(AuthResponse? Response, string? Error)> RefreshTokenAsync(
        string rawRefreshToken, string? ipAddress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return (null, "Token inválido.");

        var hash = _jwt.ComputeTokenHash(rawRefreshToken);

        var existingToken = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .Include(rt => rt.Usuario).ThenInclude(u => u.Tenant)
            .Include(rt => rt.Usuario).ThenInclude(u => u.UsuarioRoles).ThenInclude(ur => ur.Rol).ThenInclude(r => r.RolPermisos).ThenInclude(rp => rp.Permiso)
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);

        if (existingToken is null)
            return (null, "Sesión no válida.");

        // Detección de robo de token: si un token revocado se intenta reusar, revocar toda la familia
        if (existingToken.IsRevoked)
        {
            _logger.LogWarning("Posible robo de Refresh Token detectado para UsuarioId {UserId}. Revocando todas las sesiones.", existingToken.UsuarioId);
            var activeTokens = await _db.RefreshTokens
                .IgnoreQueryFilters()
                .Where(rt => rt.UsuarioId == existingToken.UsuarioId && !rt.IsRevoked)
                .ToListAsync(ct);

            foreach (var t in activeTokens)
            {
                t.IsRevoked = true;
                t.RevokedAt = DateTime.UtcNow;
                t.RevokedByIp = ipAddress;
            }
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("AUTH_TOKEN_THEFT_DETECTED", "RefreshToken", "Familia de tokens revocada", existingToken.TenantId, existingToken.UsuarioId, ct);
            return (null, "Sesión revocada por seguridad. Vuelve a iniciar sesión.");
        }

        if (existingToken.ExpiresAt <= DateTime.UtcNow || !existingToken.Usuario.IsActive || existingToken.Usuario.Tenant.Estado == TenantStatus.Suspended)
            return (null, "Tu sesión ha expirado.");

        var newRawToken = _jwt.GenerateSecureRefreshToken();
        var newHash = _jwt.ComputeTokenHash(newRawToken);

        existingToken.IsRevoked = true;
        existingToken.RevokedAt = DateTime.UtcNow;
        existingToken.RevokedByIp = ipAddress;
        existingToken.ReplacedByTokenHash = newHash;

        var replacement = new RefreshToken
        {
            TenantId = existingToken.TenantId,
            UsuarioId = existingToken.UsuarioId,
            TokenHash = newHash,
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedByIp = ipAddress
        };
        _db.RefreshTokens.Add(replacement);
        await _db.SaveChangesAsync(ct);

        var usuario = existingToken.Usuario;
        var roles = usuario.UsuarioRoles.Select(ur => ur.Rol.Nombre).Distinct().ToList();
        var perms = usuario.UsuarioRoles
            .SelectMany(ur => ur.Rol.RolPermisos)
            .Select(rp => rp.Permiso.Codigo)
            .Distinct()
            .ToList();

        if (usuario.IsPlatformAdmin)
        {
            foreach (var p in Permissions.GetAll())
                if (!perms.Contains(p)) perms.Add(p);
        }

        var (accessToken, expiresAt) = _jwt.GenerateAccessToken(usuario, roles, perms);
        var profile = new UserProfileDto(
            usuario.Id, usuario.TenantId, usuario.Tenant.Nombre, usuario.Tenant.PlanCodigo,
            usuario.Tenant.Estado.ToString(), usuario.Tenant.CreditosDisponibles,
            usuario.Nombres, usuario.Apellidos, usuario.Email, usuario.IsPlatformAdmin, roles, perms);

        return (new AuthResponse(accessToken, newRawToken, expiresAt, profile), null);
    }

    public async Task RevokeTokenAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken)) return;
        var hash = _jwt.ComputeTokenHash(rawRefreshToken);

        var token = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(rt => rt.TokenHash == hash, ct);

        if (token is not null && !token.IsRevoked)
        {
            token.IsRevoked = true;
            token.RevokedAt = DateTime.UtcNow;
            token.RevokedByIp = ipAddress;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task<UserProfileDto?> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var usuario = await _db.Usuarios
            .Include(u => u.Tenant)
            .Include(u => u.UsuarioRoles).ThenInclude(ur => ur.Rol).ThenInclude(r => r.RolPermisos).ThenInclude(rp => rp.Permiso)
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (usuario is null) return null;

        var roles = usuario.UsuarioRoles.Select(ur => ur.Rol.Nombre).Distinct().ToList();
        var perms = usuario.UsuarioRoles
            .SelectMany(ur => ur.Rol.RolPermisos)
            .Select(rp => rp.Permiso.Codigo)
            .Distinct()
            .ToList();

        if (usuario.IsPlatformAdmin)
        {
            foreach (var p in Permissions.GetAll())
                if (!perms.Contains(p)) perms.Add(p);
        }

        return new UserProfileDto(
            usuario.Id, usuario.TenantId, usuario.Tenant.Nombre, usuario.Tenant.PlanCodigo,
            usuario.Tenant.Estado.ToString(), usuario.Tenant.CreditosDisponibles,
            usuario.Nombres, usuario.Apellidos, usuario.Email, usuario.IsPlatformAdmin, roles, perms);
    }
}
