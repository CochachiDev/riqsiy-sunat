using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Contracts.Planes;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Planes;

public interface IPlanSuscripcionService
{
    Task EnsureSeedDataAsync(CancellationToken ct = default);
    Task<IReadOnlyList<PlanSuscripcionDto>> GetPlanesAsync(bool soloPublicos = false, CancellationToken ct = default);
    Task<PlataformaConfigDto> GetPlataformaConfigAsync(CancellationToken ct = default);
    Task<MiPlanSummaryDto?> GetMiPlanAsync(CancellationToken ct = default);
    Task<(PlanSuscripcionDto? Data, string? Error)> UpdatePlanAsync(Guid planId, UpdatePlanRequest request, CancellationToken ct = default);
    Task<(PlataformaConfigDto? Data, string? Error)> UpdatePlataformaConfigAsync(UpdatePlataformaConfigRequest request, CancellationToken ct = default);
    Task<(SuscripcionPagoDto? Data, string? Error)> RenovarPlanTenantAsync(Guid tenantId, RenovarPlanTenantRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<SuscripcionPagoDto>> ListPagosAsync(Guid? tenantId = null, CancellationToken ct = default);
    Task<int> ExpireOverdueTenantsAsync(CancellationToken ct = default);
}

public class PlanSuscripcionService : IPlanSuscripcionService
{
    public const string DefaultTrialFlags = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":true}";

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _audit;
    private readonly IRecurringTaskScheduler? _scheduler;

    public PlanSuscripcionService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IAuditService audit,
        IRecurringTaskScheduler? scheduler = null)
    {
        _db = db;
        _tenantContext = tenantContext;
        _audit = audit;
        _scheduler = scheduler;
    }

    public async Task EnsureSeedDataAsync(CancellationToken ct = default)
    {
        var existingCodes = await _db.PlanesSuscripcion
            .AsNoTracking()
            .Select(p => p.Codigo)
            .ToListAsync(ct);

        var codeSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var seed in GetDefaultPlans())
        {
            if (!codeSet.Contains(seed.Codigo))
            {
                _db.PlanesSuscripcion.Add(seed);
                changed = true;
            }
        }

        var hasConfig = await _db.PlataformaConfigs.AsNoTracking().AnyAsync(ct);
        if (!hasConfig)
        {
            _db.PlataformaConfigs.Add(new PlataformaConfig
            {
                RegistroPublicoHabilitado = true,
                DiasTrial = 15,
                WhatsappVentas = "",
                NombreContactoVentas = "Equipo RIQSIY SUNAT",
                InstruccionesPago = "Aceptamos Yape, Plin y transferencia BCP/Interbank. Envía tu constancia por WhatsApp para activar tu plan de inmediato."
            });
            changed = true;
        }

        if (changed)
        {
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<PlanSuscripcionDto>> GetPlanesAsync(bool soloPublicos = false, CancellationToken ct = default)
    {
        await EnsureSeedDataAsync(ct);

        var query = _db.PlanesSuscripcion.AsNoTracking();
        if (soloPublicos)
        {
            query = query.Where(p => p.Activo && p.EsPublico);
        }

        var list = await query.OrderBy(p => p.Orden).ThenBy(p => p.PrecioMensualSoles).ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<PlataformaConfigDto> GetPlataformaConfigAsync(CancellationToken ct = default)
    {
        await EnsureSeedDataAsync(ct);

        var cfg = await _db.PlataformaConfigs.AsNoTracking().OrderBy(c => c.CreatedAt).FirstAsync(ct);
        return ToConfigDto(cfg);
    }

    public async Task<MiPlanSummaryDto?> GetMiPlanAsync(CancellationToken ct = default)
    {
        if (!_tenantContext.TenantId.HasValue)
            return null;

        await EnsureSeedDataAsync(ct);
        var tenantId = _tenantContext.TenantId.Value;

        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is null)
            return null;

        var planes = await GetPlanesAsync(soloPublicos: true, ct);
        var currentPlan = planes.FirstOrDefault(p => p.Codigo.Equals(tenant.PlanCodigo, StringComparison.OrdinalIgnoreCase));
        var cfg = await GetPlataformaConfigAsync(ct);

        var empresasUsadas = await _db.Empresas.AsNoTracking().CountAsync(ct);
        var usuariosUsados = await _db.Usuarios.AsNoTracking().CountAsync(u => u.IsActive, ct);
        var tareasUsadas = await _db.TareasProgramadas.AsNoTracking().CountAsync(ct);

        var movimientos = await _db.CreditoMovimientos
            .AsNoTracking()
            .OrderByDescending(m => m.CreatedAt)
            .Take(20)
            .Select(m => new CreditoMovimientoDto(m.Id, m.Cantidad, m.SaldoResultante, m.Modulo, m.Descripcion, m.CreatedAt))
            .ToListAsync(ct);

        var pagos = await _db.SuscripcionPagos
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAt)
            .Take(20)
            .Select(p => new SuscripcionPagoDto(
                p.Id, p.TenantId, tenant.Nombre, p.PlanCodigo, p.MontoSoles, p.MetodoPago,
                p.ReferenciaOperacion, p.Meses, p.CreditosOtorgados, p.Notas, p.CreatedAt))
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var estaVencido = tenant.Estado == TenantStatus.Expired
            || (tenant.SubscriptionEndsAtUtc.HasValue && tenant.SubscriptionEndsAtUtc.Value <= now);

        var diasRestantes = tenant.SubscriptionEndsAtUtc.HasValue
            ? Math.Max(0, (int)Math.Ceiling((tenant.SubscriptionEndsAtUtc.Value - now).TotalDays))
            : -1;

        var estadoEfectivo = estaVencido && tenant.Estado != TenantStatus.Suspended
            ? TenantStatus.Expired.ToString()
            : tenant.Estado.ToString();

        return new MiPlanSummaryDto(
            tenant.Nombre,
            tenant.PlanCodigo,
            currentPlan?.Nombre ?? tenant.PlanCodigo,
            estadoEfectivo,
            tenant.SubscriptionEndsAtUtc,
            diasRestantes,
            estaVencido,
            empresasUsadas,
            tenant.MaxEmpresas,
            usuariosUsados,
            tenant.MaxUsuarios,
            tareasUsadas,
            tenant.MaxTareasProgramadas,
            tenant.MaxComprobantesPorLote,
            tenant.CreditosDisponibles,
            tenant.FeatureFlagsJson,
            cfg.WhatsappVentas,
            cfg.NombreContactoVentas,
            cfg.InstruccionesPago,
            planes,
            movimientos,
            pagos);
    }

    public async Task<(PlanSuscripcionDto? Data, string? Error)> UpdatePlanAsync(
        Guid planId, UpdatePlanRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Nombre))
            return (null, "El nombre del plan es obligatorio.");
        if (request.MaxEmpresas < 1 || request.MaxUsuarios < 1 || request.MaxTareasProgramadas < 0 || request.MaxComprobantesPorLote < 1)
            return (null, "Las cuotas del plan deben ser valores válidos positivos.");
        if (request.DuracionDias < 1 || request.PrecioMensualSoles < 0 || request.CreditosMensuales < 0)
            return (null, "Duración, precio y créditos deben ser valores válidos.");

        var plan = await _db.PlanesSuscripcion.FirstOrDefaultAsync(p => p.Id == planId, ct);
        if (plan is null)
            return (null, "Plan no encontrado.");

        plan.Nombre = request.Nombre.Trim();
        plan.Descripcion = request.Descripcion.Trim();
        plan.PrecioMensualSoles = request.PrecioMensualSoles;
        plan.DuracionDias = request.DuracionDias;
        plan.MaxEmpresas = request.MaxEmpresas;
        plan.MaxUsuarios = request.MaxUsuarios;
        plan.MaxTareasProgramadas = request.MaxTareasProgramadas;
        plan.MaxComprobantesPorLote = request.MaxComprobantesPorLote;
        plan.CreditosMensuales = request.CreditosMensuales;
        if (!string.IsNullOrWhiteSpace(request.FeatureFlagsJson))
            plan.FeatureFlagsJson = request.FeatureFlagsJson;
        plan.EsPublico = request.EsPublico;
        plan.Destacado = request.Destacado;
        plan.Orden = request.Orden;
        plan.Activo = request.Activo;
        plan.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_UPDATE_PLAN", "PlanSuscripcion",
            $"Plan={plan.Codigo}, Precio=S/{plan.PrecioMensualSoles}, MaxEmpresas={plan.MaxEmpresas}, Creditos={plan.CreditosMensuales}",
            _tenantContext.TenantId, _tenantContext.UserId, ct);

        return (ToDto(plan), null);
    }

    public async Task<(PlataformaConfigDto? Data, string? Error)> UpdatePlataformaConfigAsync(
        UpdatePlataformaConfigRequest request, CancellationToken ct = default)
    {
        if (request.DiasTrial < 1 || request.DiasTrial > 90)
            return (null, "Los días de prueba deben estar entre 1 y 90.");

        await EnsureSeedDataAsync(ct);
        var cfg = await _db.PlataformaConfigs.OrderBy(c => c.CreatedAt).FirstAsync(ct);

        cfg.RegistroPublicoHabilitado = request.RegistroPublicoHabilitado;
        cfg.DiasTrial = request.DiasTrial;
        cfg.WhatsappVentas = request.WhatsappVentas?.Trim() ?? string.Empty;
        cfg.NombreContactoVentas = string.IsNullOrWhiteSpace(request.NombreContactoVentas)
            ? "Equipo RIQSIY SUNAT"
            : request.NombreContactoVentas.Trim();
        cfg.InstruccionesPago = request.InstruccionesPago?.Trim() ?? string.Empty;
        cfg.UpdatedAt = DateTime.UtcNow;

        // Mantener sincronizada la duración del plan TRIAL con DiasTrial
        var trialPlan = await _db.PlanesSuscripcion.FirstOrDefaultAsync(p => p.Codigo == "TRIAL", ct);
        if (trialPlan is not null)
        {
            trialPlan.DuracionDias = request.DiasTrial;
            trialPlan.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_UPDATE_PLATFORM_CONFIG", "PlataformaConfig",
            $"RegistroPublico={cfg.RegistroPublicoHabilitado}, DiasTrial={cfg.DiasTrial}",
            _tenantContext.TenantId, _tenantContext.UserId, ct);

        return (ToConfigDto(cfg), null);
    }

    public async Task<(SuscripcionPagoDto? Data, string? Error)> RenovarPlanTenantAsync(
        Guid tenantId, RenovarPlanTenantRequest request, CancellationToken ct = default)
    {
        if (request.Meses < 1 || request.Meses > 36)
            return (null, "La duración debe estar entre 1 y 36 periodos.");
        if (request.MontoSoles < 0)
            return (null, "El monto no puede ser negativo.");

        await EnsureSeedDataAsync(ct);

        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
            return (null, "Estudio no encontrado.");

        var planCode = request.PlanCodigo.Trim().ToUpperInvariant();
        var plan = await _db.PlanesSuscripcion
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Codigo == planCode, ct);
        if (plan is null)
            return (null, $"El plan '{planCode}' no existe en el catálogo.");

        var now = DateTime.UtcNow;
        var baseDate = tenant.SubscriptionEndsAtUtc.HasValue && tenant.SubscriptionEndsAtUtc.Value > now && tenant.Estado == TenantStatus.Active
            ? tenant.SubscriptionEndsAtUtc.Value
            : now;

        var diasAgregados = plan.DuracionDias * request.Meses;
        tenant.PlanCodigo = plan.Codigo;
        tenant.Estado = plan.Codigo == "TRIAL" ? TenantStatus.Trial : TenantStatus.Active;
        tenant.MaxEmpresas = plan.MaxEmpresas;
        tenant.MaxUsuarios = plan.MaxUsuarios;
        tenant.MaxTareasProgramadas = plan.MaxTareasProgramadas;
        tenant.MaxComprobantesPorLote = plan.MaxComprobantesPorLote;
        tenant.FeatureFlagsJson = plan.FeatureFlagsJson;
        tenant.SubscriptionEndsAtUtc = baseDate.AddDays(diasAgregados);
        tenant.UpdatedAt = now;

        var creditosOtorgados = request.SumarCreditosDelPlan ? plan.CreditosMensuales * request.Meses : 0;
        if (creditosOtorgados > 0)
        {
            tenant.CreditosDisponibles += creditosOtorgados;
            _db.CreditoMovimientos.Add(new CreditoMovimiento
            {
                TenantId = tenant.Id,
                Cantidad = creditosOtorgados,
                SaldoResultante = tenant.CreditosDisponibles,
                Modulo = "Suscripcion",
                Descripcion = $"Activación/Renovación Plan {plan.Nombre} ({request.Meses} periodo(s))"
            });
        }

        var pago = new SuscripcionPago
        {
            TenantId = tenant.Id,
            PlanCodigo = plan.Codigo,
            MontoSoles = request.MontoSoles,
            MetodoPago = string.IsNullOrWhiteSpace(request.MetodoPago) ? "Transferencia" : request.MetodoPago.Trim(),
            ReferenciaOperacion = request.ReferenciaOperacion?.Trim(),
            Meses = request.Meses,
            CreditosOtorgados = creditosOtorgados,
            Notas = request.Notas?.Trim(),
            RegistradoPorUsuarioId = _tenantContext.UserId
        };
        _db.SuscripcionPagos.Add(pago);

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("SUPERADMIN_RENEW_PLAN", "Tenant",
            $"Plan={plan.Codigo}, Meses={request.Meses}, Monto=S/{request.MontoSoles}, Vence={tenant.SubscriptionEndsAtUtc:yyyy-MM-dd}, Creditos=+{creditosOtorgados}",
            tenant.Id, _tenantContext.UserId, ct);

        return (new SuscripcionPagoDto(
            pago.Id, pago.TenantId, tenant.Nombre, pago.PlanCodigo, pago.MontoSoles, pago.MetodoPago,
            pago.ReferenciaOperacion, pago.Meses, pago.CreditosOtorgados, pago.Notas, pago.CreatedAt), null);
    }

    public async Task<IReadOnlyList<SuscripcionPagoDto>> ListPagosAsync(Guid? tenantId = null, CancellationToken ct = default)
    {
        var query = _db.SuscripcionPagos
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(p => p.Tenant)
            .AsQueryable();

        if (tenantId.HasValue)
            query = query.Where(p => p.TenantId == tenantId.Value);

        return await query
            .OrderByDescending(p => p.CreatedAt)
            .Take(100)
            .Select(p => new SuscripcionPagoDto(
                p.Id, p.TenantId, p.Tenant.Nombre, p.PlanCodigo, p.MontoSoles, p.MetodoPago,
                p.ReferenciaOperacion, p.Meses, p.CreditosOtorgados, p.Notas, p.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<int> ExpireOverdueTenantsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var overdue = await _db.Tenants
            .IgnoreQueryFilters()
            .Where(t => (t.Estado == TenantStatus.Trial || t.Estado == TenantStatus.Active)
                && t.SubscriptionEndsAtUtc != null
                && t.SubscriptionEndsAtUtc <= now)
            .ToListAsync(ct);

        if (overdue.Count == 0)
            return 0;

        var expiredIds = overdue.Select(t => t.Id).ToList();
        foreach (var t in overdue)
        {
            t.Estado = TenantStatus.Expired;
            t.UpdatedAt = now;
        }

        // Pausar tareas programadas activas de estudios vencidos para no consumir Playwright/CPU
        var activeTasks = await _db.TareasProgramadas
            .IgnoreQueryFilters()
            .Where(task => expiredIds.Contains(task.TenantId) && task.Activa)
            .ToListAsync(ct);

        foreach (var task in activeTasks)
        {
            task.Activa = false;
            task.UltimoEstado = "Pausada (Plan vencido)";
            task.UpdatedAt = now;
            _scheduler?.RemoveRecurringJob(task.HangfireJobId);
        }

        await _db.SaveChangesAsync(ct);
        return overdue.Count;
    }

    public static IReadOnlyList<PlanSuscripcion> GetDefaultPlans() =>
    [
        new PlanSuscripcion
        {
            Codigo = "TRIAL",
            Nombre = "Prueba Gratuita",
            Descripcion = "Evalúa todos los módulos reales contra SUNAT durante 15 días sin tarjeta.",
            PrecioMensualSoles = 0m,
            DuracionDias = 15,
            MaxEmpresas = 3,
            MaxUsuarios = 1,
            MaxTareasProgramadas = 0,
            MaxComprobantesPorLote = 20,
            CreditosMensuales = 100,
            FeatureFlagsJson = DefaultTrialFlags,
            EsPublico = true,
            Destacado = false,
            Orden = 0,
            Activo = true
        },
        new PlanSuscripcion
        {
            Codigo = "INDEPENDIENTE",
            Nombre = "Independiente",
            Descripcion = "Ideal para contadores independientes que gestionan hasta 10 empresas.",
            PrecioMensualSoles = 49m,
            DuracionDias = 30,
            MaxEmpresas = 10,
            MaxUsuarios = 2,
            MaxTareasProgramadas = 5,
            MaxComprobantesPorLote = 200,
            CreditosMensuales = 500,
            FeatureFlagsJson = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":false}",
            EsPublico = true,
            Destacado = false,
            Orden = 1,
            Activo = true
        },
        new PlanSuscripcion
        {
            Codigo = "ESTUDIO_PRO",
            Nombre = "Estudio Pro",
            Descripcion = "Potencia completa para estudios contables con SIRE, CPE, Buzón SOL y SPOT.",
            PrecioMensualSoles = 129m,
            DuracionDias = 30,
            MaxEmpresas = 50,
            MaxUsuarios = 8,
            MaxTareasProgramadas = 25,
            MaxComprobantesPorLote = 1000,
            CreditosMensuales = 3000,
            FeatureFlagsJson = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":true}",
            EsPublico = true,
            Destacado = true,
            Orden = 2,
            Activo = true
        },
        new PlanSuscripcion
        {
            Codigo = "CORPORATIVO",
            Nombre = "Corporativo",
            Descripcion = "Alto volumen multi-empresa, lotes masivos y soporte prioritario.",
            PrecioMensualSoles = 299m,
            DuracionDias = 30,
            MaxEmpresas = 200,
            MaxUsuarios = 25,
            MaxTareasProgramadas = 100,
            MaxComprobantesPorLote = 5000,
            CreditosMensuales = 12000,
            FeatureFlagsJson = "{\"sire\":true,\"comprobantes\":true,\"buzonSol\":true,\"spot\":true}",
            EsPublico = true,
            Destacado = false,
            Orden = 3,
            Activo = true
        }
    ];

    private static PlanSuscripcionDto ToDto(PlanSuscripcion p) => new(
        p.Id, p.Codigo, p.Nombre, p.Descripcion, p.PrecioMensualSoles, p.DuracionDias,
        p.MaxEmpresas, p.MaxUsuarios, p.MaxTareasProgramadas, p.MaxComprobantesPorLote,
        p.CreditosMensuales, p.FeatureFlagsJson, p.EsPublico, p.Destacado, p.Orden, p.Activo);

    private static PlataformaConfigDto ToConfigDto(PlataformaConfig c) => new(
        c.RegistroPublicoHabilitado, c.DiasTrial, c.WhatsappVentas, c.NombreContactoVentas, c.InstruccionesPago);
}
