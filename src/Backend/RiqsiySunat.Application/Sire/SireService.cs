using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Sire;

public interface ISireService
{
    Task<(SirePropuestaDto? Data, string? Error)> PrepararConsultaPropuestaAsync(ConsultarSirePropuestaRequest request, CancellationToken ct = default);
    Task EjecutarConsultaPropuestaAsync(Guid tenantId, Guid propuestaId, string jobId, CancellationToken ct = default);
    Task<IReadOnlyList<SirePropuestaDto>> ListarPropuestasAsync(Guid? empresaId, string? tipoRegistro, string? periodo, CancellationToken ct = default);
    Task<SireComprobantesPageDto?> ObtenerComprobantesPropuestaAsync(
        Guid propuestaId,
        string? search,
        string? tipoCpe,
        string? estadoValidacion,
        decimal? montoMin,
        decimal? montoMax,
        string? fechaDesde,
        string? fechaHasta,
        CancellationToken ct = default);
    Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarPropuestaExcelAsync(Guid propuestaId, CancellationToken ct = default);
    Task<(ListaComprobantesDto? Data, string? Error)> CrearListaComprobantesAsync(CrearListaComprobantesRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ListaComprobantesDto>> ListarListasAsync(Guid? empresaId, CancellationToken ct = default);
    Task<ListaComprobantesDto?> ObtenerListaAsync(Guid listaId, CancellationToken ct = default);
    Task<bool> EliminarListaAsync(Guid listaId, CancellationToken ct = default);
}

public class SireService : ISireService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly ISecretVault _vault;
    private readonly ISireApiClient _sireApi;
    private readonly ISunatProgressPublisher _progress;
    private readonly IExcelReportService _excel;
    private readonly IAuditService _audit;
    private readonly ILogger<SireService> _logger;

    public SireService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        ISecretVault vault,
        ISireApiClient sireApi,
        ISunatProgressPublisher progress,
        IExcelReportService excel,
        IAuditService audit,
        ILogger<SireService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _vault = vault;
        _sireApi = sireApi;
        _progress = progress;
        _excel = excel;
        _audit = audit;
        _logger = logger;
    }

    public async Task<(SirePropuestaDto? Data, string? Error)> PrepararConsultaPropuestaAsync(
        ConsultarSirePropuestaRequest request, CancellationToken ct = default)
    {
        var (allowed, flagErr) = await _featureGuard.EnsureModuleEnabledAsync("sire", ct);
        if (!allowed) return (null, flagErr);

        if (!Enum.TryParse<TipoRegistroSire>(request.TipoRegistro, ignoreCase: true, out var tipoRegistro))
            return (null, "Tipo de registro SIRE inválido. Usa RceCompras o RvieVentas.");

        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == request.EmpresaId, ct);
        if (empresa is null)
            return (null, "Empresa no encontrada.");

        if (!empresa.SireConfigurado || string.IsNullOrWhiteSpace(empresa.SireClientIdEnc) || string.IsNullOrWhiteSpace(empresa.SireClientSecretEnc))
            return (null, "Esta empresa aún no tiene credenciales SIRE configuradas. Obtén o registra las credenciales en Empresas.");

        var propuesta = new SirePropuesta
        {
            EmpresaId = empresa.Id,
            TipoRegistro = tipoRegistro,
            Periodo = request.Periodo.Trim(),
            Estado = EstadoJob.Pendiente
        };

        _db.SirePropuestas.Add(propuesta);
        await _db.SaveChangesAsync(ct);

        return (ToPropuestaDto(propuesta, empresa.Ruc, empresa.RazonSocial), null);
    }

    public async Task EjecutarConsultaPropuestaAsync(Guid tenantId, Guid propuestaId, string jobId, CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var propuesta = await _db.SirePropuestas
            .Include(p => p.Empresa)
            .FirstOrDefaultAsync(p => p.Id == propuestaId, ct);

        if (propuesta is null)
            return;

        var empresa = propuesta.Empresa;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresa.Id, jobId, "sire_propuesta", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            propuesta.Estado = EstadoJob.Procesando;
            propuesta.MensajeError = null;
            await _db.SaveChangesAsync(ct);

            await Emit("en_progreso", 5, $"Iniciando consulta SIRE ({propuesta.Periodo}) para {empresa.RazonSocial}...");

            var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
            var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);
            var sireClientId = _vault.Decrypt(empresa.SireClientIdEnc!);
            var sireClientSecret = _vault.Decrypt(empresa.SireClientSecretEnc!);

            var download = await _sireApi.ConsultarPropuestaAsync(
                tenantId,
                empresa.Ruc,
                usuarioSol,
                claveSol,
                sireClientId,
                sireClientSecret,
                propuesta.TipoRegistro,
                propuesta.Periodo,
                onProgress: (pct, msg) => Emit("en_progreso", pct, msg),
                ct: ct);

            await Emit("en_progreso", 90, $"Guardando {download.Filas.Count} comprobantes en base de datos...");

            // Eliminar comprobantes previos de esta propuesta (en caso de reintento)
            var existingRows = await _db.SireComprobantes.Where(c => c.PropuestaId == propuesta.Id).ToListAsync(ct);
            if (existingRows.Count > 0)
            {
                _db.SireComprobantes.RemoveRange(existingRows);
            }

            var entities = download.Filas.Select(r => new SireComprobante
            {
                TenantId = tenantId,
                PropuestaId = propuesta.Id,
                EmpresaId = empresa.Id,
                CarSunat = r.CarSunat,
                RucEmisor = r.RucEmisor,
                RazonSocialEmisor = r.RazonSocialEmisor,
                TipoCpe = r.TipoCpe,
                Serie = r.Serie,
                Numero = r.Numero,
                FechaEmision = r.FechaEmision,
                FechaVencimiento = r.FechaVencimiento,
                Moneda = r.Moneda,
                TipoCambio = r.TipoCambio,
                BaseImponible = r.BaseImponible,
                Igv = r.Igv,
                ImporteTotal = r.ImporteTotal,
                MetadataJson = r.MetadataJson
            }).ToList();

            if (entities.Count > 0)
            {
                _db.SireComprobantes.AddRange(entities);
            }

            propuesta.NumTicketSunat = download.NumTicketSunat;
            propuesta.NombreArchivoSunat = download.NombreArchivoSunat;
            propuesta.TotalRegistros = entities.Count;
            propuesta.TotalBaseImponible = entities.Sum(x => x.BaseImponible);
            propuesta.TotalIgv = entities.Sum(x => x.Igv);
            propuesta.MontoTotal = entities.Sum(x => x.ImporteTotal);
            propuesta.Estado = EstadoJob.Completado;
            propuesta.ConsultadoUtc = DateTime.UtcNow;
            propuesta.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("SIRE_PROPUESTA_CONSULTED", "SirePropuesta",
                $"RUC {empresa.Ruc} {propuesta.TipoRegistro} {propuesta.Periodo}: {entities.Count} comprobantes",
                tenantId, null, ct);

            await Emit("completado", 100,
                entities.Count > 0
                    ? $"Propuesta {propuesta.Periodo} cargada con {entities.Count:N0} comprobantes."
                    : $"Consulta completada: SUNAT no reporta comprobantes para el periodo {propuesta.Periodo}.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando propuesta SIRE PropuestaId={PropuestaId} TenantId={TenantId}", propuestaId, tenantId);

            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No se pudo consultar la propuesta SIRE en SUNAT. Inténtalo nuevamente.";

            propuesta.Estado = EstadoJob.Fallido;
            propuesta.MensajeError = friendly.Length > 490 ? friendly[..490] : friendly;
            propuesta.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("error", 100, friendly);
        }
    }

    public async Task<IReadOnlyList<SirePropuestaDto>> ListarPropuestasAsync(
        Guid? empresaId, string? tipoRegistro, string? periodo, CancellationToken ct = default)
    {
        var query = _db.SirePropuestas
            .AsNoTracking()
            .Include(p => p.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(p => p.EmpresaId == empresaId.Value);

        if (!string.IsNullOrWhiteSpace(tipoRegistro) &&
            Enum.TryParse<TipoRegistroSire>(tipoRegistro, ignoreCase: true, out var tipo))
            query = query.Where(p => p.TipoRegistro == tipo);

        if (!string.IsNullOrWhiteSpace(periodo))
            query = query.Where(p => p.Periodo == periodo.Trim());

        return await query
            .OrderByDescending(p => p.CreatedAt)
            .Take(50)
            .Select(p => new SirePropuestaDto(
                p.Id,
                p.EmpresaId,
                p.Empresa.Ruc,
                p.Empresa.RazonSocial,
                p.TipoRegistro.ToString(),
                p.Periodo,
                p.NumTicketSunat,
                p.TotalRegistros,
                p.TotalBaseImponible,
                p.TotalIgv,
                p.MontoTotal,
                p.Estado.ToString(),
                p.MensajeError,
                p.ConsultadoUtc,
                p.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<SireComprobantesPageDto?> ObtenerComprobantesPropuestaAsync(
        Guid propuestaId,
        string? search,
        string? tipoCpe,
        string? estadoValidacion,
        decimal? montoMin,
        decimal? montoMax,
        string? fechaDesde,
        string? fechaHasta,
        CancellationToken ct = default)
    {
        var propuesta = await _db.SirePropuestas
            .AsNoTracking()
            .Include(p => p.Empresa)
            .FirstOrDefaultAsync(p => p.Id == propuestaId, ct);

        if (propuesta is null)
            return null;

        var query = _db.SireComprobantes
            .AsNoTracking()
            .Where(c => c.PropuestaId == propuestaId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.RucEmisor.ToLower().Contains(term) ||
                c.RazonSocialEmisor.ToLower().Contains(term) ||
                c.Serie.ToLower().Contains(term) ||
                c.Numero.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(tipoCpe))
            query = query.Where(c => c.TipoCpe == tipoCpe.Trim());

        if (!string.IsNullOrWhiteSpace(estadoValidacion))
        {
            if (estadoValidacion.Equals("pendiente", StringComparison.OrdinalIgnoreCase))
                query = query.Where(c => c.EstadoValidacionSunat == null);
            else
                query = query.Where(c => c.EstadoValidacionSunat != null && c.EstadoValidacionSunat.ToLower().Contains(estadoValidacion.Trim().ToLower()));
        }

        if (montoMin.HasValue)
            query = query.Where(c => c.ImporteTotal >= montoMin.Value);

        if (montoMax.HasValue)
            query = query.Where(c => c.ImporteTotal <= montoMax.Value);

        if (!string.IsNullOrWhiteSpace(fechaDesde) &&
            DateOnly.TryParseExact(fechaDesde.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dDesde))
            query = query.Where(c => c.FechaEmision >= dDesde);

        if (!string.IsNullOrWhiteSpace(fechaHasta) &&
            DateOnly.TryParseExact(fechaHasta.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dHasta))
            query = query.Where(c => c.FechaEmision <= dHasta);

        var items = await query
            .OrderByDescending(c => c.FechaEmision)
            .ThenBy(c => c.Serie)
            .ThenBy(c => c.Numero)
            .ToListAsync(ct);

        var dtos = items.Select(c => new SireComprobanteDto(
            c.Id,
            c.PropuestaId,
            c.CarSunat,
            c.RucEmisor,
            c.RazonSocialEmisor,
            c.TipoCpe,
            c.Serie,
            c.Numero,
            c.FechaEmision?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            c.Moneda,
            c.TipoCambio,
            c.BaseImponible,
            c.Igv,
            c.ImporteTotal,
            c.EstadoValidacionSunat,
            c.EstadoContribuyente,
            c.CondicionDomicilio,
            c.ValidadoUtc)).ToList();

        return new SireComprobantesPageDto(
            Propuesta: ToPropuestaDto(propuesta, propuesta.Empresa.Ruc, propuesta.Empresa.RazonSocial),
            TotalFiltrados: dtos.Count,
            SumaBaseFiltrada: items.Sum(x => x.BaseImponible),
            SumaIgvFiltrado: items.Sum(x => x.Igv),
            SumaTotalFiltrado: items.Sum(x => x.ImporteTotal),
            Items: dtos);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarPropuestaExcelAsync(
        Guid propuestaId, CancellationToken ct = default)
    {
        var propuesta = await _db.SirePropuestas
            .AsNoTracking()
            .Include(p => p.Empresa)
            .FirstOrDefaultAsync(p => p.Id == propuestaId, ct);

        if (propuesta is null)
            return (null, null, "Propuesta SIRE no encontrada.");

        var comprobantes = await _db.SireComprobantes
            .AsNoTracking()
            .Where(c => c.PropuestaId == propuestaId)
            .OrderBy(c => c.FechaEmision)
            .ThenBy(c => c.Serie)
            .ThenBy(c => c.Numero)
            .ToListAsync(ct);

        var bytes = _excel.ExportSirePropuesta(propuesta, comprobantes);
        var tipoSlug = propuesta.TipoRegistro == TipoRegistroSire.RceCompras ? "RCE" : "RVIE";
        var fileName = $"SIRE_{tipoSlug}_{propuesta.Empresa.Ruc}_{propuesta.Periodo}.xlsx";
        return (bytes, fileName, null);
    }

    public async Task<(ListaComprobantesDto? Data, string? Error)> CrearListaComprobantesAsync(
        CrearListaComprobantesRequest request, CancellationToken ct = default)
    {
        var empresaExists = await _db.Empresas.AnyAsync(e => e.Id == request.EmpresaId, ct);
        if (!empresaExists)
            return (null, "Empresa no encontrada.");

        List<ComprobanteListaItemDto> items;

        if (request.PropuestaId.HasValue)
        {
            var q = _db.SireComprobantes
                .AsNoTracking()
                .Where(c => c.PropuestaId == request.PropuestaId.Value && c.EmpresaId == request.EmpresaId);

            if (request.ComprobanteIds is { Count: > 0 })
            {
                var ids = request.ComprobanteIds.ToHashSet();
                q = q.Where(c => ids.Contains(c.Id));
            }

            var dbItems = await q.OrderBy(c => c.FechaEmision).ToListAsync(ct);
            items = dbItems.Select(c => new ComprobanteListaItemDto(
                c.RucEmisor,
                c.RazonSocialEmisor,
                c.TipoCpe,
                c.Serie,
                c.Numero,
                c.FechaEmision?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "",
                c.ImporteTotal,
                c.Moneda)).ToList();
        }
        else if (request.Items is { Count: > 0 })
        {
            items = request.Items.ToList();
        }
        else
        {
            return (null, "Debes incluir al menos un comprobante para guardar la lista.");
        }

        if (items.Count == 0)
            return (null, "No se encontraron comprobantes para guardar en la lista.");

        var lista = new ListaComprobantes
        {
            EmpresaId = request.EmpresaId,
            Nombre = request.Nombre.Trim(),
            Origen = string.IsNullOrWhiteSpace(request.Origen) ? "SIRE" : request.Origen.Trim(),
            Periodo = request.Periodo?.Trim(),
            TotalItems = items.Count,
            ItemsJson = JsonSerializer.Serialize(items)
        };

        _db.ListasComprobantes.Add(lista);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("SIRE_LISTA_SAVED", "ListaComprobantes",
            $"Lista '{lista.Nombre}' guardada con {lista.TotalItems} comprobantes", _tenantContext.TenantId, _tenantContext.UserId, ct);

        return (new ListaComprobantesDto(lista.Id, lista.EmpresaId, lista.Nombre, lista.Origen, lista.Periodo, lista.TotalItems, lista.CreatedAt, items), null);
    }

    public async Task<IReadOnlyList<ListaComprobantesDto>> ListarListasAsync(Guid? empresaId, CancellationToken ct = default)
    {
        var query = _db.ListasComprobantes.AsNoTracking();
        if (empresaId.HasValue)
            query = query.Where(l => l.EmpresaId == empresaId.Value);

        return await query
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => new ListaComprobantesDto(l.Id, l.EmpresaId, l.Nombre, l.Origen, l.Periodo, l.TotalItems, l.CreatedAt, null))
            .ToListAsync(ct);
    }

    public async Task<ListaComprobantesDto?> ObtenerListaAsync(Guid listaId, CancellationToken ct = default)
    {
        var lista = await _db.ListasComprobantes.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listaId, ct);
        if (lista is null) return null;

        var items = JsonSerializer.Deserialize<List<ComprobanteListaItemDto>>(lista.ItemsJson) ?? [];
        return new ListaComprobantesDto(lista.Id, lista.EmpresaId, lista.Nombre, lista.Origen, lista.Periodo, lista.TotalItems, lista.CreatedAt, items);
    }

    public async Task<bool> EliminarListaAsync(Guid listaId, CancellationToken ct = default)
    {
        var lista = await _db.ListasComprobantes.FirstOrDefaultAsync(l => l.Id == listaId, ct);
        if (lista is null) return false;

        _db.ListasComprobantes.Remove(lista);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static SirePropuestaDto ToPropuestaDto(SirePropuesta p, string ruc, string razonSocial) => new(
        p.Id,
        p.EmpresaId,
        ruc,
        razonSocial,
        p.TipoRegistro.ToString(),
        p.Periodo,
        p.NumTicketSunat,
        p.TotalRegistros,
        p.TotalBaseImponible,
        p.TotalIgv,
        p.MontoTotal,
        p.Estado.ToString(),
        p.MensajeError,
        p.ConsultadoUtc,
        p.CreatedAt);
}
