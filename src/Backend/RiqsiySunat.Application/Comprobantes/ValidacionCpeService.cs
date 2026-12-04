using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Comprobantes;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Comprobantes;

public interface IValidacionCpeService
{
    Task<(ValidacionLoteDto? Data, string? Error)> PrepararValidacionAsync(ValidarComprobantesRequest request, CancellationToken ct = default);
    Task<(ValidacionLoteDto? Data, string? Error)> PrepararValidacionDesdeExcelAsync(Guid empresaId, string? nombreLote, Stream excelStream, CancellationToken ct = default);
    Task EjecutarValidacionLoteAsync(Guid tenantId, Guid loteId, string jobId, CancellationToken ct = default);
    Task<IReadOnlyList<ValidacionLoteDto>> ListarLotesAsync(Guid? empresaId, CancellationToken ct = default);
    Task<ValidacionLoteDetailDto?> ObtenerLoteDetalleAsync(Guid loteId, CancellationToken ct = default);
    Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarLoteExcelAsync(Guid loteId, CancellationToken ct = default);
    byte[] GenerarPlantillaExcel();
}

public class ValidacionCpeService : IValidacionCpeService
{
    private const int MaxBatchSize = 500;
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly ISecretVault _vault;
    private readonly IValidacionCpeApiClient _cpeApi;
    private readonly ISunatProgressPublisher _progress;
    private readonly IExcelReportService _excel;
    private readonly IAuditService _audit;
    private readonly ILogger<ValidacionCpeService> _logger;

    public ValidacionCpeService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        ISecretVault vault,
        IValidacionCpeApiClient cpeApi,
        ISunatProgressPublisher progress,
        IExcelReportService excel,
        IAuditService audit,
        ILogger<ValidacionCpeService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _vault = vault;
        _cpeApi = cpeApi;
        _progress = progress;
        _excel = excel;
        _audit = audit;
        _logger = logger;
    }

    public async Task<(ValidacionLoteDto? Data, string? Error)> PrepararValidacionAsync(
        ValidarComprobantesRequest request, CancellationToken ct = default)
    {
        var (allowed, flagErr) = await _featureGuard.EnsureModuleEnabledAsync("comprobantes", ct);
        if (!allowed) return (null, flagErr);

        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == request.EmpresaId, ct);
        if (empresa is null)
            return (null, "Empresa no encontrada.");

        if (!empresa.CpeConfigurado || string.IsNullOrWhiteSpace(empresa.CpeClientIdEnc) || string.IsNullOrWhiteSpace(empresa.CpeClientSecretEnc))
            return (null, "Esta empresa no tiene credenciales de Validación CPE configuradas. Obtén o registra las credenciales en Empresas.");

        List<ValidarCpeItemInput> items;
        string origen;
        Guid? origenId = null;
        string defaultName;

        if (request.PropuestaId.HasValue)
        {
            var propuesta = await _db.SirePropuestas
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PropuestaId.Value && p.EmpresaId == empresa.Id, ct);

            if (propuesta is null)
                return (null, "Propuesta SIRE no encontrada para esta empresa.");

            var cpes = await _db.SireComprobantes
                .AsNoTracking()
                .Where(c => c.PropuestaId == propuesta.Id)
                .OrderBy(c => c.FechaEmision)
                .Take(MaxBatchSize)
                .ToListAsync(ct);

            items = cpes.Select(c => new ValidarCpeItemInput(
                RucEmisor: propuesta.TipoRegistro == TipoRegistroSire.RvieVentas ? empresa.Ruc : c.RucEmisor,
                TipoCpe: c.TipoCpe,
                Serie: c.Serie,
                Numero: c.Numero,
                FechaEmision: c.FechaEmision?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "",
                Monto: c.ImporteTotal,
                RazonSocialEmisor: c.RazonSocialEmisor,
                SireComprobanteId: c.Id)).ToList();

            origen = "SirePropuesta";
            origenId = propuesta.Id;
            defaultName = $"SIRE {propuesta.Periodo} ({propuesta.TipoRegistro})";
        }
        else if (request.ListaId.HasValue)
        {
            var lista = await _db.ListasComprobantes
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == request.ListaId.Value && l.EmpresaId == empresa.Id, ct);

            if (lista is null)
                return (null, "Lista de comprobantes no encontrada.");

            var listItems = JsonSerializer.Deserialize<List<ComprobanteListaItemDto>>(lista.ItemsJson) ?? [];
            items = listItems.Take(MaxBatchSize).Select(i => new ValidarCpeItemInput(
                i.RucEmisor,
                i.TipoCpe,
                i.Serie,
                i.Numero,
                i.FechaEmision,
                i.ImporteTotal,
                i.RazonSocialEmisor)).ToList();

            origen = "Lista";
            origenId = lista.Id;
            defaultName = $"Lista: {lista.Nombre}";
        }
        else if (request.Items is { Count: > 0 })
        {
            items = request.Items.Take(MaxBatchSize).ToList();
            origen = items.Count == 1 ? "Individual" : "Manual";
            defaultName = items.Count == 1
                ? $"CPE {items[0].Serie}-{items[0].Numero}"
                : $"Lote manual ({items.Count} comprobantes)";
        }
        else
        {
            return (null, "Debes indicar al menos un comprobante, propuesta SIRE o lista guardada para validar.");
        }

        if (items.Count == 0)
            return (null, "No hay comprobantes válidos en el origen seleccionado.");

        if (_tenantContext.TenantId.HasValue)
        {
            var tenantInfo = await _db.Tenants
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.Id == _tenantContext.TenantId.Value)
                .Select(t => new { t.PlanCodigo, t.MaxComprobantesPorLote })
                .FirstOrDefaultAsync(ct);

            var maxValidacionLote = tenantInfo is not null && tenantInfo.MaxComprobantesPorLote > 0
                ? Math.Max(tenantInfo.MaxComprobantesPorLote, 50)
                : MaxBatchSize;

            if (tenantInfo is not null && items.Count > maxValidacionLote)
            {
                return (null, $"Tu plan actual ({tenantInfo.PlanCodigo}) permite hasta {maxValidacionLote} comprobantes por lote de validación (seleccionaste {items.Count}). Divide el lote o mejora tu plan en Mi Plan.");
            }
        }

        return await CreatePendingLoteAsync(empresa, request.NombreLote ?? defaultName, origen, origenId, items, ct);
    }

    public async Task<(ValidacionLoteDto? Data, string? Error)> PrepararValidacionDesdeExcelAsync(
        Guid empresaId, string? nombreLote, Stream excelStream, CancellationToken ct = default)
    {
        var (allowed, flagErr) = await _featureGuard.EnsureModuleEnabledAsync("comprobantes", ct);
        if (!allowed) return (null, flagErr);

        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, ct);
        if (empresa is null)
            return (null, "Empresa no encontrada.");

        if (!empresa.CpeConfigurado || string.IsNullOrWhiteSpace(empresa.CpeClientIdEnc) || string.IsNullOrWhiteSpace(empresa.CpeClientSecretEnc))
            return (null, "Esta empresa no tiene credenciales de Validación CPE configuradas.");

        IReadOnlyList<ValidarCpeItemInput> items;
        try
        {
            items = _excel.ParseValidacionExcel(excelStream);
        }
        catch (Exception ex)
        {
            return (null, ex is InvalidOperationException ? ex.Message : "No se pudo leer el archivo Excel. Usa la plantilla oficial (.xlsx).");
        }

        if (items.Count == 0)
            return (null, "El archivo Excel no contiene comprobantes válidos.");

        var bounded = items.Take(MaxBatchSize).ToList();
        var name = string.IsNullOrWhiteSpace(nombreLote)
            ? $"Excel ({bounded.Count} comprobantes)"
            : nombreLote.Trim();

        return await CreatePendingLoteAsync(empresa, name, "Excel", null, bounded, ct);
    }

    private async Task<(ValidacionLoteDto? Data, string? Error)> CreatePendingLoteAsync(
        Empresa empresa,
        string nombre,
        string origen,
        Guid? origenId,
        List<ValidarCpeItemInput> items,
        CancellationToken ct)
    {
        // Guardamos el detalle inicial pendiente dentro de ResultadosJson para no inflar argumentos de Hangfire
        var pendingRows = items.Select(i => new ValidacionCpeResultadoItemDto(
            i.RucEmisor.Trim(),
            i.RazonSocialEmisor,
            i.TipoCpe.Trim().PadLeft(2, '0'),
            i.Serie.Trim().ToUpperInvariant(),
            i.Numero.Trim(),
            i.FechaEmision.Trim(),
            i.Monto,
            ExitoConsulta: false,
            EstadoCpCodigo: "PEND",
            EstadoCpDescripcion: "Pendiente",
            EstadoRucCodigo: null,
            EstadoRucDescripcion: null,
            CondicionDomicilioCodigo: null,
            CondicionDomicilioDescripcion: null,
            Observaciones: null,
            SireComprobanteId: i.SireComprobanteId)).ToList();

        var lote = new ValidacionLote
        {
            EmpresaId = empresa.Id,
            Nombre = nombre.Length > 150 ? nombre[..150] : nombre,
            Origen = origen,
            OrigenId = origenId,
            TotalItems = pendingRows.Count,
            Estado = EstadoJob.Pendiente,
            ResultadosJson = JsonSerializer.Serialize(pendingRows)
        };

        _db.ValidacionLotes.Add(lote);
        await _db.SaveChangesAsync(ct);

        return (ToLoteDto(lote, empresa.Ruc, empresa.RazonSocial), null);
    }

    public async Task EjecutarValidacionLoteAsync(Guid tenantId, Guid loteId, string jobId, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var lote = await _db.ValidacionLotes
            .Include(l => l.Empresa)
            .FirstOrDefaultAsync(l => l.Id == loteId, ct);

        if (lote is null)
            return;

        var empresa = lote.Empresa;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresa.Id, jobId, "validar_cpe", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            lote.Estado = EstadoJob.Procesando;
            lote.MensajeError = null;
            await _db.SaveChangesAsync(ct);

            var pendingRows = JsonSerializer.Deserialize<List<ValidacionCpeResultadoItemDto>>(lote.ResultadosJson) ?? [];
            var inputs = pendingRows.Select(r => new ValidarCpeItemInput(
                r.RucEmisor,
                r.TipoCpe,
                r.Serie,
                r.Numero,
                r.FechaEmision,
                r.Monto,
                r.RazonSocialEmisor,
                r.SireComprobanteId)).ToList();

            await Emit("en_progreso", 5, $"Iniciando validación masiva de {inputs.Count} comprobantes...");

            var cpeClientId = _vault.Decrypt(empresa.CpeClientIdEnc!);
            var cpeClientSecret = _vault.Decrypt(empresa.CpeClientSecretEnc!);

            var resultados = await _cpeApi.ValidarLoteAsync(
                tenantId,
                empresa.Ruc,
                cpeClientId,
                cpeClientSecret,
                inputs,
                onProgress: (pct, msg) => Emit("en_progreso", pct, msg),
                ct: ct);

            // Sincronizar estado de validación con SireComprobantes si provino de una propuesta SIRE
            var sireIds = resultados
                .Where(r => r.SireComprobanteId.HasValue && r.ExitoConsulta)
                .Select(r => r.SireComprobanteId!.Value)
                .Distinct()
                .ToList();

            if (sireIds.Count > 0)
            {
                var sireRows = await _db.SireComprobantes
                    .Where(c => sireIds.Contains(c.Id))
                    .ToListAsync(ct);

                var resMap = resultados
                    .Where(r => r.SireComprobanteId.HasValue)
                    .ToDictionary(r => r.SireComprobanteId!.Value);

                foreach (var sc in sireRows)
                {
                    if (resMap.TryGetValue(sc.Id, out var r) && r.ExitoConsulta)
                    {
                        sc.EstadoValidacionSunat = r.EstadoCpDescripcion;
                        sc.EstadoContribuyente = r.EstadoRucDescripcion;
                        sc.CondicionDomicilio = r.CondicionDomicilioDescripcion;
                        sc.ValidadoUtc = DateTime.UtcNow;
                    }
                }
            }

            lote.Procesados = resultados.Count;
            lote.Validos = resultados.Count(r => r.ExitoConsulta && r.EstadoCpCodigo is "1" or "3");
            lote.NoValidos = resultados.Count(r => r.ExitoConsulta && r.EstadoCpCodigo is not ("1" or "3"));
            lote.ConError = resultados.Count(r => !r.ExitoConsulta);
            lote.ResultadosJson = JsonSerializer.Serialize(resultados);
            lote.Estado = EstadoJob.Completado;
            lote.CompletadoUtc = DateTime.UtcNow;
            lote.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("CPE_VALIDACION_COMPLETED", "ValidacionLote",
                $"Lote '{lote.Nombre}': {lote.Validos} válidos, {lote.NoValidos} no válidos, {lote.ConError} errores",
                tenantId, null, ct);

            await Emit("completado", 100,
                $"Validación completada: {lote.Validos} aceptados, {lote.NoValidos} observados/anulados" +
                (lote.ConError > 0 ? $", {lote.ConError} con error." : "."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ejecutando validación CPE LoteId={LoteId} TenantId={TenantId}", loteId, tenantId);

            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No se pudo completar la validación de comprobantes en SUNAT. Inténtalo nuevamente.";

            lote.Estado = EstadoJob.Fallido;
            lote.MensajeError = friendly.Length > 490 ? friendly[..490] : friendly;
            lote.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("error", 100, friendly);
        }
    }

    public async Task<IReadOnlyList<ValidacionLoteDto>> ListarLotesAsync(Guid? empresaId, CancellationToken ct = default)
    {
        var query = _db.ValidacionLotes
            .AsNoTracking()
            .Include(l => l.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(l => l.EmpresaId == empresaId.Value);

        return await query
            .OrderByDescending(l => l.CreatedAt)
            .Take(40)
            .Select(l => new ValidacionLoteDto(
                l.Id,
                l.EmpresaId,
                l.Empresa.Ruc,
                l.Empresa.RazonSocial,
                l.Nombre,
                l.Origen,
                l.OrigenId,
                l.TotalItems,
                l.Procesados,
                l.Validos,
                l.NoValidos,
                l.ConError,
                l.Estado.ToString(),
                l.MensajeError,
                l.CompletadoUtc,
                l.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<ValidacionLoteDetailDto?> ObtenerLoteDetalleAsync(Guid loteId, CancellationToken ct = default)
    {
        var lote = await _db.ValidacionLotes
            .AsNoTracking()
            .Include(l => l.Empresa)
            .FirstOrDefaultAsync(l => l.Id == loteId, ct);

        if (lote is null) return null;

        var resultados = JsonSerializer.Deserialize<List<ValidacionCpeResultadoItemDto>>(lote.ResultadosJson) ?? [];
        return new ValidacionLoteDetailDto(ToLoteDto(lote, lote.Empresa.Ruc, lote.Empresa.RazonSocial), resultados);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarLoteExcelAsync(Guid loteId, CancellationToken ct = default)
    {
        var lote = await _db.ValidacionLotes
            .AsNoTracking()
            .Include(l => l.Empresa)
            .FirstOrDefaultAsync(l => l.Id == loteId, ct);

        if (lote is null)
            return (null, null, "Lote de validación no encontrado.");

        var resultados = JsonSerializer.Deserialize<List<ValidacionCpeResultadoItemDto>>(lote.ResultadosJson) ?? [];
        var bytes = _excel.ExportValidacionLote(lote, resultados);
        var fileName = $"Validacion_CPE_{lote.Empresa.Ruc}_{lote.CreatedAt:yyyyMMdd_HHmm}.xlsx";
        return (bytes, fileName, null);
    }

    public byte[] GenerarPlantillaExcel() => _excel.GenerateValidacionTemplate();

    private static ValidacionLoteDto ToLoteDto(ValidacionLote l, string ruc, string razonSocial) => new(
        l.Id,
        l.EmpresaId,
        ruc,
        razonSocial,
        l.Nombre,
        l.Origen,
        l.OrigenId,
        l.TotalItems,
        l.Procesados,
        l.Validos,
        l.NoValidos,
        l.ConError,
        l.Estado.ToString(),
        l.MensajeError,
        l.CompletadoUtc,
        l.CreatedAt);
}
