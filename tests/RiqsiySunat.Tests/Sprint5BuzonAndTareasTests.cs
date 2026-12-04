using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Buzon;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Sire;
using RiqsiySunat.Application.Tareas;
using RiqsiySunat.Contracts.Sire;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Contracts.Tareas;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Sunat.Internal;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class Sprint5BuzonAndTareasTests
{
    [Fact]
    public void BuzonMensajeClassifier_DetectsUrgentCategories_AndExtractsDocumentCode()
    {
        var (cat1, urg1, code1) = BuzonMensajeClassifier.Classify("Notificación de Esquela de Citación N° 2026-004512 por inconsistencias IGV");
        Assert.Equal("Citaciones", cat1);
        Assert.True(urg1);
        Assert.NotNull(code1);

        var (cat2, urg2, code2) = BuzonMensajeClassifier.Classify("Resolución de Ejecución Coactiva R.C. 0230070012345");
        Assert.Equal("Resoluciones", cat2);
        Assert.True(urg2);
        Assert.Contains("0230070012345", code2);

        var (cat3, urg3, _) = BuzonMensajeClassifier.Classify("Comunicado informativo sobre actualización del portal");
        Assert.Equal("Informativo", cat3);
        Assert.False(urg3);

        var parsedUtc = BuzonMensajeClassifier.ParseSunatDateToUtc("03/12/2026 10:30:00");
        Assert.Equal(2026, parsedUtc.Year);
        Assert.Equal(12, parsedUtc.Month);
        Assert.Equal(3, parsedUtc.Day);
        Assert.Equal(15, parsedUtc.Hour); // 10:30 Peru (UTC-5) => 15:30 UTC
    }

    [Fact]
    public void BuzonSolClient_ParsesRealSunatJsonFormats_AndAttachments()
    {
        const string sampleJson = """
        {
          "rows": [
            {
              "codMensaje": "987654321",
              "desAsunto": "Carta Inductiva N° 126023000991 - Diferencias RCE",
              "fecPublica": "02/12/2026 09:15:00",
              "indLeido": "0",
              "indAdjunto": "1",
              "nomArchivo": "CartaInductiva_126023000991.pdf",
              "urlDescarga": "https://ww1.sunat.gob.pe/ol-ti-itmensajeria/adjunto?id=987654321"
            },
            {
              "codMensaje": "987654322",
              "desAsunto": "Recordatorio de cronograma mensual",
              "fecPublica": "01/12/2026 08:00:00",
              "indLeido": "1",
              "indAdjunto": "0"
            }
          ]
        }
        """;

        var parsed = BuzonSolClient.ParseSunatBuzonJson(sampleJson);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("987654321", parsed[0].SunatMsgId);
        Assert.False(parsed[0].LeidoEnSunat);
        Assert.Single(parsed[0].Adjuntos);
        Assert.Equal("CartaInductiva_126023000991.pdf", parsed[0].Adjuntos[0].NombreArchivo);
        Assert.True(parsed[1].LeidoEnSunat);
        Assert.Empty(parsed[1].Adjuntos);

        // Formato real de ol-ti-itvisornoti/visor/listNotiMenPag (indEstado, indTipmsj, cantidadArchAdj, mojibake)
        const string visorNotiJson = """
        {
          "records": 2,
          "total": 1,
          "rows": [
            {
              "codMensaje": 558601008,
              "indEstado": 0,
              "indTipmsj": 2,
              "desAsunto": "ASUNTO: Notificación de ResoluciÃ³n Coactiva N° 0290075503316",
              "fecPublica": "12/04/2024 15:03:21",
              "cantidadArchAdj": 1
            },
            {
              "codMensaje": 1128806313,
              "indEstado": 1,
              "indTipmsj": 1,
              "desAsunto": "Propuesta del Registro de Compras y Ventas - 202611",
              "fecPublica": "01/12/2026 02:44:39",
              "cantidadArchAdj": 0
            }
          ]
        }
        """;

        var visorParsed = BuzonSolClient.ParseSunatBuzonJson(visorNotiJson);
        Assert.Equal(2, visorParsed.Count);
        Assert.Equal("558601008", visorParsed[0].SunatMsgId);
        Assert.Equal("Notificación de Resolución Coactiva N° 0290075503316", visorParsed[0].Asunto);
        Assert.False(visorParsed[0].LeidoEnSunat);
        Assert.Single(visorParsed[0].Adjuntos);
        Assert.Equal("SUNAT · Notificaciones", visorParsed[0].Remitente);
        Assert.True(visorParsed[1].LeidoEnSunat);
        Assert.Equal("SUNAT · Mensajes", visorParsed[1].Remitente);
    }

    [Fact]
    public void CronValidator_AcceptsValidFiveFieldExpressions_AndRejectsInvalidOnes()
    {
        Assert.True(CronValidator.IsValidFiveFieldCron("0 8 * * 1-5"));
        Assert.True(CronValidator.IsValidFiveFieldCron("0 */6 * * *"));
        Assert.True(CronValidator.IsValidFiveFieldCron("30 9 1 * *"));
        Assert.True(CronValidator.IsValidFiveFieldCron("0 8,16 * * 1-5"));

        Assert.False(CronValidator.IsValidFiveFieldCron(""));
        Assert.False(CronValidator.IsValidFiveFieldCron("0 8 * *")); // solo 4 campos
        Assert.False(CronValidator.IsValidFiveFieldCron("65 8 * * *")); // minuto > 59
        Assert.False(CronValidator.IsValidFiveFieldCron("0 25 * * *")); // hora > 23
        Assert.False(CronValidator.IsValidFiveFieldCron("0 8 * * 9")); // día semana > 7
    }

    [Fact]
    public async Task BuzonService_DeduplicatesBySunatMsgId_AndUpdatesReadStatus()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"BuzonDedup_{Guid.NewGuid():N}")
            .Options;

        var tenantId = Guid.NewGuid();
        var ctx = new TenantContext();
        ctx.SetContext(tenantId);

        await using var db = new AppDbContext(options, ctx);
        var empresa = new Empresa
        {
            TenantId = tenantId,
            Ruc = "20607652105",
            RazonSocial = "RIQSIY CV SAC",
            UsuarioSolEnc = "USR",
            ClaveSolEnc = "PWD"
        };
        db.Empresas.Add(empresa);
        await db.SaveChangesAsync();

        var fakeClient = new FakeBuzonSolClient(
        [
            new BuzonMensajeRaw("MSG-001", "OP-1001", "Orden de Pago N° 1001", "SUNAT", DateTime.UtcNow.AddHours(-2), false, "Detalle OP", [new BuzonAdjuntoRaw("01", "OP-1001.pdf", "https://sunat.gob.pe/op.pdf", [0x25, 0x50, 0x44, 0x46])], "{}"),
            new BuzonMensajeRaw("MSG-002", null, "Comunicado informativo SUNAT", "SUNAT", DateTime.UtcNow.AddHours(-5), true, null, [], "{}")
        ]);

        var service = new BuzonService(
            db, ctx, new AllowFeatureGuard(), new IdentityVault(), fakeClient,
            new MemoryStorage(), new NoOpProgress(), new NoOpAudit(), NullLogger<BuzonService>.Instance);

        var firstSync = await service.EjecutarSincronizacionAsync(tenantId, [empresa.Id], "sync-1");
        Assert.Equal(1, firstSync.EmpresasProcesadas);
        Assert.Equal(2, firstSync.MensajesNuevos);
        Assert.Equal(1, firstSync.MensajesUrgentesNuevos);

        // Segunda sincronización con los mismos IDs: debe deduplicar (0 nuevos)
        var secondSync = await service.EjecutarSincronizacionAsync(tenantId, [empresa.Id], "sync-2");
        Assert.Equal(0, secondSync.MensajesNuevos);

        var resumen = await service.ObtenerResumenAsync(empresa.Id);
        Assert.Equal(2, resumen.TotalMensajes);
        Assert.Equal(1, resumen.NoLeidos);
        Assert.Equal(1, resumen.Urgentes);
        Assert.Equal(1, resumen.ConAdjuntos);
        Assert.Equal(1, resumen.CitacionesYResoluciones);

        var mensajes = await service.ListarMensajesAsync(empresa.Id, null, true, false, false, null);
        Assert.Single(mensajes);
        var (okRead, _) = await service.MarcarLeidoAsync(mensajes[0].Id, true);
        Assert.True(okRead);

        var resumenAfter = await service.ObtenerResumenAsync(empresa.Id);
        Assert.Equal(0, resumenAfter.NoLeidos);
    }

    [Fact]
    public async Task TareasProgramadasService_CreatesSyncsHangfire_AndSendsAlertOnNewBuzonMessages()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"TareasTest_{Guid.NewGuid():N}")
            .Options;

        var tenantId = Guid.NewGuid();
        var ctx = new TenantContext();
        ctx.SetContext(tenantId);

        await using var db = new AppDbContext(options, ctx);
        var empresa = new Empresa
        {
            TenantId = tenantId,
            Ruc = "20607652105",
            RazonSocial = "RIQSIY CV SAC",
            UsuarioSolEnc = "USR",
            ClaveSolEnc = "PWD",
            CorreoNotificacion = "alertas@riqsiy.pe"
        };
        db.Empresas.Add(empresa);
        await db.SaveChangesAsync();

        var scheduler = new RecordingScheduler();
        var notifications = new RecordingNotificationSender();
        var fakeClient = new FakeBuzonSolClient(
        [
            new BuzonMensajeRaw("MSG-URG-1", "ESQ-99", "Esquela de Citación N° 99", "SUNAT", DateTime.UtcNow, false, null, [], "{}")
        ]);
        var buzonService = new BuzonService(
            db, ctx, new AllowFeatureGuard(), new IdentityVault(), fakeClient,
            new MemoryStorage(), new NoOpProgress(), new NoOpAudit(), NullLogger<BuzonService>.Instance);

        var tareasService = new TareasProgramadasService(
            db, ctx, new AllowFeatureGuard(), scheduler, buzonService,
            new DummySireService(), notifications, new NoOpProgress(), new NoOpAudit(),
            NullLogger<TareasProgramadasService>.Instance);

        var (created, err) = await tareasService.CrearAsync(new CrearTareaProgramadaRequest(
            empresa.Id,
            "Monitoreo diario Buzón SOL",
            "BuzonSol",
            "0 8 * * 1-5",
            "Email",
            "contador@estudio.pe",
            Activa: true,
            SoloUrgentes: true));

        Assert.Null(err);
        Assert.NotNull(created);
        Assert.Single(scheduler.SyncedJobs);

        await tareasService.EjecutarTareaProgramadaAsync(tenantId, created.Id, "run-1");

        Assert.Single(notifications.SentEmails);
        Assert.Equal("contador@estudio.pe", notifications.SentEmails[0].To);

        var list = await tareasService.ListarAsync(empresa.Id);
        Assert.Single(list);
        Assert.Equal("Exitoso", list[0].UltimoEstado);
        Assert.Equal(1, list[0].TotalEjecuciones);

        // Pausar y eliminar debe remover de Hangfire
        await tareasService.CambiarEstadoAsync(created.Id, false);
        Assert.Single(scheduler.RemovedJobs);
        await tareasService.EliminarAsync(created.Id);
        Assert.Equal(2, scheduler.RemovedJobs.Count);
    }

    [Fact]
    public async Task MultiTenantIsolation_BlocksCrossTenantBuzonAndTareasAccess()
    {
        var dbName = $"TenantIsolationS5_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var ctxA = new TenantContext();
        ctxA.SetContext(tenantA);
        await using (var dbA = new AppDbContext(options, ctxA))
        {
            var empA = new Empresa { TenantId = tenantA, Ruc = "20111111111", RazonSocial = "EMPRESA A", UsuarioSolEnc = "U", ClaveSolEnc = "P" };
            dbA.Empresas.Add(empA);
            dbA.BuzonMensajes.Add(new BuzonMensaje { TenantId = tenantA, EmpresaId = empA.Id, SunatMsgId = "A-1", Asunto = "Notificación A" });
            dbA.TareasProgramadas.Add(new TareaProgramada { TenantId = tenantA, EmpresaId = empA.Id, Nombre = "Tarea A", HangfireJobId = "job-a" });
            await dbA.SaveChangesAsync();
        }

        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB);
        await using (var dbB = new AppDbContext(options, ctxB))
        {
            Assert.Empty(await dbB.BuzonMensajes.ToListAsync());
            Assert.Empty(await dbB.TareasProgramadas.ToListAsync());
        }
    }

    private sealed class FakeBuzonSolClient(IReadOnlyList<BuzonMensajeRaw> messages) : IBuzonSolClient
    {
        public Task<BuzonSyncResult> SincronizarMensajesAsync(Guid tenantId, string rucEmpresa, string usuarioSol, string claveSol, int maxMensajes = 40, Func<int, string, Task>? onProgress = null, CancellationToken ct = default)
            => Task.FromResult(new BuzonSyncResult(true, messages, null));

        public Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarAdjuntoAsync(Guid tenantId, string rucEmpresa, string usuarioSol, string claveSol, string sunatMsgId, string codigoArchivo, string? urlDescarga, CancellationToken ct = default)
            => Task.FromResult<(byte[]?, string?, string?)>(([0x25, 0x50, 0x44, 0x46], "doc.pdf", null));
    }

    private sealed class RecordingScheduler : IRecurringTaskScheduler
    {
        public List<string> SyncedJobs { get; } = [];
        public List<string> RemovedJobs { get; } = [];
        public void SyncRecurringJob(Guid tenantId, Guid tareaId, string hangfireJobId, string cronExpression, string zonaHoraria, bool activa)
        {
            if (activa) SyncedJobs.Add(hangfireJobId);
            else RemovedJobs.Add(hangfireJobId);
        }
        public void RemoveRecurringJob(string hangfireJobId) => RemovedJobs.Add(hangfireJobId);
        public string EnqueueImmediateExecution(Guid tenantId, Guid tareaId, string correlationId) => "bg-1";
    }

    private sealed class RecordingNotificationSender : INotificationSender
    {
        public List<(string To, string Subject)> SentEmails { get; } = [];
        public Task<(bool Sent, string? InfoOrError)> SendEmailAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
        {
            SentEmails.Add((toEmail, subject));
            return Task.FromResult<(bool, string?)>((true, null));
        }
        public Task<(bool Sent, string? InfoOrError)> SendWhatsAppAsync(string destination, string title, string message, string? rucEmpresa = null, CancellationToken ct = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class DummySireService : ISireService
    {
        public Task<(SirePropuestaDto? Data, string? Error)> PrepararConsultaPropuestaAsync(ConsultarSirePropuestaRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task EjecutarConsultaPropuestaAsync(Guid tenantId, Guid propuestaId, string jobId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<SirePropuestaDto>> ListarPropuestasAsync(Guid? empresaId, string? tipoRegistro, string? periodo, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<SireComprobantesPageDto?> ObtenerComprobantesPropuestaAsync(Guid propuestaId, string? search, string? tipoCpe, string? estadoValidacion, decimal? montoMin, decimal? montoMax, string? fechaDesde, string? fechaHasta, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<(byte[]? Bytes, string? FileName, string? Error)> ExportarPropuestaExcelAsync(Guid propuestaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<(ListaComprobantesDto? Data, string? Error)> CrearListaComprobantesAsync(CrearListaComprobantesRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<ListaComprobantesDto>> ListarListasAsync(Guid? empresaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ListaComprobantesDto?> ObtenerListaAsync(Guid listaId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> EliminarListaAsync(Guid listaId, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class AllowFeatureGuard : ITenantFeatureGuard
    {
        public Task<(bool Allowed, string? Error)> EnsureModuleEnabledAsync(string moduleKey, CancellationToken ct = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class IdentityVault : ISecretVault
    {
        public string Encrypt(string plainText) => plainText;
        public string Decrypt(string cipherText) => cipherText;
    }

    private sealed class MemoryStorage : IFileStorage
    {
        private readonly Dictionary<string, byte[]> _map = new();
        public Task SaveAsync(string storageKey, byte[] content, CancellationToken ct = default) { _map[storageKey] = content; return Task.CompletedTask; }
        public Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default) => Task.FromResult(_map.TryGetValue(storageKey, out var b) ? b : null);
        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) => Task.FromResult(_map.ContainsKey(storageKey));
        public Task DeleteAsync(string storageKey, CancellationToken ct = default) { _map.Remove(storageKey); return Task.CompletedTask; }
    }

    private sealed class NoOpProgress : ISunatProgressPublisher
    {
        public Task PublishAsync(SunatJobProgressEvent progressEvent, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoOpAudit : IAuditService
    {
        public Task LogAsync(string accion, string? entidad = null, string? detalle = null, Guid? tenantId = null, Guid? usuarioId = null, CancellationToken ct = default) => Task.CompletedTask;
    }
}
