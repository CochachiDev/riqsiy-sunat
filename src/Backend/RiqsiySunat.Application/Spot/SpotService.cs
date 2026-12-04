using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Spot;

public interface ISpotExcelExporter
{
    byte[] ExportSpotConsulta(SpotConsulta consulta, string rucEmpresa, string razonSocial, IReadOnlyList<SpotRegistroDto> registros);
}

public interface ISpotService
{
    Task<(SpotConsultaDto? Data, string? Error)> PrepararConsultaAsync(ConsultarSpotRequest request, CancellationToken ct = default);
    Task EjecutarConsultaAsync(Guid tenantId, Guid consultaId, string correlationId, CancellationToken ct = default);
    Task<IReadOnlyList<SpotConsultaDto>> ListarConsultasAsync(Guid? empresaId, string? tipoSpot, CancellationToken ct = default);
    Task<SpotConsultaDetailDto?> ObtenerDetalleAsync(Guid consultaId, string? search, CancellationToken ct = default);
    Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarExcelAsync(Guid consultaId, CancellationToken ct = default);
}

public class SpotService : ISpotService
{
    private const int MaxParallelWindowsPerRuc = 2;

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly ISecretVault _vault;
    private readonly ISpotClient _spotClient;
    private readonly ISpotExcelExporter _excelExporter;
    private readonly ISunatProgressPublisher _progress;
    private readonly IAuditService _audit;
    private readonly ILogger<SpotService> _logger;

    public SpotService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        ISecretVault vault,
        ISpotClient spotClient,
        ISpotExcelExporter excelExporter,
        ISunatProgressPublisher progress,
        IAuditService audit,
        ILogger<SpotService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _vault = vault;
        _spotClient = spotClient;
        _excelExporter = excelExporter;
        _progress = progress;
        _audit = audit;
        _logger = logger;
    }

    public async Task<(SpotConsultaDto? Data, string? Error)> PrepararConsultaAsync(ConsultarSpotRequest request, CancellationToken ct = default)
    {
        var (allowed, modErr) = await _featureGuard.EnsureModuleEnabledAsync("Spot", ct);
        if (!allowed) return (null, modErr);

        if (!Enum.TryParse<TipoSpot>(request.TipoSpot, ignoreCase: true, out var tipoSpot))
            return (null, "Tipo de consulta SPOT no válido. Elige Detracciones, Percepciones o Retenciones.");

        var rol = string.Equals(request.RolContribuyente, "Agente", StringComparison.OrdinalIgnoreCase)
            ? "Agente"
            : "Sujeto";

        if (!DateOnly.TryParse(request.FechaInicio, out var inicio) || !DateOnly.TryParse(request.FechaFin, out var fin))
            return (null, "Selecciona un rango de fechas válido (inicio y fin).");

        if (fin < inicio)
            return (null, "La fecha fin debe ser igual o posterior a la fecha inicio.");

        if (fin.DayNumber - inicio.DayNumber > SpotDatePartitioner.MaxRangeDays)
            return (null, "El rango máximo permitido por consulta es de 24 meses.");

        var empresa = await _db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmpresaId, ct);
        if (empresa is null)
            return (null, "La empresa seleccionada no existe.");

        var windows = SpotDatePartitioner.PartitionByCalendarMonth(inicio, fin);

        var consulta = new SpotConsulta
        {
            EmpresaId = empresa.Id,
            TipoSpot = tipoSpot,
            RolContribuyente = rol,
            FechaInicio = inicio,
            FechaFin = fin,
            Estado = EstadoJob.Pendiente,
            TotalVentanas = windows.Count,
            DatosJson = "[]"
        };

        _db.SpotConsultas.Add(consulta);
        await _db.SaveChangesAsync(ct);

        return (ToDto(consulta, empresa.Ruc, empresa.RazonSocial), null);
    }

    public async Task EjecutarConsultaAsync(Guid tenantId, Guid consultaId, string correlationId, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var consulta = await _db.SpotConsultas
            .Include(c => c.Empresa)
            .FirstOrDefaultAsync(c => c.Id == consultaId, ct);

        if (consulta is null) return;
        var empresa = consulta.Empresa;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresa.Id, correlationId, "consulta_spot", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            consulta.Estado = EstadoJob.Procesando;
            consulta.MensajeError = null;
            await _db.SaveChangesAsync(ct);

            var windows = SpotDatePartitioner.PartitionByCalendarMonth(consulta.FechaInicio, consulta.FechaFin);
            await Emit("en_progreso", 8, $"Particionando rango en {windows.Count} ventana{(windows.Count == 1 ? "" : "s")} mensual{(windows.Count == 1 ? "" : "es")} para {consulta.TipoSpot}...");

            var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
            var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);

            using var semaphore = new SemaphoreSlim(MaxParallelWindowsPerRuc, MaxParallelWindowsPerRuc);
            var results = new SpotWindowResult[windows.Count];
            var completedCount = 0;

            var tasks = windows.Select(async (w, idx) =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    var res = await _spotClient.ConsultarVentanaAsync(
                        tenantId,
                        empresa.Ruc,
                        usuarioSol,
                        claveSol,
                        consulta.TipoSpot,
                        consulta.RolContribuyente,
                        w.Inicio,
                        w.Fin,
                        ct);

                    results[idx] = res;
                    var done = Interlocked.Increment(ref completedCount);
                    var pct = Math.Min(90, 12 + (int)Math.Round(done * 78.0 / Math.Max(1, windows.Count)));
                    await Emit("en_progreso", pct, $"Consultando {consulta.TipoSpot} ({done} de {windows.Count} meses: {w.Inicio:yyyy-MM})...");
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToArray();

            await Task.WhenAll(tasks);

            var failedWindows = results.Where(r => r is not null && !r.Exito).ToList();
            var succeededWindows = results.Where(r => r is not null && r.Exito).ToList();

            if (succeededWindows.Count == 0 && failedWindows.Count > 0)
            {
                var err = failedWindows[0].MensajeError ?? "No fue posible consultar el módulo SPOT en SUNAT.";
                consulta.Estado = EstadoJob.Fallido;
                consulta.MensajeError = err.Length > 500 ? err[..500] : err;
                consulta.ConsultadoUtc = DateTime.UtcNow;
                consulta.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);

                await Emit("error", 100, consulta.MensajeError);
                return;
            }

            var allRecords = succeededWindows.SelectMany(w => w.Registros);
            var consolidated = SpotDatePartitioner.ConsolidateAndDeduplicate(allRecords);

            consulta.TotalRegistros = consolidated.Count;
            consulta.MontoTotal = consolidated.Sum(r => r.MontoSpot);
            consulta.DatosJson = JsonSerializer.Serialize(consolidated);
            consulta.Estado = EstadoJob.Completado;
            consulta.ConsultadoUtc = DateTime.UtcNow;
            consulta.UpdatedAt = DateTime.UtcNow;
            consulta.MensajeError = failedWindows.Count > 0
                ? $"Se completaron {succeededWindows.Count} de {windows.Count} ventanas mensuales. Algunas ventanas no respondieron en SUNAT."
                : null;

            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync("SPOT_CONSULTA_COMPLETED", "SpotConsulta",
                $"{consulta.TipoSpot} ({consulta.RolContribuyente}) {consulta.FechaInicio:yyyy-MM-dd}..{consulta.FechaFin:yyyy-MM-dd}: {consulta.TotalRegistros} registros, S/ {consulta.MontoTotal:N2}",
                tenantId, null, ct);

            var doneMsg = consulta.TotalRegistros > 0
                ? $"Consulta {consulta.TipoSpot} completada: {consulta.TotalRegistros} registros consolidados (S/ {consulta.MontoTotal:N2})."
                : $"Consulta {consulta.TipoSpot} completada: no se encontraron movimientos en el rango seleccionado.";

            await Emit("completado", 100, doneMsg);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error en consulta SPOT ConsultaId={ConsultaId} TenantId={TenantId}", consultaId, tenantId);
            consulta.Estado = EstadoJob.Fallido;
            consulta.MensajeError = ex is InvalidOperationException
                ? ex.Message
                : "No fue posible completar la consulta SPOT en SUNAT. Inténtalo nuevamente.";
            consulta.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("error", 100, consulta.MensajeError);
        }
    }

    public async Task<IReadOnlyList<SpotConsultaDto>> ListarConsultasAsync(Guid? empresaId, string? tipoSpot, CancellationToken ct = default)
    {
        var query = _db.SpotConsultas
            .AsNoTracking()
            .Include(c => c.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(c => c.EmpresaId == empresaId.Value);

        if (!string.IsNullOrWhiteSpace(tipoSpot) && Enum.TryParse<TipoSpot>(tipoSpot, ignoreCase: true, out var parsedTipo))
            query = query.Where(c => c.TipoSpot == parsedTipo);

        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        return rows.Select(c => ToDto(c)).ToList();
    }

    public async Task<SpotConsultaDetailDto?> ObtenerDetalleAsync(Guid consultaId, string? search, CancellationToken ct = default)
    {
        var consulta = await _db.SpotConsultas
            .AsNoTracking()
            .Include(c => c.Empresa)
            .FirstOrDefaultAsync(c => c.Id == consultaId, ct);

        if (consulta is null) return null;

        var registros = DeserializeRegistros(consulta.DatosJson);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            registros = registros.Where(r =>
                r.NumeroConstancia.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.RucContraparte.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.RazonSocialContraparte.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (r.SerieNumero?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }

        return new SpotConsultaDetailDto(ToDto(consulta), registros);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarExcelAsync(Guid consultaId, CancellationToken ct = default)
    {
        var consulta = await _db.SpotConsultas
            .AsNoTracking()
            .Include(c => c.Empresa)
            .FirstOrDefaultAsync(c => c.Id == consultaId, ct);

        if (consulta is null) return (null, null, "Consulta SPOT no encontrada.");

        var registros = DeserializeRegistros(consulta.DatosJson);
        var bytes = _excelExporter.ExportSpotConsulta(consulta, consulta.Empresa.Ruc, consulta.Empresa.RazonSocial, registros);
        var fileName = $"SPOT_{consulta.TipoSpot}_{consulta.Empresa.Ruc}_{consulta.FechaInicio:yyyyMMdd}_{consulta.FechaFin:yyyyMMdd}.xlsx";
        return (bytes, fileName, null);
    }

    private static List<SpotRegistroDto> DeserializeRegistros(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<SpotRegistroDto>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static SpotConsultaDto ToDto(SpotConsulta c, string? rucOverride = null, string? razonOverride = null) => new(
        c.Id,
        c.EmpresaId,
        rucOverride ?? c.Empresa?.Ruc ?? string.Empty,
        razonOverride ?? c.Empresa?.RazonSocial ?? string.Empty,
        c.TipoSpot.ToString(),
        c.RolContribuyente,
        c.FechaInicio.ToString("yyyy-MM-dd"),
        c.FechaFin.ToString("yyyy-MM-dd"),
        c.Estado.ToString(),
        c.TotalVentanas,
        c.TotalRegistros,
        c.MontoTotal,
        c.MensajeError,
        c.ConsultadoUtc,
        c.CreatedAt);
}
