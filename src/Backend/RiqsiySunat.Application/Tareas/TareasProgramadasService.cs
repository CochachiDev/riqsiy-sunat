using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Buzon;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Sire;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Contracts.Tareas;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Tareas;

internal sealed record TareaParametrosPayload(
    string? TipoRegistroSire,
    bool SoloUrgentes);

public interface ITareasProgramadasService
{
    Task<IReadOnlyList<TareaProgramadaDto>> ListarAsync(Guid? empresaId, CancellationToken ct = default);
    Task<(TareaProgramadaDto? Data, string? Error)> CrearAsync(CrearTareaProgramadaRequest request, CancellationToken ct = default);
    Task<(TareaProgramadaDto? Data, string? Error)> ActualizarAsync(Guid tareaId, ActualizarTareaProgramadaRequest request, CancellationToken ct = default);
    Task<(TareaProgramadaDto? Data, string? Error)> CambiarEstadoAsync(Guid tareaId, bool activa, CancellationToken ct = default);
    Task<(bool Success, string? Error)> EliminarAsync(Guid tareaId, CancellationToken ct = default);
    Task<(EjecutarTareaAhoraResponse? Data, string? Error)> EjecutarAhoraAsync(Guid tareaId, CancellationToken ct = default);
    Task EjecutarTareaProgramadaAsync(Guid tenantId, Guid tareaId, string correlationId, CancellationToken ct = default);
}

public class TareasProgramadasService : ITareasProgramadasService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly IRecurringTaskScheduler _scheduler;
    private readonly IBuzonService _buzonService;
    private readonly ISireService _sireService;
    private readonly INotificationSender _notifications;
    private readonly ISunatProgressPublisher _progress;
    private readonly IAuditService _audit;
    private readonly ILogger<TareasProgramadasService> _logger;

    public TareasProgramadasService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        IRecurringTaskScheduler scheduler,
        IBuzonService buzonService,
        ISireService sireService,
        INotificationSender notifications,
        ISunatProgressPublisher progress,
        IAuditService audit,
        ILogger<TareasProgramadasService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _scheduler = scheduler;
        _buzonService = buzonService;
        _sireService = sireService;
        _notifications = notifications;
        _progress = progress;
        _audit = audit;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TareaProgramadaDto>> ListarAsync(Guid? empresaId, CancellationToken ct = default)
    {
        var query = _db.TareasProgramadas
            .AsNoTracking()
            .Include(t => t.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(t => t.EmpresaId == empresaId.Value);

        var rows = await query
            .OrderByDescending(t => t.Activa)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    public async Task<(TareaProgramadaDto? Data, string? Error)> CrearAsync(CrearTareaProgramadaRequest request, CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue)
            return (null, "Sesión no válida.");

        var (tipo, canal, validationErr) = ValidateAndParse(request.Nombre, request.TipoTarea, request.CronExpression, request.CanalNotificacion, request.DestinoNotificacion);
        if (validationErr is not null)
            return (null, validationErr);

        var moduleKey = tipo == TipoTareaProgramada.BuzonSol ? "BuzonSol" : "Sire";
        var (allowed, modErr) = await _featureGuard.EnsureModuleEnabledAsync(moduleKey, ct);
        if (!allowed) return (null, modErr);

        var tenantId = _tenantContext.TenantId.Value;
        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is not null)
        {
            if (tenant.MaxTareasProgramadas <= 0)
            {
                return (null, $"Tu plan actual ({tenant.PlanCodigo}) no incluye tareas programadas automáticas. Mejora tu plan en Mi Plan para automatizar revisiones.");
            }

            var currentTasks = await _db.TareasProgramadas.CountAsync(ct);
            if (currentTasks >= tenant.MaxTareasProgramadas)
            {
                return (null, $"Has alcanzado el límite de {tenant.MaxTareasProgramadas} tarea(s) programada(s) de tu plan {tenant.PlanCodigo}. Mejora tu plan en Mi Plan.");
            }
        }

        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == request.EmpresaId, ct);
        if (empresa is null)
            return (null, "La empresa seleccionada no existe.");

        var tareaId = Guid.NewGuid();
        var hangfireJobId = $"tarea-{tenantId:N}-{tareaId:N}";
        var destino = ResolveDestino(canal, request.DestinoNotificacion, empresa.CorreoNotificacion);

        var entity = new TareaProgramada
        {
            Id = tareaId,
            TenantId = tenantId,
            EmpresaId = empresa.Id,
            Nombre = request.Nombre.Trim(),
            TipoTarea = tipo,
            CronExpression = request.CronExpression.Trim(),
            ZonaHoraria = "America/Lima",
            ParametrosJson = JsonSerializer.Serialize(new TareaParametrosPayload(
                tipo == TipoTareaProgramada.SirePropuesta ? NormalizeTipoSire(request.TipoRegistroSire) : null,
                request.SoloUrgentes)),
            CanalNotificacion = canal,
            DestinoNotificacion = destino,
            Activa = request.Activa,
            HangfireJobId = hangfireJobId,
            UltimoEstado = "Pendiente"
        };

        _db.TareasProgramadas.Add(entity);
        await _db.SaveChangesAsync(ct);

        _scheduler.SyncRecurringJob(tenantId, entity.Id, entity.HangfireJobId, entity.CronExpression, entity.ZonaHoraria, entity.Activa);

        await _audit.LogAsync("TAREA_PROGRAMADA_CREATED", "TareaProgramada",
            $"Tarea '{entity.Nombre}' ({entity.TipoTarea}, cron '{entity.CronExpression}', activa={entity.Activa})",
            tenantId, _tenantContext.UserId, ct);

        entity.Empresa = empresa;
        return (ToDto(entity), null);
    }

    public async Task<(TareaProgramadaDto? Data, string? Error)> ActualizarAsync(
        Guid tareaId,
        ActualizarTareaProgramadaRequest request,
        CancellationToken ct = default)
    {
        var entity = await _db.TareasProgramadas
            .Include(t => t.Empresa)
            .FirstOrDefaultAsync(t => t.Id == tareaId, ct);

        if (entity is null) return (null, "Tarea programada no encontrada.");

        var (tipo, canal, validationErr) = ValidateAndParse(request.Nombre, request.TipoTarea, request.CronExpression, request.CanalNotificacion, request.DestinoNotificacion);
        if (validationErr is not null)
            return (null, validationErr);

        entity.Nombre = request.Nombre.Trim();
        entity.TipoTarea = tipo;
        entity.CronExpression = request.CronExpression.Trim();
        entity.CanalNotificacion = canal;
        entity.DestinoNotificacion = ResolveDestino(canal, request.DestinoNotificacion, entity.Empresa.CorreoNotificacion);
        entity.ParametrosJson = JsonSerializer.Serialize(new TareaParametrosPayload(
            tipo == TipoTareaProgramada.SirePropuesta ? NormalizeTipoSire(request.TipoRegistroSire) : null,
            request.SoloUrgentes));
        entity.Activa = request.Activa;
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        _scheduler.SyncRecurringJob(entity.TenantId, entity.Id, entity.HangfireJobId, entity.CronExpression, entity.ZonaHoraria, entity.Activa);

        await _audit.LogAsync("TAREA_PROGRAMADA_UPDATED", "TareaProgramada",
            $"Tarea '{entity.Nombre}' actualizada (cron '{entity.CronExpression}', activa={entity.Activa})",
            entity.TenantId, _tenantContext.UserId, ct);

        return (ToDto(entity), null);
    }

    public async Task<(TareaProgramadaDto? Data, string? Error)> CambiarEstadoAsync(Guid tareaId, bool activa, CancellationToken ct = default)
    {
        var entity = await _db.TareasProgramadas
            .Include(t => t.Empresa)
            .FirstOrDefaultAsync(t => t.Id == tareaId, ct);

        if (entity is null) return (null, "Tarea programada no encontrada.");

        entity.Activa = activa;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        _scheduler.SyncRecurringJob(entity.TenantId, entity.Id, entity.HangfireJobId, entity.CronExpression, entity.ZonaHoraria, entity.Activa);

        await _audit.LogAsync("TAREA_PROGRAMADA_TOGGLED", "TareaProgramada",
            $"Tarea '{entity.Nombre}' {(activa ? "activada" : "pausada")}",
            entity.TenantId, _tenantContext.UserId, ct);

        return (ToDto(entity), null);
    }

    public async Task<(bool Success, string? Error)> EliminarAsync(Guid tareaId, CancellationToken ct = default)
    {
        var entity = await _db.TareasProgramadas.FirstOrDefaultAsync(t => t.Id == tareaId, ct);
        if (entity is null) return (false, "Tarea programada no encontrada.");

        var jobId = entity.HangfireJobId;
        var nombre = entity.Nombre;
        var tenantId = entity.TenantId;

        _db.TareasProgramadas.Remove(entity);
        await _db.SaveChangesAsync(ct);

        _scheduler.RemoveRecurringJob(jobId);

        await _audit.LogAsync("TAREA_PROGRAMADA_DELETED", "TareaProgramada",
            $"Tarea '{nombre}' eliminada",
            tenantId, _tenantContext.UserId, ct);

        return (true, null);
    }

    public async Task<(EjecutarTareaAhoraResponse? Data, string? Error)> EjecutarAhoraAsync(Guid tareaId, CancellationToken ct = default)
    {
        var entity = await _db.TareasProgramadas.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tareaId, ct);
        if (entity is null) return (null, "Tarea programada no encontrada.");

        var correlationId = $"tarea-manual-{entity.Id:N}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        var hangfireId = _scheduler.EnqueueImmediateExecution(entity.TenantId, entity.Id, correlationId);

        return (new EjecutarTareaAhoraResponse(
            entity.Id,
            hangfireId,
            $"Ejecución de '{entity.Nombre}' encolada en segundo plano."), null);
    }

    public async Task EjecutarTareaProgramadaAsync(Guid tenantId, Guid tareaId, string correlationId, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var tarea = await _db.TareasProgramadas
            .Include(t => t.Empresa)
            .FirstOrDefaultAsync(t => t.Id == tareaId, ct);

        if (tarea is null) return;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, tarea.EmpresaId, correlationId, "tarea_programada", estado, pct, msg, DateTime.UtcNow), ct);

        var parametros = ParseParametros(tarea.ParametrosJson);
        await Emit("en_progreso", 10, $"Ejecutando tarea programada '{tarea.Nombre}'...");

        try
        {
            string resumen;
            bool shouldNotify;
            string notifTitle;
            string notifBody;

            if (tarea.TipoTarea == TipoTareaProgramada.BuzonSol)
            {
                var sync = await _buzonService.EjecutarSincronizacionAsync(
                    tenantId, [tarea.EmpresaId], correlationId, maxMensajes: 40, ct: ct);

                if (sync.EmpresasProcesadas == 0 && !string.IsNullOrWhiteSpace(sync.ErrorParcial))
                    throw new InvalidOperationException(sync.ErrorParcial);

                resumen = sync.MensajesNuevos > 0
                    ? $"Buzón sincronizado: {sync.MensajesNuevos} nuevos ({sync.MensajesUrgentesNuevos} urgentes)."
                    : $"Buzón al día ({sync.TotalLeidosEnSunat} mensajes revisados, sin novedades).";

                shouldNotify = parametros.SoloUrgentes
                    ? sync.MensajesUrgentesNuevos > 0
                    : sync.MensajesNuevos > 0;

                notifTitle = $"[RIQSIY SUNAT] {sync.MensajesNuevos} notificación(es) nueva(s) en Buzón SOL - {tarea.Empresa.RazonSocial}";
                notifBody = $"Empresa: {tarea.Empresa.RazonSocial} (RUC {tarea.Empresa.Ruc}). " +
                            $"Se detectaron {sync.MensajesNuevos} notificación(es) nueva(s) en el Buzón Electrónico SOL " +
                            $"({sync.MensajesUrgentesNuevos} urgente(s)). Ingresa a RIQSIY SUNAT para revisarlos.";
            }
            else
            {
                // Propuesta SIRE del periodo actual (hora Perú)
                var peruNow = DateTime.UtcNow.AddHours(-5);
                var periodo = $"{peruNow:yyyyMM}";
                var tipoSire = string.Equals(parametros.TipoRegistroSire, "RvieVentas", StringComparison.OrdinalIgnoreCase)
                    ? TipoRegistroSire.RvieVentas
                    : TipoRegistroSire.RceCompras;

                var (propuestaDto, prepErr) = await _sireService.PrepararConsultaPropuestaAsync(
                    new ConsultarSirePropuestaRequest(tarea.EmpresaId, tipoSire.ToString(), periodo), ct);

                if (propuestaDto is null)
                    throw new InvalidOperationException(prepErr ?? "No se pudo preparar la consulta SIRE programada.");

                await _sireService.EjecutarConsultaPropuestaAsync(tenantId, propuestaDto.Id, correlationId, ct);

                var updatedProp = await _db.SirePropuestas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == propuestaDto.Id, ct);
                if (updatedProp is null || updatedProp.Estado == EstadoJob.Fallido)
                    throw new InvalidOperationException(updatedProp?.MensajeError ?? "La consulta SIRE programada no pudo completarse.");

                resumen = $"SIRE {(tipoSire == TipoRegistroSire.RceCompras ? "RCE Compras" : "RVIE Ventas")} {periodo}: {updatedProp.TotalRegistros} comprobantes (S/ {updatedProp.MontoTotal:N2}).";
                shouldNotify = true;
                notifTitle = $"[RIQSIY SUNAT] Propuesta SIRE {periodo} lista - {tarea.Empresa.RazonSocial}";
                notifBody = $"Empresa: {tarea.Empresa.RazonSocial} (RUC {tarea.Empresa.Ruc}). {resumen}";
            }

            if (shouldNotify && tarea.CanalNotificacion != CanalNotificacion.Ninguno && !string.IsNullOrWhiteSpace(tarea.DestinoNotificacion))
            {
                var (sent, info) = tarea.CanalNotificacion == CanalNotificacion.Email
                    ? await _notifications.SendEmailAsync(tarea.DestinoNotificacion, notifTitle, $"<p>{System.Net.WebUtility.HtmlEncode(notifBody)}</p>", ct)
                    : await _notifications.SendWhatsAppAsync(tarea.DestinoNotificacion, notifTitle, notifBody, tarea.Empresa.Ruc, ct);

                resumen += sent
                    ? $" Alerta enviada por {tarea.CanalNotificacion}."
                    : $" Aviso pendiente ({info ?? "canal no configurado"}).";
            }

            tarea.UltimaEjecucionUtc = DateTime.UtcNow;
            tarea.UltimoEstado = "Exitoso";
            tarea.UltimoResumen = resumen.Length > 500 ? resumen[..500] : resumen;
            tarea.TotalEjecuciones++;
            tarea.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("completado", 100, $"Tarea '{tarea.Nombre}' completada: {resumen}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error ejecutando tarea programada TareaId={TareaId} TenantId={TenantId}", tareaId, tenantId);
            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No fue posible completar la tarea programada en SUNAT.";

            tarea.UltimaEjecucionUtc = DateTime.UtcNow;
            tarea.UltimoEstado = "Error";
            tarea.UltimoResumen = friendly.Length > 500 ? friendly[..500] : friendly;
            tarea.TotalEjecuciones++;
            tarea.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("error", 100, $"Tarea '{tarea.Nombre}': {friendly}");
        }
    }

    private static (TipoTareaProgramada Tipo, CanalNotificacion Canal, string? Error) ValidateAndParse(
        string? nombre,
        string? tipoRaw,
        string? cron,
        string? canalRaw,
        string? destino)
    {
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Trim().Length < 3)
            return (default, default, "Ingresa un nombre descriptivo para la tarea (mínimo 3 caracteres).");

        if (!Enum.TryParse<TipoTareaProgramada>(tipoRaw, ignoreCase: true, out var tipo))
            return (default, default, "Tipo de tarea no válido. Elige Buzón SOL o Propuesta SIRE.");

        if (!CronValidator.IsValidFiveFieldCron(cron))
            return (default, default, "La programación horaria no es válida. Selecciona una frecuencia o una expresión de 5 campos.");

        if (!Enum.TryParse<CanalNotificacion>(canalRaw, ignoreCase: true, out var canal))
            return (default, default, "Canal de notificación no válido.");

        if (canal == CanalNotificacion.Email && !string.IsNullOrWhiteSpace(destino) && !destino.Contains('@'))
            return (default, default, "Ingresa un correo electrónico válido para recibir alertas.");

        if (canal == CanalNotificacion.WhatsApp && string.IsNullOrWhiteSpace(destino))
            return (default, default, "Ingresa el número de WhatsApp (ej. +51999888777) para recibir alertas.");

        return (tipo, canal, null);
    }

    private static string? ResolveDestino(CanalNotificacion canal, string? destinoInput, string? correoEmpresa)
    {
        if (canal == CanalNotificacion.Ninguno) return null;
        if (!string.IsNullOrWhiteSpace(destinoInput)) return destinoInput.Trim();
        return canal == CanalNotificacion.Email ? correoEmpresa : null;
    }

    private static string NormalizeTipoSire(string? raw)
        => string.Equals(raw, "RvieVentas", StringComparison.OrdinalIgnoreCase) ? "RvieVentas" : "RceCompras";

    private static TareaParametrosPayload ParseParametros(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new TareaParametrosPayload(null, false);
        try
        {
            return JsonSerializer.Deserialize<TareaParametrosPayload>(json) ?? new TareaParametrosPayload(null, false);
        }
        catch
        {
            return new TareaParametrosPayload(null, false);
        }
    }

    private static TareaProgramadaDto ToDto(TareaProgramada t)
    {
        var p = ParseParametros(t.ParametrosJson);
        return new TareaProgramadaDto(
            t.Id,
            t.EmpresaId,
            t.Empresa?.Ruc ?? string.Empty,
            t.Empresa?.RazonSocial ?? string.Empty,
            t.Nombre,
            t.TipoTarea.ToString(),
            t.CronExpression,
            t.ZonaHoraria,
            t.CanalNotificacion.ToString(),
            t.DestinoNotificacion,
            t.Activa,
            p.TipoRegistroSire,
            p.SoloUrgentes,
            t.UltimaEjecucionUtc,
            t.UltimoEstado,
            t.UltimoResumen,
            t.TotalEjecuciones,
            t.CreatedAt);
    }
}
