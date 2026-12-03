using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Entities;

namespace RiqsiySunat.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly IAppDbContext _db;
    private readonly ILogger<AuditService> _logger;

    public AuditService(IAppDbContext db, ILogger<AuditService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task LogAsync(
        string accion,
        string? entidad = null,
        string? detalle = null,
        Guid? tenantId = null,
        Guid? usuarioId = null,
        CancellationToken ct = default)
    {
        _logger.LogInformation("[AUDIT] Accion={Accion} Entidad={Entidad} TenantId={TenantId} UserId={UserId} Detalle={Detalle}",
            accion, entidad, tenantId, usuarioId, detalle);

        _db.AuditLogs.Add(new AuditLog
        {
            Accion = accion,
            Entidad = entidad,
            Detalle = detalle,
            TenantId = tenantId,
            UsuarioId = usuarioId
        });

        await _db.SaveChangesAsync(ct);
    }
}
