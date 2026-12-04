using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Buzon;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;

namespace RiqsiySunat.Application.Buzon;

public sealed record BuzonAdjuntoStored(
    string CodigoArchivo,
    string NombreArchivo,
    string? UrlDescarga,
    string? StorageKey);

public sealed record BuzonSyncExecutionSummary(
    int EmpresasProcesadas,
    int MensajesNuevos,
    int MensajesUrgentesNuevos,
    int TotalLeidosEnSunat,
    string? ErrorParcial);

public interface IBuzonService
{
    Task<BuzonResumenDto> ObtenerResumenAsync(Guid? empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<BuzonMensajeDto>> ListarMensajesAsync(
        Guid? empresaId,
        string? categoria,
        bool soloNoLeidos,
        bool soloUrgentes,
        bool soloConAdjuntos,
        string? search,
        CancellationToken ct = default);
    Task<(bool Success, string? Error)> MarcarLeidoAsync(Guid mensajeId, bool leido, CancellationToken ct = default);
    Task<(IReadOnlyList<Guid>? EmpresaIds, string? Error)> PrepararSincronizacionAsync(SincronizarBuzonRequest request, CancellationToken ct = default);
    Task<BuzonSyncExecutionSummary> EjecutarSincronizacionAsync(
        Guid tenantId,
        IReadOnlyList<Guid> empresaIds,
        string correlationId,
        int maxMensajes = 40,
        CancellationToken ct = default);
    Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarAdjuntoAsync(Guid mensajeId, int adjuntoIndex, CancellationToken ct = default);
}

public class BuzonService : IBuzonService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly ISecretVault _vault;
    private readonly IBuzonSolClient _buzonClient;
    private readonly IFileStorage _storage;
    private readonly ISunatProgressPublisher _progress;
    private readonly IAuditService _audit;
    private readonly ILogger<BuzonService> _logger;

    public BuzonService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        ISecretVault vault,
        IBuzonSolClient buzonClient,
        IFileStorage storage,
        ISunatProgressPublisher progress,
        IAuditService audit,
        ILogger<BuzonService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _vault = vault;
        _buzonClient = buzonClient;
        _storage = storage;
        _progress = progress;
        _audit = audit;
        _logger = logger;
    }

    public async Task<BuzonResumenDto> ObtenerResumenAsync(Guid? empresaId, CancellationToken ct = default)
    {
        var query = _db.BuzonMensajes.AsNoTracking().AsQueryable();
        if (empresaId.HasValue)
            query = query.Where(m => m.EmpresaId == empresaId.Value);

        var total = await query.CountAsync(ct);
        var noLeidos = await query.CountAsync(m => !m.Leido, ct);
        var urgentes = await query.CountAsync(m => m.Urgente, ct);
        var conAdjuntos = await query.CountAsync(m => m.TieneAdjuntos, ct);
        var citaciones = await query.CountAsync(m => m.Categoria == "Citaciones" || m.Categoria == "Resoluciones", ct);
        var ultimaSync = await query
            .OrderByDescending(m => m.SincronizadoUtc)
            .Select(m => (DateTime?)m.SincronizadoUtc)
            .FirstOrDefaultAsync(ct);

        return new BuzonResumenDto(total, noLeidos, urgentes, conAdjuntos, citaciones, ultimaSync);
    }

    public async Task<IReadOnlyList<BuzonMensajeDto>> ListarMensajesAsync(
        Guid? empresaId,
        string? categoria,
        bool soloNoLeidos,
        bool soloUrgentes,
        bool soloConAdjuntos,
        string? search,
        CancellationToken ct = default)
    {
        var query = _db.BuzonMensajes
            .AsNoTracking()
            .Include(m => m.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(m => m.EmpresaId == empresaId.Value);

        if (!string.IsNullOrWhiteSpace(categoria) && !categoria.Equals("todas", StringComparison.OrdinalIgnoreCase))
            query = query.Where(m => m.Categoria == categoria);

        if (soloNoLeidos)
            query = query.Where(m => !m.Leido);

        if (soloUrgentes)
            query = query.Where(m => m.Urgente);

        if (soloConAdjuntos)
            query = query.Where(m => m.TieneAdjuntos);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(m =>
                m.Asunto.ToLower().Contains(term) ||
                (m.CodigoDocumento != null && m.CodigoDocumento.ToLower().Contains(term)) ||
                m.Empresa.Ruc.Contains(term) ||
                m.Empresa.RazonSocial.ToLower().Contains(term));
        }

        var rows = await query
            .OrderByDescending(m => m.FechaNotificacionUtc)
            .ThenByDescending(m => m.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    public async Task<(bool Success, string? Error)> MarcarLeidoAsync(Guid mensajeId, bool leido, CancellationToken ct = default)
    {
        var msg = await _db.BuzonMensajes.FirstOrDefaultAsync(m => m.Id == mensajeId, ct);
        if (msg is null) return (false, "Mensaje no encontrado.");

        msg.Leido = leido;
        msg.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return (true, null);
    }

    public async Task<(IReadOnlyList<Guid>? EmpresaIds, string? Error)> PrepararSincronizacionAsync(
        SincronizarBuzonRequest request,
        CancellationToken ct = default)
    {
        var (allowed, moduleErr) = await _featureGuard.EnsureModuleEnabledAsync("BuzonSol", ct);
        if (!allowed) return (null, moduleErr);

        if (request.TodasLasEmpresas || !request.EmpresaId.HasValue)
        {
            var ids = await _db.Empresas
                .AsNoTracking()
                .Where(e => e.Activa)
                .OrderBy(e => e.RazonSocial)
                .Select(e => e.Id)
                .ToListAsync(ct);

            if (ids.Count == 0)
                return (null, "No tienes empresas activas registradas para sincronizar.");

            return (ids, null);
        }

        var exists = await _db.Empresas.AsNoTracking().AnyAsync(e => e.Id == request.EmpresaId.Value, ct);
        if (!exists) return (null, "La empresa seleccionada no existe.");

        return ([request.EmpresaId.Value], null);
    }

    public async Task<BuzonSyncExecutionSummary> EjecutarSincronizacionAsync(
        Guid tenantId,
        IReadOnlyList<Guid> empresaIds,
        string correlationId,
        int maxMensajes = 40,
        CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var empresas = await _db.Empresas
            .Where(e => empresaIds.Contains(e.Id))
            .OrderBy(e => e.RazonSocial)
            .ToListAsync(ct);

        if (empresas.Count == 0)
            return new BuzonSyncExecutionSummary(0, 0, 0, 0, "No se encontraron empresas válidas.");

        var primaryEmpresaId = empresas[0].Id;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, primaryEmpresaId, correlationId, "sincronizacion_buzon", estado, pct, msg, DateTime.UtcNow), ct);

        var totalNuevos = 0;
        var totalUrgentesNuevos = 0;
        var totalLeidosSunat = 0;
        var errores = new List<string>();
        var procesadas = 0;

        await Emit("en_progreso", 5, $"Iniciando sincronización de Buzón SOL ({empresas.Count} empresa{(empresas.Count == 1 ? "" : "s")})...");

        for (var idx = 0; idx < empresas.Count; idx++)
        {
            ct.ThrowIfCancellationRequested();
            if (idx > 0)
                await Task.Delay(1200, ct);

            var empresa = empresas[idx];
            var basePct = 10 + (int)Math.Round(idx * 80.0 / Math.Max(1, empresas.Count));
            var span = Math.Max(10, (int)Math.Round(80.0 / Math.Max(1, empresas.Count)));

            await Emit("en_progreso", basePct, $"Conectando al Buzón SOL de {empresa.RazonSocial} ({idx + 1}/{empresas.Count})...");

            try
            {
                var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
                var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);

                var syncResult = await _buzonClient.SincronizarMensajesAsync(
                    tenantId,
                    empresa.Ruc,
                    usuarioSol,
                    claveSol,
                    Math.Clamp(maxMensajes, 5, 100),
                    (subPct, subMsg) => Emit("en_progreso", Math.Min(92, basePct + (int)Math.Round(subPct * span / 100.0)), $"{empresa.RazonSocial}: {subMsg}"),
                    ct);

                if (!syncResult.Exito)
                {
                    errores.Add($"{empresa.RazonSocial}: {syncResult.MensajeError ?? "No se pudo leer el Buzón SOL."}");
                    continue;
                }

                procesadas++;
                totalLeidosSunat += syncResult.Mensajes.Count;

                var incomingIds = syncResult.Mensajes.Select(m => m.SunatMsgId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var existingMap = (await _db.BuzonMensajes
                    .Where(m => m.EmpresaId == empresa.Id && incomingIds.Contains(m.SunatMsgId))
                    .ToListAsync(ct))
                    .ToDictionary(m => m.SunatMsgId, StringComparer.OrdinalIgnoreCase);

                var now = DateTime.UtcNow;
                foreach (var raw in syncResult.Mensajes)
                {
                    var (categoria, urgente, codigoDoc) = BuzonMensajeClassifier.Classify(raw.Asunto, raw.CodigoDocumento);
                    var storedAdjuntos = new List<BuzonAdjuntoStored>();

                    for (var aIdx = 0; aIdx < raw.Adjuntos.Count; aIdx++)
                    {
                        var adj = raw.Adjuntos[aIdx];
                        string? storageKey = null;
                        if (adj.ContenidoBytes is { Length: > 0 })
                        {
                            var safeCode = SanitizePathSegment(string.IsNullOrWhiteSpace(adj.CodigoArchivo) ? $"adj{aIdx}" : adj.CodigoArchivo);
                            storageKey = $"tenant-{tenantId:N}/empresas/{empresa.Ruc}/buzon/{SanitizePathSegment(raw.SunatMsgId)}-{safeCode}.pdf";
                            await _storage.SaveAsync(storageKey, adj.ContenidoBytes, ct);
                        }

                        storedAdjuntos.Add(new BuzonAdjuntoStored(
                            adj.CodigoArchivo,
                            adj.NombreArchivo,
                            adj.UrlDescarga,
                            storageKey));
                    }

                    if (existingMap.TryGetValue(raw.SunatMsgId, out var existing))
                    {
                        existing.SincronizadoUtc = now;
                        existing.UpdatedAt = now;
                        if (string.IsNullOrWhiteSpace(existing.ResumenContenido) && !string.IsNullOrWhiteSpace(raw.ResumenContenido))
                            existing.ResumenContenido = Truncate(raw.ResumenContenido, 3900);
                        if (storedAdjuntos.Count > 0 && !existing.TieneAdjuntos)
                        {
                            existing.TieneAdjuntos = true;
                            existing.AdjuntosJson = JsonSerializer.Serialize(storedAdjuntos);
                        }
                    }
                    else
                    {
                        var entity = new BuzonMensaje
                        {
                            TenantId = tenantId,
                            EmpresaId = empresa.Id,
                            SunatMsgId = Truncate(raw.SunatMsgId, 80),
                            CodigoDocumento = TruncateNullable(codigoDoc, 80),
                            Asunto = Truncate(string.IsNullOrWhiteSpace(raw.Asunto) ? "Notificación electrónica SUNAT" : raw.Asunto, 400),
                            Remitente = Truncate(string.IsNullOrWhiteSpace(raw.Remitente) ? "SUNAT" : raw.Remitente, 150),
                            Categoria = categoria,
                            Urgente = urgente,
                            Leido = raw.LeidoEnSunat,
                            TieneAdjuntos = storedAdjuntos.Count > 0,
                            FechaNotificacionUtc = raw.FechaNotificacionUtc,
                            ResumenContenido = TruncateNullable(raw.ResumenContenido, 3900),
                            AdjuntosJson = JsonSerializer.Serialize(storedAdjuntos),
                            RawMetadataJson = string.IsNullOrWhiteSpace(raw.RawJson) ? "{}" : raw.RawJson,
                            SincronizadoUtc = now
                        };

                        _db.BuzonMensajes.Add(entity);
                        existingMap[raw.SunatMsgId] = entity;
                        totalNuevos++;
                        if (urgente) totalUrgentesNuevos++;
                    }
                }

                await _db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Error sincronizando Buzón SOL de EmpresaId={EmpresaId}", empresa.Id);
                errores.Add($"{empresa.RazonSocial}: No fue posible consultar el Buzón SOL en este momento.");
            }
        }

        await _audit.LogAsync("BUZON_SOL_SYNC", "BuzonMensaje",
            $"Empresas={procesadas}/{empresas.Count}, Leídos={totalLeidosSunat}, Nuevos={totalNuevos}, Urgentes={totalUrgentesNuevos}",
            tenantId, null, ct);

        if (procesadas == 0 && errores.Count > 0)
        {
            var errMsg = errores[0];
            await Emit("error", 100, errMsg);
            return new BuzonSyncExecutionSummary(0, 0, 0, 0, errMsg);
        }

        var doneMsg = errores.Count > 0
            ? $"Sincronización parcial ({procesadas}/{empresas.Count} empresas): {totalNuevos} nuevo(s). Aviso: {errores[0]}"
            : totalNuevos > 0
                ? $"Sincronización completada: {totalNuevos} notificación{(totalNuevos == 1 ? "" : "es")} nueva{(totalNuevos == 1 ? "" : "s")} ({totalUrgentesNuevos} urgente{(totalUrgentesNuevos == 1 ? "" : "s")})."
                : $"Buzón SOL actualizado al día ({totalLeidosSunat} mensajes revisados, sin notificaciones nuevas).";

        await Emit("completado", 100, doneMsg);
        return new BuzonSyncExecutionSummary(
            procesadas,
            totalNuevos,
            totalUrgentesNuevos,
            totalLeidosSunat,
            errores.Count > 0 ? string.Join(" | ", errores) : null);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarAdjuntoAsync(
        Guid mensajeId,
        int adjuntoIndex,
        CancellationToken ct = default)
    {
        var msg = await _db.BuzonMensajes
            .Include(m => m.Empresa)
            .FirstOrDefaultAsync(m => m.Id == mensajeId, ct);

        if (msg is null) return (null, null, "Mensaje no encontrado.");

        var adjuntos = DeserializeAdjuntos(msg.AdjuntosJson);
        if (adjuntoIndex < 0 || adjuntoIndex >= adjuntos.Count)
            return (null, null, "El archivo adjunto solicitado no existe.");

        var target = adjuntos[adjuntoIndex];
        var safeFileName = string.IsNullOrWhiteSpace(target.NombreArchivo)
            ? $"Notificacion-{msg.SunatMsgId}-{adjuntoIndex + 1}.pdf"
            : target.NombreArchivo;

        if (!string.IsNullOrWhiteSpace(target.StorageKey))
        {
            var cached = await _storage.ReadAsync(target.StorageKey, ct);
            if (cached is { Length: > 0 })
                return (cached, safeFileName, null);
        }

        if (!_tenantContext.TenantId.HasValue)
            return (null, null, "Sesión no válida.");

        var usuarioSol = _vault.Decrypt(msg.Empresa.UsuarioSolEnc);
        var claveSol = _vault.Decrypt(msg.Empresa.ClaveSolEnc);

        var (bytes, remoteName, err) = await _buzonClient.DescargarAdjuntoAsync(
            _tenantContext.TenantId.Value,
            msg.Empresa.Ruc,
            usuarioSol,
            claveSol,
            msg.SunatMsgId,
            target.CodigoArchivo,
            target.UrlDescarga,
            ct);

        if (bytes is null || bytes.Length == 0)
            return (null, null, err ?? "No fue posible descargar el adjunto desde SUNAT.");

        var finalName = string.IsNullOrWhiteSpace(remoteName) ? safeFileName : remoteName;
        var storageKey = $"tenant-{_tenantContext.TenantId.Value:N}/empresas/{msg.Empresa.Ruc}/buzon/{SanitizePathSegment(msg.SunatMsgId)}-{adjuntoIndex}.pdf";
        await _storage.SaveAsync(storageKey, bytes, ct);

        adjuntos[adjuntoIndex] = target with { NombreArchivo = finalName, StorageKey = storageKey };
        msg.AdjuntosJson = JsonSerializer.Serialize(adjuntos);
        msg.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return (bytes, finalName, null);
    }

    private static BuzonMensajeDto ToDto(BuzonMensaje m)
    {
        var stored = DeserializeAdjuntos(m.AdjuntosJson);
        var dtoAdjuntos = stored.Select((a, idx) => new BuzonAdjuntoDto(
            idx,
            a.CodigoArchivo,
            string.IsNullOrWhiteSpace(a.NombreArchivo) ? $"Adjunto-{idx + 1}.pdf" : a.NombreArchivo,
            !string.IsNullOrWhiteSpace(a.StorageKey))).ToList();

        return new BuzonMensajeDto(
            m.Id,
            m.EmpresaId,
            m.Empresa?.Ruc ?? string.Empty,
            m.Empresa?.RazonSocial ?? string.Empty,
            m.SunatMsgId,
            m.CodigoDocumento,
            m.Asunto,
            m.Remitente,
            m.Categoria,
            m.Urgente,
            m.Leido,
            m.TieneAdjuntos || dtoAdjuntos.Count > 0,
            m.FechaNotificacionUtc,
            m.ResumenContenido,
            dtoAdjuntos,
            m.SincronizadoUtc);
    }

    private static List<BuzonAdjuntoStored> DeserializeAdjuntos(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<BuzonAdjuntoStored>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string SanitizePathSegment(string input)
    {
        var chars = input.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').Take(48).ToArray();
        return chars.Length == 0 ? "msg" : new string(chars);
    }

    private static string Truncate(string val, int max) => val.Length <= max ? val : val[..max];
    private static string? TruncateNullable(string? val, int max) => string.IsNullOrWhiteSpace(val) ? null : Truncate(val.Trim(), max);
}
