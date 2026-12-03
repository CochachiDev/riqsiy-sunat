using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Descargas;
using RiqsiySunat.Contracts.Descargas;
using RiqsiySunat.Contracts.Sunat;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Storage;
using RiqsiySunat.Infrastructure.Sunat.Internal;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class Sprint4DescargaXmlPdfCreditosTests
{
    private const string SampleUbl21InvoiceXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Invoice xmlns="urn:oasis:names:specification:ubl:schema:xsd:Invoice-2"
                 xmlns:cac="urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2"
                 xmlns:cbc="urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2"
                 xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
          <cbc:ID>F001-00001234</cbc:ID>
          <cbc:IssueDate>2026-11-28</cbc:IssueDate>
          <cbc:IssueTime>10:15:00</cbc:IssueTime>
          <cbc:InvoiceTypeCode>01</cbc:InvoiceTypeCode>
          <cbc:Note languageLocaleID="1000">CIENTO DIECIOCHO CON 00/100 SOLES</cbc:Note>
          <cbc:DocumentCurrencyCode>PEN</cbc:DocumentCurrencyCode>
          <cac:AccountingSupplierParty>
            <cac:Party>
              <cac:PartyIdentification><cbc:ID>20100047218</cbc:ID></cac:PartyIdentification>
              <cac:PartyName><cbc:Name>PROVEEDOR DEMO</cbc:Name></cac:PartyName>
              <cac:PartyLegalEntity>
                <cbc:RegistrationName>PROVEEDOR DEMO S.A.C.</cbc:RegistrationName>
                <cac:RegistrationAddress><cac:AddressLine><cbc:Line>AV. JAVIER PRADO 1234, LIMA</cbc:Line></cac:AddressLine></cac:RegistrationAddress>
              </cac:PartyLegalEntity>
            </cac:Party>
          </cac:AccountingSupplierParty>
          <cac:AccountingCustomerParty>
            <cac:Party>
              <cac:PartyIdentification><cbc:ID>20607652105</cbc:ID></cac:PartyIdentification>
              <cac:PartyLegalEntity><cbc:RegistrationName>RIQSIY CV S.A.C.</cbc:RegistrationName></cac:PartyLegalEntity>
            </cac:Party>
          </cac:AccountingCustomerParty>
          <cac:PaymentTerms><cbc:PaymentMeansID>Contado</cbc:PaymentMeansID></cac:PaymentTerms>
          <cac:TaxTotal>
            <cbc:TaxAmount currencyID="PEN">18.00</cbc:TaxAmount>
            <cac:TaxSubtotal>
              <cbc:TaxableAmount currencyID="PEN">100.00</cbc:TaxableAmount>
              <cbc:TaxAmount currencyID="PEN">18.00</cbc:TaxAmount>
              <cac:TaxCategory><cac:TaxScheme><cbc:ID>1000</cbc:ID></cac:TaxScheme></cac:TaxCategory>
            </cac:TaxSubtotal>
          </cac:TaxTotal>
          <cac:LegalMonetaryTotal>
            <cbc:LineExtensionAmount currencyID="PEN">100.00</cbc:LineExtensionAmount>
            <cbc:PayableAmount currencyID="PEN">118.00</cbc:PayableAmount>
          </cac:LegalMonetaryTotal>
          <cac:InvoiceLine>
            <cbc:ID>1</cbc:ID>
            <cbc:InvoicedQuantity unitCode="NIU">2</cbc:InvoicedQuantity>
            <cbc:LineExtensionAmount currencyID="PEN">100.00</cbc:LineExtensionAmount>
            <cac:Item><cbc:Description>SERVICIO DE CONSULTORIA TRIBUTARIA</cbc:Description></cac:Item>
            <cac:Price><cbc:PriceAmount currencyID="PEN">50.00</cbc:PriceAmount></cac:Price>
          </cac:InvoiceLine>
        </Invoice>
        """;

    [Fact]
    public void UblXmlToPdfConverter_ParsesUbl21AndGeneratesValidPdfBytes()
    {
        var converter = new UblXmlToPdfConverter();
        var (pdfBytes, fileName, doc) = converter.ConvertToPdf(
            SampleUbl21InvoiceXml,
            new XmlToPdfOptions(ColorPrimarioHex: "#047857", NombreComercial: "PROVEEDOR DEMO", PiePagina: "Gracias por su compra"));

        Assert.Equal("01", doc.TipoCodigo);
        Assert.Equal("F001-00001234", doc.SerieNumero);
        Assert.Equal("20100047218", doc.EmisorRuc);
        Assert.Equal("20607652105", doc.ReceptorDoc);
        Assert.Equal(100.00m, doc.OpGravadas);
        Assert.Equal(18.00m, doc.Igv);
        Assert.Equal(118.00m, doc.ImporteTotal);
        Assert.Single(doc.Items);
        Assert.Equal("20100047218-01-F001-00001234.pdf", fileName);

        // Validar cabecera mágica %PDF-
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }

    [Fact]
    public void ApiCpeDownloader_NormalizesKeys_AndUnwrapsJsonBase64Payloads()
    {
        var key = ApiCpeDownloader.BuildCpeKey("20100047218", "1", "f001", "00001234", "2");
        Assert.Equal("20100047218-01-F001-1234-2", key);

        var raw = Encoding.UTF8.GetBytes("hello-xml-content");
        var b64 = Convert.ToBase64String(raw);
        var json = Encoding.UTF8.GetBytes($"{{\"valArchivo\":\"{b64}\",\"nomArchivo\":\"test.zip\"}}");

        var unwrapped = ApiCpeDownloader.UnwrapSunatPayload(json, "application/json");
        Assert.NotNull(unwrapped);
        Assert.Equal(raw, unwrapped);
    }

    [Fact]
    public async Task LocalFileStorage_SavesReads_AndBlocksPathTraversal()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "riqsiy_test_storage_" + Guid.NewGuid().ToString("N"));
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:LocalPath"] = tempRoot })
            .Build();

        try
        {
            var storage = new LocalFileStorage(cfg);
            var data = Encoding.UTF8.GetBytes("test-cpe-content");
            const string key = "tenant-abc/empresas/20607652105/cpe/doc.xml";

            await storage.SaveAsync(key, data);
            Assert.True(await storage.ExistsAsync(key));
            Assert.Equal(data, await storage.ReadAsync(key));

            await Assert.ThrowsAsync<InvalidOperationException>(() => storage.ReadAsync("../../secrets.json"));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task CreditLedgerService_ConsumesAtomically_AndRejectsInsufficientBalance()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;
        var ctx = new TenantContext();

        await using var db = new AppDbContext(options, ctx);
        var tenant = new Tenant { Nombre = "Estudio Créditos", Slug = "estudio-cred", CreditosDisponibles = 5 };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var ledger = new CreditLedgerService(db);

        var (ok1, saldo1, err1) = await ledger.ConsumeCreditsAtomicAsync(tenant.Id, 3, "DescargaCPE", "Lote 1");
        Assert.True(ok1);
        Assert.Null(err1);
        Assert.Equal(2, saldo1);

        var (ok2, saldo2, err2) = await ledger.ConsumeCreditsAtomicAsync(tenant.Id, 4, "DescargaCPE", "Lote 2");
        Assert.False(ok2);
        Assert.NotNull(err2);
        Assert.Equal(2, saldo2);

        var movimientos = await db.CreditoMovimientos.IgnoreQueryFilters().Where(m => m.TenantId == tenant.Id).ToListAsync();
        Assert.Single(movimientos);
        Assert.Equal(-3, movimientos[0].Cantidad);
        Assert.Equal(2, movimientos[0].SaldoResultante);
    }

    [Fact]
    public async Task MultiTenantIsolation_BlocksCrossTenantCpeArchivosAndProcesoJobs()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var ctxA = new TenantContext();
        ctxA.SetContext(tenantA);
        await using (var dbA = new AppDbContext(options, ctxA))
        {
            var empA = new Empresa { Ruc = "20607652105", RazonSocial = "EMPRESA A", UsuarioSolEnc = "v1:u", ClaveSolEnc = "v1:p" };
            dbA.Empresas.Add(empA);
            dbA.ProcesoJobs.Add(new ProcesoJob { EmpresaId = empA.Id, Nombre = "Descarga A", TotalItems = 1 });
            dbA.CpeArchivos.Add(new CpeArchivo { EmpresaId = empA.Id, CpeKey = "20100047218-01-F001-1-2", RucEmisor = "20100047218", TipoCpe = "01", Serie = "F001", Numero = "1" });
            await dbA.SaveChangesAsync();
        }

        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB);
        await using (var dbB = new AppDbContext(options, ctxB))
        {
            Assert.Empty(await dbB.ProcesoJobs.ToListAsync());
            Assert.Empty(await dbB.CpeArchivos.ToListAsync());
        }
    }

    [Fact]
    public async Task DescargaCpeService_TripsCircuitBreakerAfterTwoConsecutiveSunatOutages_On100ItemBatch()
    {
        var dbName = $"CircuitBreakerTest_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName)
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
            UsuarioSolEnc = "USERDEMO",
            ClaveSolEnc = "ENC"
        };
        db.Empresas.Add(empresa);

        var items100 = Enumerable.Range(1, 100)
            .Select(n => new DescargaCpeItemStatusDto(
                $"20100047218-01-F001-{n}-2", "20100047218", "PROVEEDOR", "01", "F001", n.ToString(), "2",
                false, false, false, false, false, null, null))
            .ToList();

        var job = new ProcesoJob
        {
            TenantId = tenantId,
            EmpresaId = empresa.Id,
            Nombre = "Lote 100 comprobantes",
            Estado = EstadoJob.Pendiente,
            TotalItems = 100,
            DetalleJson = JsonSerializer.Serialize(items100)
        };
        db.ProcesoJobs.Add(job);
        await db.SaveChangesAsync();

        var fakeDownloader = new AlwaysOutageApiCpeDownloader();
        var fakeProgress = new RecordingProgressPublisher();
        var fakeCredits = new RecordingCreditLedger();
        var svc = new DescargaCpeService(
            db,
            ctx,
            new AllowAllFeatureGuard(),
            new PassThroughVault(),
            fakeDownloader,
            new InMemoryFileStorage(),
            new UblXmlToPdfConverter(),
            fakeCredits,
            fakeProgress,
            new NoOpAuditService(),
            NullLogger<DescargaCpeService>.Instance);

        await svc.EjecutarDescargaMasivaAsync(tenantId, job.Id, "corr-100", true, true, true);

        // Fail-fast: sobre 100 documentos solo debe intentar 2 veces antes de cortar el lote
        Assert.Equal(2, fakeDownloader.Attempts);
        Assert.Equal(0, fakeCredits.ConsumeCalls);

        var savedJob = await db.ProcesoJobs.IgnoreQueryFilters().SingleAsync(j => j.Id == job.Id);
        Assert.Equal(EstadoJob.Fallido, savedJob.Estado);
        Assert.Equal(0, savedJob.Exitosos);
        Assert.Equal(100, savedJob.Fallidos);
        Assert.Equal(0, savedJob.CreditosConsumidos);
        Assert.Contains("no está respondiendo", savedJob.MensajeError, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(fakeProgress.Events, e => e.Estado == "error" && e.Porcentaje == 100);
    }

    private sealed class AlwaysOutageApiCpeDownloader : IApiCpeDownloader
    {
        public int Attempts { get; private set; }
        public Task<CpeDownloadArtifact> DescargarComprobanteAsync(
            Guid tenantId, string rucEmpresa, string usuarioSol, string claveSol,
            DescargaCpeItemInput item, bool incluirXml, bool incluirCdr, bool incluirPdf, CancellationToken ct = default)
        {
            Attempts++;
            return Task.FromResult(new CpeDownloadArtifact(
                $"{item.RucEmisor}-{item.TipoCpe}-{item.Serie}-{item.Numero}-{item.Rol}",
                false, null, null, null, null,
                "El servicio de comprobantes de SUNAT no está disponible en este momento.",
                ServicioSunatNoDisponible: true));
        }
    }

    private sealed class RecordingProgressPublisher : ISunatProgressPublisher
    {
        public List<SunatJobProgressEvent> Events { get; } = [];
        public Task PublishAsync(SunatJobProgressEvent progressEvent, CancellationToken ct = default)
        {
            Events.Add(progressEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingCreditLedger : ICreditLedgerService
    {
        public int ConsumeCalls { get; private set; }
        public Task<(bool HasEnough, int SaldoActual)> CheckCreditsAsync(Guid tenantId, int requiredCredits, CancellationToken ct = default)
            => Task.FromResult((true, 1000));
        public Task<(bool Success, int SaldoRestante, string? Error)> ConsumeCreditsAtomicAsync(
            Guid tenantId, int cantidad, string modulo, string descripcion, Guid? empresaId = null, CancellationToken ct = default)
        {
            ConsumeCalls++;
            return Task.FromResult<(bool, int, string?)>((true, 1000 - cantidad, null));
        }
    }

    private sealed class AllowAllFeatureGuard : ITenantFeatureGuard
    {
        public Task<(bool Allowed, string? Error)> EnsureModuleEnabledAsync(string moduleName, CancellationToken ct = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class PassThroughVault : ISecretVault
    {
        public string Encrypt(string plainText) => plainText;
        public string Decrypt(string cipherText) => cipherText;
    }

    private sealed class InMemoryFileStorage : IFileStorage
    {
        private readonly Dictionary<string, byte[]> _files = new();
        public Task SaveAsync(string storageKey, byte[] content, CancellationToken ct = default) { _files[storageKey] = content; return Task.CompletedTask; }
        public Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default) => Task.FromResult(_files.TryGetValue(storageKey, out var b) ? b : null);
        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) => Task.FromResult(_files.ContainsKey(storageKey));
        public Task DeleteAsync(string storageKey, CancellationToken ct = default) { _files.Remove(storageKey); return Task.CompletedTask; }
    }

    private sealed class NoOpAuditService : IAuditService
    {
        public Task LogAsync(string accion, string? entidad = null, string? detalle = null, Guid? tenantId = null, Guid? usuarioId = null, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
