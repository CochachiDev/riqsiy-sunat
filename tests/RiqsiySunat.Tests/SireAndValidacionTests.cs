using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Contracts.Comprobantes;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;
using RiqsiySunat.Infrastructure.Persistence;
using RiqsiySunat.Infrastructure.Services;
using RiqsiySunat.Infrastructure.Sunat.Official;
using RiqsiySunat.Infrastructure.Tenant;

namespace RiqsiySunat.Tests;

public class SireAndValidacionTests
{
    [Fact]
    public void SireTxtParser_ParsesRceComprasZip_Accurately()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Ruc|Razon Social|Periodo|CAR SUNAT|Fecha de emisión|Fecha Vcto/Pago|Tipo CP/Doc.|Serie del CDP|Año|Nro CP o Doc. Nro Inicial (Rango)|Nro Final (Rango)|Tipo Doc Identidad|Nro Doc Identidad|Apellidos Nombres/ Razón  Social|BI Gravado DG|IGV / IPM DG|BI Gravado DGNG|IGV / IPM DGNG|BI Gravado DNG|IGV / IPM DNG|Valor Adq. NG|ISC|ICBPER|Otros Trib/ Cargos|Total CP|Moneda|Tipo de Cambio");
        sb.AppendLine("20607652105|RIQSIY CV SAC|202611|2010004721801F0010000001234|15/11/2026|30/11/2026|01|F001||0001234||6|20100047218|PROVEEDOR DEMO SAC|100.00|18.00|0.00|0.00|0.00|0.00|0.00|0.00|0.00|0.00|118.00|PEN|1.000");
        sb.AppendLine("20607652105|RIQSIY CV SAC|202611|2055555555101E0010000000050|20/11/2026||01|E001||50||6|20555555551|SERVICIOS NUBE SRL|200.00|36.00|0.00|0.00|0.00|0.00|50.00|0.00|0.00|0.00|286.00|USD|3.755");

        byte[] zipBytes;
        using (var ms = new MemoryStream())
        {
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var entry = zip.CreateEntry("LE2060765210520261100080400021112.txt");
                using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                sw.Write(sb.ToString());
            }
            zipBytes = ms.ToArray();
        }

        var rows = SireTxtParser.ParseZip(zipBytes, TipoRegistroSire.RceCompras);

        Assert.Equal(2, rows.Count);
        Assert.Equal("20100047218", rows[0].RucEmisor);
        Assert.Equal("PROVEEDOR DEMO SAC", rows[0].RazonSocialEmisor);
        Assert.Equal("01", rows[0].TipoCpe);
        Assert.Equal("F001", rows[0].Serie);
        Assert.Equal("0001234", rows[0].Numero);
        Assert.Equal(new DateOnly(2026, 11, 15), rows[0].FechaEmision);
        Assert.Equal(100.00m, rows[0].BaseImponible);
        Assert.Equal(18.00m, rows[0].Igv);
        Assert.Equal(118.00m, rows[0].ImporteTotal);
        Assert.Equal("PEN", rows[0].Moneda);

        Assert.Equal("USD", rows[1].Moneda);
        Assert.Equal(3.755m, rows[1].TipoCambio);
        Assert.Equal(250.00m, rows[1].BaseImponible); // 200 gravado + 50 no gravado
        Assert.Equal(286.00m, rows[1].ImporteTotal);
    }

    [Fact]
    public void SireTxtParser_ParsesRvieVentasPipeText_Accurately()
    {
        var txt = string.Join("\n",
        [
            "Ruc|Razon Social|Periodo|CAR SUNAT|Fecha de emisión|Fecha Vcto/Pago|Tipo CP/Doc.|Serie del CDP|Nro CP o Doc. Nro Inicial (Rango)|Nro Final (Rango)|Tipo Doc Identidad|Nro Doc Identidad|Apellidos Nombres/ Razón Social|Valor Facturado Exportación|BI Gravada|Dscto BI|IGV / IPM|Dscto IGV / IPM|Mto Exonerado|Mto Inafecto|ISC|BI Grav IVAP|IVAP|ICBPER|Otros Tributos|Total CP|Moneda|Tipo de Cambio",
            "20607652105|RIQSIY CV SAC|202611|2060765210501F0010000000001|10/11/2026||01|F001|1||6|20444444441|CLIENTE UNO SAC|0.00|500.00|0.00|90.00|0.00|0.00|0.00|0.00|0.00|0.00|0.00|0.00|590.00|PEN|1.000"
        ]);

        var rows = SireTxtParser.ParsePipeText(txt, TipoRegistroSire.RvieVentas);

        Assert.Single(rows);
        Assert.Equal("20444444441", rows[0].RucEmisor);
        Assert.Equal("CLIENTE UNO SAC", rows[0].RazonSocialEmisor);
        Assert.Equal(500.00m, rows[0].BaseImponible);
        Assert.Equal(90.00m, rows[0].Igv);
        Assert.Equal(590.00m, rows[0].ImporteTotal);
    }

    [Fact]
    public void ValidacionCpeHelpers_NormalizeInputsAndMapSunatCodes()
    {
        Assert.Equal("15/11/2026", ValidacionCpeApiClient.NormalizeDateToDdMmYyyy("2026-11-15"));
        Assert.Equal("15/11/2026", ValidacionCpeApiClient.NormalizeDateToDdMmYyyy("15/11/2026"));
        Assert.Equal("1234", ValidacionCpeApiClient.NormalizeNumero("00001234"));
        Assert.Equal("Aceptado", ValidacionCpeApiClient.MapEstadoCp("1"));
        Assert.Equal("Anulado", ValidacionCpeApiClient.MapEstadoCp("2"));
        Assert.Equal("No existe", ValidacionCpeApiClient.MapEstadoCp("0"));
        Assert.Equal("Activo", ValidacionCpeApiClient.MapEstadoRuc("00"));
        Assert.Equal("Habido", ValidacionCpeApiClient.MapCondicionDomicilio("00"));
    }

    [Fact]
    public void SireApiClient_ClassifiesOfficialSunatTicketStatesCorrectly()
    {
        Assert.Equal(SireApiClient.TicketStateKind.Processing, SireApiClient.ClassifyTicketStatus("05", "En proceso"));
        Assert.Equal(SireApiClient.TicketStateKind.Processing, SireApiClient.ClassifyTicketStatus("03", "Cargado"));
        Assert.Equal(SireApiClient.TicketStateKind.Completed, SireApiClient.ClassifyTicketStatus("06", "Terminado"));
        Assert.Equal(SireApiClient.TicketStateKind.Empty, SireApiClient.ClassifyTicketStatus("06", "Sin registros"));
        Assert.Equal(SireApiClient.TicketStateKind.Failed, SireApiClient.ClassifyTicketStatus("05", "Terminado con error"));
    }

    [Fact]
    public void SunatOAuthClient_UsesClientessolForSire_AndClientesextranetForCpe()
    {
        var sireUrl = SunatOAuthClient.BuildTokenUrl(SunatOAuthClient.SireScopeKey, "abc-123");
        var cpeUrl = SunatOAuthClient.BuildTokenUrl(SunatOAuthClient.CpeScopeKey, "xyz-789");

        Assert.Equal("https://api-seguridad.sunat.gob.pe/v1/clientessol/abc-123/oauth2/token/", sireUrl);
        Assert.Equal("https://api-seguridad.sunat.gob.pe/v1/clientesextranet/xyz-789/oauth2/token/", cpeUrl);
    }

    [Fact]
    public void ExcelReportService_GeneratesTemplate_ParsesExcel_AndExportsReports()
    {
        var excel = new ExcelReportService();

        var templateBytes = excel.GenerateValidacionTemplate();
        Assert.NotEmpty(templateBytes);

        using var ms = new MemoryStream(templateBytes);
        var parsed = excel.ParseValidacionExcel(ms);
        Assert.Single(parsed);
        Assert.Equal("20100047218", parsed[0].RucEmisor);
        Assert.Equal("01", parsed[0].TipoCpe);
        Assert.Equal("F001", parsed[0].Serie);
        Assert.Equal("1234", parsed[0].Numero);
        Assert.Equal(118.00m, parsed[0].Monto);

        var propuesta = new SirePropuesta { Periodo = "202611", TipoRegistro = TipoRegistroSire.RceCompras };
        var cpes = new List<SireComprobante>
        {
            new()
            {
                RucEmisor = "20100047218",
                RazonSocialEmisor = "PROVEEDOR SAC",
                TipoCpe = "01",
                Serie = "F001",
                Numero = "1234",
                FechaEmision = new DateOnly(2026, 11, 15),
                Moneda = "PEN",
                BaseImponible = 100m,
                Igv = 18m,
                ImporteTotal = 118m
            }
        };
        Assert.NotEmpty(excel.ExportSirePropuesta(propuesta, cpes));

        var lote = new ValidacionLote { Nombre = "Lote Test" };
        var resultados = new List<ValidacionCpeResultadoItemDto>
        {
            new("20100047218", "PROVEEDOR SAC", "01", "F001", "1234", "15/11/2026", 118m, true, "1", "Aceptado", "00", "Activo", "00", "Habido", null)
        };
        Assert.NotEmpty(excel.ExportValidacionLote(lote, resultados));
    }

    [Fact]
    public async Task MultiTenantIsolation_BlocksCrossTenantSireAndValidacionAccess()
    {
        var dbName = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var ctxA = new TenantContext();
        ctxA.SetContext(tenantA);
        await using (var dbA = new AppDbContext(options, ctxA))
        {
            var empresaA = new Empresa { Ruc = "20607652105", RazonSocial = "EMPRESA A", UsuarioSolEnc = "v1:a", ClaveSolEnc = "v1:b" };
            dbA.Empresas.Add(empresaA);
            dbA.SirePropuestas.Add(new SirePropuesta { EmpresaId = empresaA.Id, Periodo = "202611", TipoRegistro = TipoRegistroSire.RceCompras });
            dbA.ListasComprobantes.Add(new ListaComprobantes { EmpresaId = empresaA.Id, Nombre = "Lista A", Origen = "SIRE", TotalItems = 1 });
            dbA.ValidacionLotes.Add(new ValidacionLote { EmpresaId = empresaA.Id, Nombre = "Lote A", Origen = "Manual", TotalItems = 1 });
            await dbA.SaveChangesAsync();
        }

        var ctxB = new TenantContext();
        ctxB.SetContext(tenantB);
        await using (var dbB = new AppDbContext(options, ctxB))
        {
            Assert.Empty(await dbB.SirePropuestas.ToListAsync());
            Assert.Empty(await dbB.ListasComprobantes.ToListAsync());
            Assert.Empty(await dbB.ValidacionLotes.ToListAsync());
        }
    }
}
