using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Sunat;

public interface ISunatOnboardingService
{
    Task EjecutarValidacionSolAsync(Guid tenantId, Guid empresaId, string jobId, CancellationToken ct = default);
    Task EjecutarAutoCredencialesApiAsync(Guid tenantId, Guid empresaId, string jobId, bool obtenerSire, bool obtenerCpe, CancellationToken ct = default);
    Task<SunatSessionStatusDto?> GetSessionStatusAsync(Guid empresaId, CancellationToken ct = default);
}

public class SunatOnboardingService : ISunatOnboardingService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ISecretVault _vault;
    private readonly ISunatTokenBroker _tokenBroker;
    private readonly ISunatAutomationEngine _automation;
    private readonly ISunatProgressPublisher _progress;
    private readonly IAuditService _audit;
    private readonly ILogger<SunatOnboardingService> _logger;

    public SunatOnboardingService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ISecretVault vault,
        ISunatTokenBroker tokenBroker,
        ISunatAutomationEngine automation,
        ISunatProgressPublisher progress,
        IAuditService audit,
        ILogger<SunatOnboardingService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _vault = vault;
        _tokenBroker = tokenBroker;
        _automation = automation;
        _progress = progress;
        _audit = audit;
        _logger = logger;
    }

    public async Task EjecutarValidacionSolAsync(Guid tenantId, Guid empresaId, string jobId, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresaId, jobId, "validar_sol", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            await Emit("en_progreso", 5, "Preparando validación de acceso con SUNAT...");

            var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, ct);
            if (empresa is null)
            {
                await Emit("error", 100, "La empresa seleccionada ya no existe.");
                return;
            }

            var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
            var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);

            var session = await _tokenBroker.GetOrAcquireSessionAsync(
                tenantId,
                empresa.Ruc,
                usuarioSol,
                claveSol,
                forceRefresh: true,
                onProgress: (pct, msg) => Emit("en_progreso", pct, msg),
                ct: ct);

            empresa.CredencialesValidas = true;
            empresa.TipoUsuarioSol = ParseTipoUsuario(session.TipoUsuarioSol);
            empresa.UltimaValidacionUtc = DateTime.UtcNow;
            empresa.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("SUNAT_SOL_VALIDATED", "Empresa",
                $"RUC {empresa.Ruc} validado ({empresa.TipoUsuarioSol}). Sesión activa en caché hasta {session.ExpiresAtUtc:HH:mm} UTC.",
                tenantId, null, ct);

            await Emit("completado", 100, $"Acceso SOL verificado correctamente ({empresa.TipoUsuarioSol}).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validando Clave SOL para EmpresaId={EmpresaId} TenantId={TenantId}", empresaId, tenantId);

            var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, ct);
            if (empresa is not null)
            {
                empresa.CredencialesValidas = false;
                empresa.UltimaValidacionUtc = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
            }

            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No se pudo validar el acceso con SUNAT. Verifica RUC, usuario y clave SOL e inténtalo nuevamente.";
            await Emit("error", 100, friendly);
        }
    }

    public async Task EjecutarAutoCredencialesApiAsync(
        Guid tenantId, Guid empresaId, string jobId, bool obtenerSire, bool obtenerCpe, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresaId, jobId, "obtener_credenciales_api", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            await Emit("en_progreso", 5, "Iniciando obtención automática de credenciales de servicios SUNAT...");

            var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, ct);
            if (empresa is null)
            {
                await Emit("error", 100, "La empresa seleccionada ya no existe.");
                return;
            }

            var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
            var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);

            var result = await _automation.HarvestApiCredentialsAsync(
                empresa.Ruc,
                usuarioSol,
                claveSol,
                obtenerSire,
                obtenerCpe,
                onProgress: (pct, msg) => Emit("en_progreso", pct, msg),
                ct: ct);

            if (!result.Exito)
            {
                await Emit("error", 100, result.MensajeError ?? "No se pudieron obtener las credenciales en SUNAT.");
                return;
            }

            var updated = new List<string>();
            if (!string.IsNullOrWhiteSpace(result.SireClientId) && !string.IsNullOrWhiteSpace(result.SireClientSecret))
            {
                empresa.SireClientIdEnc = _vault.Encrypt(result.SireClientId.Trim());
                empresa.SireClientSecretEnc = _vault.Encrypt(result.SireClientSecret.Trim());
                empresa.SireConfigurado = true;
                updated.Add("SIRE");
            }

            if (!string.IsNullOrWhiteSpace(result.CpeClientId) && !string.IsNullOrWhiteSpace(result.CpeClientSecret))
            {
                empresa.CpeClientIdEnc = _vault.Encrypt(result.CpeClientId.Trim());
                empresa.CpeClientSecretEnc = _vault.Encrypt(result.CpeClientSecret.Trim());
                empresa.CpeConfigurado = true;
                updated.Add("Validación CPE");
            }

            empresa.CredencialesValidas = true;
            if (!string.IsNullOrWhiteSpace(result.TipoUsuarioSol))
                empresa.TipoUsuarioSol = ParseTipoUsuario(result.TipoUsuarioSol);
            empresa.UltimaValidacionUtc = DateTime.UtcNow;
            empresa.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("SUNAT_API_CREDENTIALS_HARVESTED", "Empresa",
                $"RUC {empresa.Ruc}: configurados [{string.Join(", ", updated)}]", tenantId, null, ct);

            var msgFinal = updated.Count > 0
                ? $"Credenciales configuradas y cifradas: {string.Join(" y ", updated)}."
                : "Acceso validado, pero no se encontraron nuevas credenciales activas para guardar.";

            await Emit("completado", 100, msgFinal);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error obteniendo credenciales API SUNAT para EmpresaId={EmpresaId}", empresaId);
            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No fue posible obtener las credenciales automáticamente en SUNAT. Inténtalo nuevamente.";
            await Emit("error", 100, friendly);
        }
    }

    public async Task<SunatSessionStatusDto?> GetSessionStatusAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue) return null;

        var empresa = await _db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId, ct);
        if (empresa is null) return null;

        var cached = await _tokenBroker.GetCachedSessionAsync(_tenantContext.TenantId.Value, empresa.Ruc, ct);
        if (cached is null)
            return new SunatSessionStatusDto(empresa.Id, empresa.Ruc, false, null, 0);

        var remaining = Math.Max(0, (int)Math.Ceiling((cached.ExpiresAtUtc - DateTime.UtcNow).TotalMinutes));
        return new SunatSessionStatusDto(empresa.Id, empresa.Ruc, true, cached.ExpiresAtUtc, remaining);
    }

    private static TipoUsuarioSol ParseTipoUsuario(string? tipo) => tipo?.ToLowerInvariant() switch
    {
        "primario" or "principal" => TipoUsuarioSol.Primario,
        "secundario" => TipoUsuarioSol.Secundario,
        _ => TipoUsuarioSol.Desconocido
    };
}
