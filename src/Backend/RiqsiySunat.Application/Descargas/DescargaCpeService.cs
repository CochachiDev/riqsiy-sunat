using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Descargas;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Descargas;

public interface IDescargaCpeService
{
    Task<(ProcesoJobDto? Data, string? Error)> PrepararDescargaMasivaAsync(SolicitarDescargaMasivaRequest request, CancellationToken ct = default);
    Task EjecutarDescargaMasivaAsync(Guid tenantId, Guid jobId, string correlationId, bool incluirXml, bool incluirCdr, bool incluirPdf, CancellationToken ct = default);
    Task<IReadOnlyList<ProcesoJobDto>> ListarJobsAsync(Guid? empresaId, CancellationToken ct = default);
    Task<ProcesoJobDetailDto?> ObtenerJobDetalleAsync(Guid jobId, CancellationToken ct = default);
    Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarJobZipAsync(Guid jobId, CancellationToken ct = default);
    Task<IReadOnlyList<CpeArchivoDto>> ListarArchivosAsync(Guid? empresaId, string? search, CancellationToken ct = default);
    Task<(byte[]? Bytes, string? ContentType, string? FileName, string? Error)> DescargarArchivoIndividualAsync(Guid cpeArchivoId, string tipo, CancellationToken ct = default);
    Task<UblParsedDocument?> ObtenerDetalleArchivoAsync(Guid cpeArchivoId, CancellationToken ct = default);
}

public class DescargaCpeService : IDescargaCpeService
{
    private const int MaxBatchSize = 200;
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ITenantFeatureGuard _featureGuard;
    private readonly ISecretVault _vault;
    private readonly IApiCpeDownloader _downloader;
    private readonly IFileStorage _storage;
    private readonly IUblXmlToPdfConverter _xmlToPdf;
    private readonly ICreditLedgerService _credits;
    private readonly ISunatProgressPublisher _progress;
    private readonly IAuditService _audit;
    private readonly ILogger<DescargaCpeService> _logger;

    public DescargaCpeService(
        IAppDbContext db,
        ITenantContext tenantContext,
        ITenantFeatureGuard featureGuard,
        ISecretVault vault,
        IApiCpeDownloader downloader,
        IFileStorage storage,
        IUblXmlToPdfConverter xmlToPdf,
        ICreditLedgerService credits,
        ISunatProgressPublisher progress,
        IAuditService audit,
        ILogger<DescargaCpeService> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _featureGuard = featureGuard;
        _vault = vault;
        _downloader = downloader;
        _storage = storage;
        _xmlToPdf = xmlToPdf;
        _credits = credits;
        _progress = progress;
        _audit = audit;
        _logger = logger;
    }

    public async Task<(ProcesoJobDto? Data, string? Error)> PrepararDescargaMasivaAsync(
        SolicitarDescargaMasivaRequest request, CancellationToken ct = default)
    {
        var (allowed, flagErr) = await _featureGuard.EnsureModuleEnabledAsync("comprobantes", ct);
        if (!allowed) return (null, flagErr);

        if (!_tenantContext.TenantId.HasValue)
            return (null, "Sesión no válida.");

        if (!request.IncluirXml && !request.IncluirCdr && !request.IncluirPdf)
            return (null, "Selecciona al menos un formato de descarga (XML, CDR o PDF).");

        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == request.EmpresaId, ct);
        if (empresa is null)
            return (null, "Empresa no encontrada.");

        List<DescargaCpeItemInput> items;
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

            var rol = propuesta.TipoRegistro == TipoRegistroSire.RvieVentas ? "1" : "2";
            var cpes = await _db.SireComprobantes
                .AsNoTracking()
                .Where(c => c.PropuestaId == propuesta.Id)
                .OrderBy(c => c.FechaEmision)
                .Take(MaxBatchSize)
                .ToListAsync(ct);

            items = cpes.Select(c => new DescargaCpeItemInput(
                RucEmisor: propuesta.TipoRegistro == TipoRegistroSire.RvieVentas ? empresa.Ruc : c.RucEmisor,
                TipoCpe: c.TipoCpe,
                Serie: c.Serie,
                Numero: c.Numero,
                Rol: rol,
                RazonSocialEmisor: c.RazonSocialEmisor)).ToList();

            origen = "SirePropuesta";
            origenId = propuesta.Id;
            defaultName = $"Descarga SIRE {propuesta.Periodo} ({(rol == "2" ? "Compras" : "Ventas")})";
        }
        else if (request.ListaId.HasValue)
        {
            var lista = await _db.ListasComprobantes
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == request.ListaId.Value && l.EmpresaId == empresa.Id, ct);

            if (lista is null)
                return (null, "Lista guardada no encontrada.");

            var listItems = JsonSerializer.Deserialize<List<ComprobanteListaItemDto>>(lista.ItemsJson) ?? [];
            var rol = string.IsNullOrWhiteSpace(request.Rol) ? "2" : request.Rol.Trim();
            items = listItems.Take(MaxBatchSize).Select(i => new DescargaCpeItemInput(
                i.RucEmisor,
                i.TipoCpe,
                i.Serie,
                i.Numero,
                rol,
                i.RazonSocialEmisor)).ToList();

            origen = "Lista";
            origenId = lista.Id;
            defaultName = $"Descarga Lista: {lista.Nombre}";
        }
        else if (request.Items is { Count: > 0 })
        {
            items = request.Items.Take(MaxBatchSize).ToList();
            origen = items.Count == 1 ? "Individual" : "Manual";
            defaultName = items.Count == 1
                ? $"CPE {items[0].Serie}-{items[0].Numero}"
                : $"Descarga manual ({items.Count} CPE)";
        }
        else
        {
            return (null, "Selecciona una propuesta SIRE, lista guardada o comprobante individual para descargar.");
        }

        if (items.Count == 0)
            return (null, "No se encontraron comprobantes en el origen seleccionado.");

        var tenantInfo = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(t => t.Id == _tenantContext.TenantId.Value)
            .Select(t => new { t.PlanCodigo, t.MaxComprobantesPorLote })
            .FirstOrDefaultAsync(ct);

        if (tenantInfo is not null && tenantInfo.MaxComprobantesPorLote > 0 && items.Count > tenantInfo.MaxComprobantesPorLote)
        {
            return (null, $"Tu plan actual ({tenantInfo.PlanCodigo}) permite hasta {tenantInfo.MaxComprobantesPorLote} comprobantes por lote de descarga (seleccionaste {items.Count}). Divide el lote o mejora tu plan en Mi Plan.");
        }

        // Verificar saldo mínimo (al menos 1 crédito si puede haber descargas nuevas desde SUNAT)
        var (hasEnough, saldoActual) = await _credits.CheckCreditsAsync(_tenantContext.TenantId.Value, 1, ct);
        if (!hasEnough)
            return (null, $"No tienes créditos suficientes para iniciar la descarga (saldo actual: {saldoActual}).");

        var pendingStatuses = items.Select(i =>
        {
            var numNorm = NormalizeNumero(i.Numero);
            var tipoNorm = i.TipoCpe.Trim().PadLeft(2, '0');
            var rolNorm = string.IsNullOrWhiteSpace(i.Rol) ? "2" : i.Rol.Trim();
            var cpeKey = $"{i.RucEmisor.Trim()}-{tipoNorm}-{i.Serie.Trim().ToUpperInvariant()}-{numNorm}-{rolNorm}";
            return new DescargaCpeItemStatusDto(
                cpeKey,
                i.RucEmisor.Trim(),
                i.RazonSocialEmisor,
                tipoNorm,
                i.Serie.Trim().ToUpperInvariant(),
                numNorm,
                rolNorm,
                Exito: false,
                DesdeCache: false,
                TieneXml: false,
                TieneCdr: false,
                TienePdf: false,
                MensajeError: null);
        }).ToList();

        var job = new ProcesoJob
        {
            EmpresaId = empresa.Id,
            TipoJob = "DescargaMasivaCpe",
            Nombre = (string.IsNullOrWhiteSpace(request.NombreJob) ? defaultName : request.NombreJob.Trim()),
            Origen = origen,
            OrigenId = origenId,
            Estado = EstadoJob.Pendiente,
            TotalItems = pendingStatuses.Count,
            DetalleJson = JsonSerializer.Serialize(pendingStatuses)
        };

        if (job.Nombre.Length > 150) job.Nombre = job.Nombre[..150];

        _db.ProcesoJobs.Add(job);
        await _db.SaveChangesAsync(ct);

        return (ToJobDto(job, empresa.Ruc, empresa.RazonSocial), null);
    }

    public async Task EjecutarDescargaMasivaAsync(
        Guid tenantId,
        Guid jobId,
        string correlationId,
        bool incluirXml,
        bool incluirCdr,
        bool incluirPdf,
        CancellationToken ct = default)
    {
        _tenantContext.SetContext(tenantId);

        var job = await _db.ProcesoJobs
            .Include(j => j.Empresa)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);

        if (job is null) return;
        var empresa = job.Empresa;

        async Task Emit(string estado, int pct, string msg) =>
            await _progress.PublishAsync(new SunatJobProgressEvent(
                tenantId, empresa.Id, correlationId, "descarga_masiva_cpe", estado, pct, msg, DateTime.UtcNow), ct);

        try
        {
            job.Estado = EstadoJob.Procesando;
            job.MensajeError = null;
            await _db.SaveChangesAsync(ct);

            var pendingItems = JsonSerializer.Deserialize<List<DescargaCpeItemStatusDto>>(job.DetalleJson) ?? [];
            await Emit("en_progreso", 5, $"Preparando descarga masiva de {pendingItems.Count} comprobantes...");

            var usuarioSol = _vault.Decrypt(empresa.UsuarioSolEnc);
            var claveSol = _vault.Decrypt(empresa.ClaveSolEnc);

            var existingKeys = pendingItems.Select(x => x.CpeKey).Distinct().ToList();
            var cachedMap = (await _db.CpeArchivos
                .Where(a => a.EmpresaId == empresa.Id && existingKeys.Contains(a.CpeKey))
                .ToListAsync(ct))
                .ToDictionary(a => a.CpeKey, StringComparer.OrdinalIgnoreCase);

            var finalStatuses = new List<DescargaCpeItemStatusDto>(pendingItems.Count);
            var zipEntries = new List<(string EntryName, byte[] Content)>();

            const int maxConsecutiveSunatOutages = 2;
            var newSunatDownloads = 0;
            var cacheHits = 0;
            var consecutiveSunatOutages = 0;
            var abortedBySunatOutage = false;

            for (var i = 0; i < pendingItems.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var item = pendingItems[i];
                var pct = Math.Min(88, 8 + (int)Math.Round((i + 1) * 80.0 / Math.Max(1, pendingItems.Count)));

                byte[]? xmlBytes = null;
                byte[]? cdrBytes = null;
                byte[]? pdfBytes = null;
                var fromCache = false;
                string? errMsg = null;
                var serviceUnavailable = false;

                cachedMap.TryGetValue(item.CpeKey, out var cached);

                // 1) Revisar caché local antes de ir a SUNAT
                if (cached is not null)
                {
                    if (incluirXml && !string.IsNullOrWhiteSpace(cached.XmlStorageKey))
                        xmlBytes = await _storage.ReadAsync(cached.XmlStorageKey, ct);
                    if (incluirCdr && !string.IsNullOrWhiteSpace(cached.CdrStorageKey))
                        cdrBytes = await _storage.ReadAsync(cached.CdrStorageKey, ct);
                    if (incluirPdf && !string.IsNullOrWhiteSpace(cached.PdfStorageKey))
                        pdfBytes = await _storage.ReadAsync(cached.PdfStorageKey, ct);

                    var satisfiedXml = !incluirXml || xmlBytes is { Length: > 0 };
                    var satisfiedCdr = !incluirCdr || cdrBytes is { Length: > 0 };
                    var satisfiedPdf = !incluirPdf || pdfBytes is { Length: > 0 };

                    if (satisfiedXml && satisfiedCdr && satisfiedPdf)
                    {
                        fromCache = true;
                        cacheHits++;
                    }
                }

                // 2) Si faltan archivos en caché, descargar desde api-cpe.sunat.gob.pe
                if (!fromCache)
                {
                    await Emit("en_progreso", pct, $"Descargando {item.Serie}-{item.Numero} desde SUNAT ({i + 1} de {pendingItems.Count})...");

                    CpeDownloadArtifact artifact;
                    try
                    {
                        var input = new DescargaCpeItemInput(item.RucEmisor, item.TipoCpe, item.Serie, item.Numero, item.Rol, item.RazonSocialEmisor);
                        artifact = await _downloader.DescargarComprobanteAsync(
                            tenantId, empresa.Ruc, usuarioSol, claveSol, input,
                            incluirXml || incluirPdf, // Si pide PDF, también pedimos XML para respaldo QuestPDF
                            incluirCdr,
                            incluirPdf,
                            ct);
                    }
                    catch (Exception itemEx) when (itemEx is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        _logger.LogWarning(itemEx, "Error individual descargando {CpeKey}.", item.CpeKey);
                        artifact = new CpeDownloadArtifact(item.CpeKey, false, null, null, null, null,
                            "SUNAT no está respondiendo en este momento.", ServicioSunatNoDisponible: true);
                    }

                    xmlBytes ??= artifact.XmlBytes;
                    cdrBytes ??= artifact.CdrBytes;
                    pdfBytes ??= artifact.PdfBytes;
                    errMsg = artifact.MensajeError;
                    serviceUnavailable = artifact.ServicioSunatNoDisponible;

                    // Respaldo local con QuestPDF si SUNAT no devolvió PDF pero sí devolvió XML UBL
                    if (incluirPdf && (pdfBytes is null || pdfBytes.Length == 0) && xmlBytes is { Length: > 0 })
                    {
                        try
                        {
                            var xmlText = Encoding.UTF8.GetString(xmlBytes);
                            var (generatedPdf, _, _) = _xmlToPdf.ConvertToPdf(xmlText);
                            pdfBytes = generatedPdf;
                        }
                        catch (Exception pdfEx)
                        {
                            _logger.LogDebug(pdfEx, "No se pudo generar PDF local de respaldo para {CpeKey}", item.CpeKey);
                        }
                    }

                    var hasAny = xmlBytes is { Length: > 0 } || cdrBytes is { Length: > 0 } || pdfBytes is { Length: > 0 };
                    if (hasAny)
                    {
                        newSunatDownloads++;
                        var basePrefix = $"tenant-{tenantId:N}/empresas/{empresa.Ruc}/cpe/{item.CpeKey}";
                        string? xmlKey = cached?.XmlStorageKey;
                        string? cdrKey = cached?.CdrStorageKey;
                        string? pdfKey = cached?.PdfStorageKey;

                        if (xmlBytes is { Length: > 0 })
                        {
                            xmlKey = $"{basePrefix}.xml";
                            await _storage.SaveAsync(xmlKey, xmlBytes, ct);
                        }
                        if (cdrBytes is { Length: > 0 })
                        {
                            cdrKey = $"{basePrefix}-CDR.xml";
                            await _storage.SaveAsync(cdrKey, cdrBytes, ct);
                        }
                        if (pdfBytes is { Length: > 0 })
                        {
                            pdfKey = $"{basePrefix}.pdf";
                            await _storage.SaveAsync(pdfKey, pdfBytes, ct);
                        }

                        if (cached is null)
                        {
                            cached = new CpeArchivo
                            {
                                TenantId = tenantId,
                                EmpresaId = empresa.Id,
                                CpeKey = item.CpeKey,
                                RucEmisor = item.RucEmisor,
                                TipoCpe = item.TipoCpe,
                                Serie = item.Serie,
                                Numero = item.Numero,
                                Rol = item.Rol,
                                XmlStorageKey = xmlKey,
                                CdrStorageKey = cdrKey,
                                PdfStorageKey = pdfKey,
                                MetadataJson = string.IsNullOrWhiteSpace(artifact.MetadataJson) ? "{}" : artifact.MetadataJson,
                                DescargadoUtc = DateTime.UtcNow
                            };
                            _db.CpeArchivos.Add(cached);
                            cachedMap[item.CpeKey] = cached;
                        }
                        else
                        {
                            cached.XmlStorageKey = xmlKey;
                            cached.CdrStorageKey = cdrKey;
                            cached.PdfStorageKey = pdfKey;
                            if (!string.IsNullOrWhiteSpace(artifact.MetadataJson))
                                cached.MetadataJson = artifact.MetadataJson;
                            cached.DescargadoUtc = DateTime.UtcNow;
                            cached.UpdatedAt = DateTime.UtcNow;
                        }
                    }
                }
                else
                {
                    await Emit("en_progreso", pct, $"Recuperando {item.Serie}-{item.Numero} desde caché local ({i + 1} de {pendingItems.Count})...");
                }

                var tieneXml = incluirXml && xmlBytes is { Length: > 0 };
                var tieneCdr = incluirCdr && cdrBytes is { Length: > 0 };
                var tienePdf = incluirPdf && pdfBytes is { Length: > 0 };
                var exitoItem = tieneXml || tieneCdr || tienePdf;

                if (tieneXml) zipEntries.Add(($"XML/{item.RucEmisor}-{item.TipoCpe}-{item.Serie}-{item.Numero}.xml", xmlBytes!));
                if (tieneCdr) zipEntries.Add(($"CDR/R-{item.RucEmisor}-{item.TipoCpe}-{item.Serie}-{item.Numero}.xml", cdrBytes!));
                if (tienePdf) zipEntries.Add(($"PDF/{item.RucEmisor}-{item.TipoCpe}-{item.Serie}-{item.Numero}.pdf", pdfBytes!));

                finalStatuses.Add(item with
                {
                    Exito = exitoItem,
                    DesdeCache = fromCache,
                    TieneXml = tieneXml,
                    TieneCdr = tieneCdr,
                    TienePdf = tienePdf,
                    MensajeError = exitoItem ? null : (errMsg ?? "Sin archivos disponibles en SUNAT."),
                    CpeArchivoId = cached?.Id
                });

                // Circuit Breaker del lote: si SUNAT falla consecutivamente por indisponibilidad/timeout, cortar rápido
                if (!fromCache)
                {
                    if (!exitoItem && serviceUnavailable)
                    {
                        consecutiveSunatOutages++;
                        if (consecutiveSunatOutages >= maxConsecutiveSunatOutages && i < pendingItems.Count - 1)
                        {
                            abortedBySunatOutage = true;
                            _logger.LogWarning(
                                "Circuit breaker activado en JobId={JobId} tras {Count} fallos consecutivos de indisponibilidad de SUNAT ({Processed}/{Total}).",
                                job.Id, consecutiveSunatOutages, i + 1, pendingItems.Count);

                            // Marcar los restantes sin hacer esperar al usuario
                            for (var j = i + 1; j < pendingItems.Count; j++)
                            {
                                finalStatuses.Add(pendingItems[j] with
                                {
                                    Exito = false,
                                    DesdeCache = false,
                                    TieneXml = false,
                                    TieneCdr = false,
                                    TienePdf = false,
                                    MensajeError = "Descarga detenida automáticamente porque SUNAT no está respondiendo."
                                });
                            }
                            break;
                        }
                    }
                    else
                    {
                        consecutiveSunatOutages = 0;
                    }
                }
            }

            // 3) Empaquetar ZIP consolidado si hay al menos 1 archivo
            string? zipKey = null;
            if (zipEntries.Count > 0)
            {
                await Emit("en_progreso", 92, $"Empaquetando {zipEntries.Count} archivos en paquete ZIP...");
                var zipBytes = BuildConsolidatedZip(zipEntries);
                zipKey = $"tenant-{tenantId:N}/jobs/{job.Id:N}.zip";
                await _storage.SaveAsync(zipKey, zipBytes, ct);
            }

            // 4) Descuento atómico de créditos SOLO por descargas nuevas desde SUNAT (caché = 0 créditos)
            var creditosUsados = 0;
            if (newSunatDownloads > 0)
            {
                var (okCred, _, credErr) = await _credits.ConsumeCreditsAtomicAsync(
                    tenantId,
                    newSunatDownloads,
                    "DescargaCPE",
                    $"Descarga masiva '{job.Nombre}' ({newSunatDownloads} desde SUNAT, {cacheHits} desde caché)",
                    empresa.Id,
                    ct);

                if (okCred)
                {
                    creditosUsados = newSunatDownloads;
                }
                else
                {
                    _logger.LogWarning("No se pudieron descontar créditos tras descarga JobId={JobId}: {Err}", job.Id, credErr);
                }
            }

            job.Procesados = finalStatuses.Count;
            job.Exitosos = finalStatuses.Count(x => x.Exito);
            job.Fallidos = finalStatuses.Count(x => !x.Exito);
            job.DesdeCache = cacheHits;
            job.ResultadoStorageKey = zipKey;
            job.CreditosConsumidos = creditosUsados;
            job.DetalleJson = JsonSerializer.Serialize(finalStatuses);
            job.CompletadoUtc = DateTime.UtcNow;
            job.UpdatedAt = DateTime.UtcNow;

            var singleOutageFailure = !abortedBySunatOutage && job.Exitosos == 0 && consecutiveSunatOutages > 0;
            if ((abortedBySunatOutage || singleOutageFailure) && job.Exitosos == 0)
            {
                job.Estado = EstadoJob.Fallido;
                job.MensajeError = "El servicio de descarga de comprobantes de SUNAT no está respondiendo en este momento. Detuvimos la operación para evitar esperas innecesarias; no se descontaron créditos. Inténtalo nuevamente en unos minutos.";

                await _db.SaveChangesAsync(ct);
                await _audit.LogAsync("CPE_DESCARGA_MASIVA_SUNAT_OUTAGE", "ProcesoJob",
                    $"Job '{job.Nombre}' detenido por indisponibilidad de SUNAT (0/{pendingItems.Count}, 0 créditos)",
                    tenantId, null, ct);

                await Emit("error", 100, job.MensajeError);
                return;
            }

            job.Estado = EstadoJob.Completado;
            job.MensajeError = abortedBySunatOutage
                ? $"SUNAT dejó de responder durante la descarga y detuvimos el proceso para evitar esperas. Se recuperaron {job.Exitosos} de {pendingItems.Count} comprobantes en tu paquete ZIP."
                : null;

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("CPE_DESCARGA_MASIVA_COMPLETED", "ProcesoJob",
                $"Job '{job.Nombre}': {job.Exitosos} exitosos ({cacheHits} caché), {job.Fallidos} fallidos, {creditosUsados} créditos",
                tenantId, null, ct);

            await Emit("completado", 100,
                job.MensajeError ?? $"Descarga finalizada: {job.Exitosos} comprobantes listos en ZIP ({creditosUsados} créditos usados).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en descarga masiva CPE JobId={JobId} TenantId={TenantId}", jobId, tenantId);
            var friendly = ex is InvalidOperationException
                ? ex.Message
                : "No fue posible completar la descarga masiva en SUNAT. Inténtalo nuevamente.";

            job.Estado = EstadoJob.Fallido;
            job.MensajeError = friendly.Length > 490 ? friendly[..490] : friendly;
            job.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            await Emit("error", 100, friendly);
        }
    }

    public async Task<IReadOnlyList<ProcesoJobDto>> ListarJobsAsync(Guid? empresaId, CancellationToken ct = default)
    {
        var query = _db.ProcesoJobs
            .AsNoTracking()
            .Include(j => j.Empresa)
            .AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(j => j.EmpresaId == empresaId.Value);

        return await query
            .OrderByDescending(j => j.CreatedAt)
            .Take(40)
            .Select(j => new ProcesoJobDto(
                j.Id,
                j.EmpresaId,
                j.Empresa.Ruc,
                j.Empresa.RazonSocial,
                j.TipoJob,
                j.Nombre,
                j.Origen,
                j.OrigenId,
                j.Estado.ToString(),
                j.TotalItems,
                j.Procesados,
                j.Exitosos,
                j.Fallidos,
                j.DesdeCache,
                !string.IsNullOrEmpty(j.ResultadoStorageKey),
                j.CreditosConsumidos,
                j.MensajeError,
                j.CompletadoUtc,
                j.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<ProcesoJobDetailDto?> ObtenerJobDetalleAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.ProcesoJobs
            .AsNoTracking()
            .Include(j => j.Empresa)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);

        if (job is null) return null;

        var items = JsonSerializer.Deserialize<List<DescargaCpeItemStatusDto>>(job.DetalleJson) ?? [];
        return new ProcesoJobDetailDto(ToJobDto(job, job.Empresa.Ruc, job.Empresa.RazonSocial), items);
    }

    public async Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarJobZipAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.ProcesoJobs
            .AsNoTracking()
            .Include(j => j.Empresa)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);

        if (job is null) return (null, null, "Descarga no encontrada.");
        if (string.IsNullOrWhiteSpace(job.ResultadoStorageKey))
            return (null, null, "Esta descarga aún no tiene un paquete ZIP disponible.");

        var bytes = await _storage.ReadAsync(job.ResultadoStorageKey, ct);
        if (bytes is null || bytes.Length == 0)
            return (null, null, "El archivo ZIP ya no se encuentra disponible en almacenamiento.");

        var fileName = $"CPE_{job.Empresa.Ruc}_{job.CreatedAt:yyyyMMdd_HHmm}.zip";
        return (bytes, fileName, null);
    }

    public async Task<IReadOnlyList<CpeArchivoDto>> ListarArchivosAsync(Guid? empresaId, string? search, CancellationToken ct = default)
    {
        var query = _db.CpeArchivos.AsNoTracking().AsQueryable();

        if (empresaId.HasValue)
            query = query.Where(a => a.EmpresaId == empresaId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.RucEmisor.ToLower().Contains(term) ||
                a.Serie.ToLower().Contains(term) ||
                a.Numero.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(a => a.DescargadoUtc)
            .Take(100)
            .Select(a => new CpeArchivoDto(
                a.Id,
                a.EmpresaId,
                a.CpeKey,
                a.RucEmisor,
                a.TipoCpe,
                a.Serie,
                a.Numero,
                a.Rol,
                !string.IsNullOrEmpty(a.XmlStorageKey),
                !string.IsNullOrEmpty(a.CdrStorageKey),
                !string.IsNullOrEmpty(a.PdfStorageKey),
                a.DescargadoUtc))
            .ToListAsync(ct);
    }

    public async Task<(byte[]? Bytes, string? ContentType, string? FileName, string? Error)> DescargarArchivoIndividualAsync(
        Guid cpeArchivoId, string tipo, CancellationToken ct = default)
    {
        var archivo = await _db.CpeArchivos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == cpeArchivoId, ct);
        if (archivo is null)
            return (null, null, null, "Archivo no encontrado.");

        var normalized = tipo.Trim().ToLowerInvariant();
        if (normalized == "xml")
        {
            if (string.IsNullOrWhiteSpace(archivo.XmlStorageKey))
                return (null, null, null, "XML no disponible para este comprobante.");
            var bytes = await _storage.ReadAsync(archivo.XmlStorageKey, ct);
            return bytes is null
                ? (null, null, null, "Archivo XML no encontrado en disco.")
                : (bytes, "application/xml", $"{archivo.RucEmisor}-{archivo.TipoCpe}-{archivo.Serie}-{archivo.Numero}.xml", null);
        }

        if (normalized == "cdr")
        {
            if (string.IsNullOrWhiteSpace(archivo.CdrStorageKey))
                return (null, null, null, "CDR no disponible para este comprobante.");
            var bytes = await _storage.ReadAsync(archivo.CdrStorageKey, ct);
            return bytes is null
                ? (null, null, null, "Archivo CDR no encontrado en disco.")
                : (bytes, "application/xml", $"R-{archivo.RucEmisor}-{archivo.TipoCpe}-{archivo.Serie}-{archivo.Numero}.xml", null);
        }

        if (normalized == "pdf")
        {
            if (!string.IsNullOrWhiteSpace(archivo.PdfStorageKey))
            {
                var pdfBytes = await _storage.ReadAsync(archivo.PdfStorageKey, ct);
                if (pdfBytes is { Length: > 0 })
                    return (pdfBytes, "application/pdf", $"{archivo.RucEmisor}-{archivo.TipoCpe}-{archivo.Serie}-{archivo.Numero}.pdf", null);
            }

            // Si no había PDF de SUNAT pero sí XML, generarlo al vuelo con QuestPDF
            if (!string.IsNullOrWhiteSpace(archivo.XmlStorageKey))
            {
                var xmlBytes = await _storage.ReadAsync(archivo.XmlStorageKey, ct);
                if (xmlBytes is { Length: > 0 })
                {
                    var (pdfBytes, name, _) = _xmlToPdf.ConvertToPdf(Encoding.UTF8.GetString(xmlBytes));
                    return (pdfBytes, "application/pdf", name, null);
                }
            }

            return (null, null, null, "PDF no disponible para este comprobante.");
        }

        return (null, null, null, "Tipo de archivo inválido. Usa xml, cdr o pdf.");
    }

    public async Task<UblParsedDocument?> ObtenerDetalleArchivoAsync(Guid cpeArchivoId, CancellationToken ct = default)
    {
        var archivo = await _db.CpeArchivos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == cpeArchivoId, ct);
        if (archivo is null || string.IsNullOrWhiteSpace(archivo.XmlStorageKey))
            return null;

        var xmlBytes = await _storage.ReadAsync(archivo.XmlStorageKey, ct);
        if (xmlBytes is null || xmlBytes.Length == 0)
            return null;

        return _xmlToPdf.ParseUblXml(Encoding.UTF8.GetString(xmlBytes));
    }

    private static byte[] BuildConsolidatedZip(List<(string EntryName, byte[] Content)> entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, content) in entries)
            {
                if (!seen.Add(name)) continue;
                var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
                using var es = entry.Open();
                es.Write(content, 0, content.Length);
            }
        }
        return ms.ToArray();
    }

    private static string NormalizeNumero(string numero)
    {
        var trimmed = numero.Trim().TrimStart('0');
        return string.IsNullOrEmpty(trimmed) ? "0" : trimmed;
    }

    private static ProcesoJobDto ToJobDto(ProcesoJob j, string ruc, string razonSocial) => new(
        j.Id,
        j.EmpresaId,
        ruc,
        razonSocial,
        j.TipoJob,
        j.Nombre,
        j.Origen,
        j.OrigenId,
        j.Estado.ToString(),
        j.TotalItems,
        j.Procesados,
        j.Exitosos,
        j.Fallidos,
        j.DesdeCache,
        !string.IsNullOrEmpty(j.ResultadoStorageKey),
        j.CreditosConsumidos,
        j.MensajeError,
        j.CompletadoUtc,
        j.CreatedAt);
}
