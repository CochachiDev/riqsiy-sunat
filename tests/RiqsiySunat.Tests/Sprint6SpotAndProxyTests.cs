using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Spot;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Sunat;
using RiqsiySunat.Infrastructure.Sunat.Internal;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class Sprint6SpotAndProxyTests
{
    [Fact]
    public void SpotDatePartitioner_SplitsMultiMonthRangeIntoCalendarWindows_AndDeduplicates()
    {
        var windows = SpotDatePartitioner.PartitionByCalendarMonth(
            new DateOnly(2026, 1, 15),
            new DateOnly(2026, 4, 10));

        Assert.Equal(4, windows.Count);
        Assert.Equal((new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 31)), windows[0]);
        Assert.Equal((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)), windows[1]);
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), windows[2]);
        Assert.Equal((new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 10)), windows[3]);

        var dupA = new SpotRegistroDto("Detracciones|12345|F001-1|2026-01-20", "Detracciones", "12345", "2026-01-20", "20100047218", "BCP", "01", "F001-1", "037", "PEN", 1000m, 120m, "202601", "Pagado");
        var dupB = dupA with { MontoSpot = 120m };
        var uniqueC = new SpotRegistroDto("Detracciones|12346|F001-2|2026-02-10", "Detracciones", "12346", "2026-02-10", "20100047218", "BCP", "01", "F001-2", "037", "PEN", 500m, 60m, "202602", "Pagado");

        var consolidated = SpotDatePartitioner.ConsolidateAndDeduplicate([dupA, dupB, uniqueC]);
        Assert.Equal(2, consolidated.Count);
        Assert.Equal(180m, consolidated.Sum(x => x.MontoSpot));
    }

    [Fact]
    public void SpotClient_ParsesJsonAndDelimitedSpotExports_Accurately()
    {
        const string json = """
        {
          "rows": [
            {
              "numConstancia": "90817263",
              "fecPago": "15/03/2026",
              "numRucProveedor": "20550784166",
              "desRazonSocial": "PRISMA EMPRESARIAL S.A.C.",
              "codTipoComp": "01",
              "numSerie": "F004",
              "numDoc": "118",
              "codBienServicio": "037",
              "mtoOperacion": 1000.00,
              "mtoDeposito": 120.00,
              "perTributario": "202603"
            }
          ]
        }
        """;

        var fromJson = SpotClient.ParseSpotJson(json, TipoSpot.Detracciones);
        Assert.Single(fromJson);
        Assert.Equal("90817263", fromJson[0].NumeroConstancia);
        Assert.Equal("F004-118", fromJson[0].SerieNumero);
        Assert.Equal(120m, fromJson[0].MontoSpot);

        const string csv = """
        Nro Constancia|Fecha Pago|RUC Proveedor|Razon Social|Serie|Numero Doc|Monto Deposito|Periodo
        77665544|20/03/2026|20600695771|NUBEFACT SA|FFF1|275554|45.50|202603
        """;

        var fromCsv = SpotClient.ParseSpotDelimitedText(csv, TipoSpot.Detracciones);
        Assert.Single(fromCsv);
        Assert.Equal("77665544", fromCsv[0].NumeroConstancia);
        Assert.Equal("FFF1-275554", fromCsv[0].SerieNumero);
        Assert.Equal(45.50m, fromCsv[0].MontoSpot);
    }

    [Fact]
    public void StickyProxyResolver_AssignsDeterministicStickyProxyPerRuc_AndParsesCredentials()
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sunat:ProxyPool"] = "http://user1:pass1@190.12.1.10:8080,http://user2:pass2@190.12.1.11:8080,http://user3:pass3@190.12.1.12:8080"
            })
            .Build();

        var resolver = new StickyProxyResolver(cfg);
        Assert.Equal(3, resolver.PoolSize);

        var firstCall = resolver.ResolveForRuc("20607652105");
        var secondCall = resolver.ResolveForRuc("20607652105");
        Assert.NotNull(firstCall);
        Assert.NotNull(secondCall);
        Assert.Equal(firstCall.Server, secondCall.Server);
        Assert.Equal(firstCall.PoolSlotIndex, secondCall.PoolSlotIndex);
        Assert.StartsWith("user", firstCall.Username);
        Assert.StartsWith("pass", firstCall.Password);
    }

    [Fact]
    public async Task SpotService_PartitionsExecutesMaxTwoParallel_ConsolidatesAndExportsExcel()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"SpotServiceTest_{Guid.NewGuid():N}")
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

        var fakeSpotClient = new ConcurrencyTrackingSpotClient();
        var excelExporter = new ExcelReportService();
        var svc = new SpotService(
            db, ctx, new AllowAllGuard(), new IdentitySecretVault(),
            fakeSpotClient, excelExporter, new SilentProgress(), new SilentAudit(),
            NullLogger<SpotService>.Instance);

        var (prep, err) = await svc.PrepararConsultaAsync(new ConsultarSpotRequest(
            empresa.Id, "Detracciones", "Sujeto", "2026-01-01", "2026-04-30"));

        Assert.Null(err);
        Assert.NotNull(prep);
        Assert.Equal(4, prep.TotalVentanas);

        await svc.EjecutarConsultaAsync(tenantId, prep.Id, "spot-corr-1");

        // Debe haber ejecutado 4 ventanas respetando el límite de máx. 2 paralelas por RUC
        Assert.Equal(4, fakeSpotClient.TotalCalls);
        Assert.True(fakeSpotClient.MaxConcurrentObserved <= 2);

        var detail = await svc.ObtenerDetalleAsync(prep.Id, null);
        Assert.NotNull(detail);
        Assert.Equal("Completado", detail.Consulta.Estado);
        Assert.Equal(4, detail.Consulta.TotalRegistros);
        Assert.Equal(400m, detail.Consulta.MontoTotal);

        var (excelBytes, fileName, expErr) = await svc.ExportarExcelAsync(prep.Id);
        Assert.Null(expErr);
        Assert.NotNull(excelBytes);
        Assert.True(excelBytes.Length > 1000);
        Assert.EndsWith(".xlsx", fileName);

        using var ms = new MemoryStream(excelBytes);
        using var wb = new XLWorkbook(ms);
        Assert.Single(wb.Worksheets);
    }

    [Fact]
    public async Task MultiTenantIsolation_BlocksCrossTenantSpotConsultaAccess()
    {
        var dbName = $"TenantIsolationSpot_{Guid.NewGuid():N}";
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
            dbA.SpotConsultas.Add(new SpotConsulta
            {
                TenantId = tenantA,
                EmpresaId = empA.Id,
                TipoSpot = TipoSpot.Detracciones,
                FechaInicio = new DateOnly(2026, 1, 1),
                FechaFin = new DateOnly(2026, 1, 31)
            });
            await dbA.SaveChangesAsync();
        }

        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB);
        await using (var dbB = new AppDbContext(options, ctxB))
        {
            Assert.Empty(await dbB.SpotConsultas.ToListAsync());
        }
    }

    [Fact]
    public void MicrosigRucLookupClient_ParsesJuridicaAndNaturalJson_AndHandlesNotFound()
    {
        const string ruc20Json = """
        {"success":true,"mensajeRuc":"Exito!!","ruc":"20607652105","nombre_o_razon_social":"RIQSIY CV SOCIEDAD ANONIMA CERRADA","contribuyente_condicion":"HABIDO","contribuyente_tipo":"PERSONA JURIDICA","contribuyente_estado":"ACTIVO"}
        """;
        var parsed20 = MicrosigRucLookupClient.ParseMicrosigResponse(ruc20Json, "20607652105");
        Assert.NotNull(parsed20);
        Assert.Equal("20607652105", parsed20.Ruc);
        Assert.Equal("RIQSIY CV SOCIEDAD ANONIMA CERRADA", parsed20.RazonSocial);
        Assert.Equal("ACTIVO", parsed20.Estado);
        Assert.Equal("HABIDO", parsed20.Condicion);

        const string ruc10Json = """
        {"success":true,"ruc":"10100003975","nombre_o_razon_social":"AREVALO GARCIA CAROL KARINA","contribuyente_condicion":"HABIDO","contribuyente_tipo":"PERSONA NATURAL","contribuyente_estado":"ACTIVO"}
        """;
        var parsed10 = MicrosigRucLookupClient.ParseMicrosigResponse(ruc10Json, "10100003975");
        Assert.NotNull(parsed10);
        Assert.Equal("AREVALO GARCIA CAROL KARINA", parsed10.RazonSocial);

        Assert.Null(MicrosigRucLookupClient.ParseMicrosigResponse("""{"success":false,"mensajeRuc":"No encontrado"}""", "20000000000"));
    }

    private sealed class ConcurrencyTrackingSpotClient : ISpotClient
    {
        private int _active;
        public int MaxConcurrentObserved { get; private set; }
        public int TotalCalls { get; private set; }

        public async Task<SpotWindowResult> ConsultarVentanaAsync(
            Guid tenantId, string rucEmpresa, string usuarioSol, string claveSol,
            TipoSpot tipoSpot, string rolContribuyente, DateOnly inicio, DateOnly fin, CancellationToken ct = default)
        {
            var current = Interlocked.Increment(ref _active);
            TotalCalls++;
            if (current > MaxConcurrentObserved) MaxConcurrentObserved = current;

            await Task.Delay(40, ct);
            Interlocked.Decrement(ref _active);

            var reg = new SpotRegistroDto(
                $"Detracciones|CONST-{inicio:yyyyMM}",
                tipoSpot.ToString(),
                $"CONST-{inicio:yyyyMM}",
                inicio.ToString("yyyy-MM-dd"),
                "20100047218",
                "CONTRAPARTE DEMO",
                "01",
                $"F001-{inicio.Month}",
                "037",
                "PEN",
                1000m,
                100m,
                inicio.ToString("yyyyMM"),
                "Pagado");

            return new SpotWindowResult(true, inicio, fin, [reg], null);
        }
    }

    private sealed class AllowAllGuard : ITenantFeatureGuard
    {
        public Task<(bool Allowed, string? Error)> EnsureModuleEnabledAsync(string moduleKey, CancellationToken ct = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class IdentitySecretVault : ISecretVault
    {
        public string Encrypt(string plainText) => plainText;
        public string Decrypt(string cipherText) => cipherText;
    }

    private sealed class SilentProgress : ISunatProgressPublisher
    {
        public Task PublishAsync(SunatJobProgressEvent progressEvent, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class SilentAudit : IAuditService
    {
        public Task LogAsync(string accion, string? entidad = null, string? detalle = null, Guid? tenantId = null, Guid? usuarioId = null, CancellationToken ct = default) => Task.CompletedTask;
    }
}
