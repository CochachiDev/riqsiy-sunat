using System.Globalization;
using ClosedXML.Excel;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Spot;
using RiqsiySunat.Contracts.Comprobantes;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Infrastructure.Services;

public class ExcelReportService : IExcelReportService, ISpotExcelExporter
{
    public byte[] ExportSirePropuesta(SirePropuesta propuesta, IReadOnlyList<SireComprobante> comprobantes)
    {
        using var wb = new XLWorkbook();
        var sheetName = propuesta.TipoRegistro == TipoRegistroSire.RceCompras ? "SIRE_RCE_Compras" : "SIRE_RVIE_Ventas";
        var ws = wb.Worksheets.Add(sheetName);

        string[] headers =
        [
            "CAR SUNAT", "Fecha Emisión", "Tipo CPE", "Serie", "Número",
            "RUC / Doc", "Razón Social", "Moneda", "T. Cambio",
            "Base Imponible", "IGV", "Importe Total",
            "Estado CPE SUNAT", "Estado RUC", "Condición Domicilio"
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1D4ED8");
            cell.Style.Font.FontColor = XLColor.White;
        }

        for (var r = 0; r < comprobantes.Count; r++)
        {
            var c = comprobantes[r];
            var row = r + 2;
            ws.Cell(row, 1).Value = c.CarSunat ?? "";
            ws.Cell(row, 2).Value = c.FechaEmision?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
            ws.Cell(row, 3).Value = c.TipoCpe;
            ws.Cell(row, 4).Value = c.Serie;
            ws.Cell(row, 5).Value = c.Numero;
            ws.Cell(row, 6).Value = c.RucEmisor;
            ws.Cell(row, 7).Value = c.RazonSocialEmisor;
            ws.Cell(row, 8).Value = c.Moneda;
            if (c.TipoCambio.HasValue) ws.Cell(row, 9).Value = c.TipoCambio.Value;
            ws.Cell(row, 10).Value = c.BaseImponible;
            ws.Cell(row, 11).Value = c.Igv;
            ws.Cell(row, 12).Value = c.ImporteTotal;
            ws.Cell(row, 13).Value = c.EstadoValidacionSunat ?? "Pendiente";
            ws.Cell(row, 14).Value = c.EstadoContribuyente ?? "";
            ws.Cell(row, 15).Value = c.CondicionDomicilio ?? "";

            ws.Cell(row, 9).Style.NumberFormat.Format = "0.0000";
            ws.Cell(row, 10).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";
        }

        // Fila de totales
        var totalRow = comprobantes.Count + 2;
        ws.Cell(totalRow, 9).Value = "TOTALES";
        ws.Cell(totalRow, 9).Style.Font.Bold = true;
        ws.Cell(totalRow, 10).Value = comprobantes.Sum(x => x.BaseImponible);
        ws.Cell(totalRow, 11).Value = comprobantes.Sum(x => x.Igv);
        ws.Cell(totalRow, 12).Value = comprobantes.Sum(x => x.ImporteTotal);
        for (var col = 10; col <= 12; col++)
        {
            ws.Cell(totalRow, col).Style.Font.Bold = true;
            ws.Cell(totalRow, col).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(totalRow, col).Style.Fill.BackgroundColor = XLColor.FromHtml("#EFF6FF");
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(10, 48);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportValidacionLote(ValidacionLote lote, IReadOnlyList<ValidacionCpeResultadoItemDto> resultados)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Validacion_CPE");

        string[] headers =
        [
            "RUC Emisor", "Razón Social", "Tipo CPE", "Serie", "Número",
            "Fecha Emisión", "Monto", "Estado Comprobante", "Estado RUC",
            "Condición Domicilio", "Observaciones"
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F172A");
            cell.Style.Font.FontColor = XLColor.White;
        }

        for (var r = 0; r < resultados.Count; r++)
        {
            var item = resultados[r];
            var row = r + 2;
            ws.Cell(row, 1).Value = item.RucEmisor;
            ws.Cell(row, 2).Value = item.RazonSocialEmisor ?? "";
            ws.Cell(row, 3).Value = item.TipoCpe;
            ws.Cell(row, 4).Value = item.Serie;
            ws.Cell(row, 5).Value = item.Numero;
            ws.Cell(row, 6).Value = item.FechaEmision;
            if (item.Monto.HasValue)
            {
                ws.Cell(row, 7).Value = item.Monto.Value;
                ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0.00";
            }

            var statusCell = ws.Cell(row, 8);
            statusCell.Value = item.EstadoCpDescripcion;
            if (item.EstadoCpCodigo is "1" or "3")
            {
                statusCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCFCE7");
                statusCell.Style.Font.FontColor = XLColor.FromHtml("#166534");
            }
            else
            {
                statusCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FEE2E2");
                statusCell.Style.Font.FontColor = XLColor.FromHtml("#991B1B");
            }

            ws.Cell(row, 9).Value = item.EstadoRucDescripcion ?? "";
            ws.Cell(row, 10).Value = item.CondicionDomicilioDescripcion ?? "";
            ws.Cell(row, 11).Value = item.Observaciones ?? "";
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(10, 48);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] GenerateValidacionTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Plantilla_CPE");

        string[] headers = ["RUC_EMISOR", "TIPO_CPE", "SERIE", "NUMERO", "FECHA_EMISION", "MONTO", "RAZON_SOCIAL"];
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1D4ED8");
            cell.Style.Font.FontColor = XLColor.White;
        }

        // Fila de ejemplo
        ws.Cell(2, 1).Value = "20100047218";
        ws.Cell(2, 2).Value = "01";
        ws.Cell(2, 3).Value = "F001";
        ws.Cell(2, 4).Value = "1234";
        ws.Cell(2, 5).Value = "15/11/2026";
        ws.Cell(2, 6).Value = 118.00m;
        ws.Cell(2, 6).Style.NumberFormat.Format = "0.00";
        ws.Cell(2, 7).Value = "EJEMPLO PROVEEDOR S.A.C.";

        ws.Columns().AdjustToContents(12, 36);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public IReadOnlyList<ValidarCpeItemInput> ParseValidacionExcel(Stream excelStream)
    {
        using var wb = new XLWorkbook(excelStream);
        var ws = wb.Worksheets.FirstOrDefault()
            ?? throw new InvalidOperationException("El archivo Excel no contiene hojas.");

        var range = ws.RangeUsed();
        if (range is null || range.RowCount() < 2)
            throw new InvalidOperationException("El archivo Excel no tiene filas de comprobantes para validar.");

        // Mapear columnas dinámicamente por nombre de cabecera (o por posición estándar 1..7)
        var headerRow = range.FirstRow();
        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var c = 1; c <= range.ColumnCount(); c++)
        {
            var h = headerRow.Cell(c).GetString().Trim().ToUpperInvariant()
                .Replace(" ", "_").Replace("Ó", "O").Replace("É", "E").Replace("Ú", "U").Replace("Í", "I");
            if (!string.IsNullOrWhiteSpace(h))
                colMap.TryAdd(h, c);
        }

        int FindCol(string[] aliases, int fallbackIndex)
        {
            foreach (var alias in aliases)
            {
                if (colMap.TryGetValue(alias, out var idx))
                    return idx;
            }
            return fallbackIndex;
        }

        var cRuc = FindCol(["RUC_EMISOR", "RUC", "NUM_RUC", "RUC_PROVEEDOR"], 1);
        var cTipo = FindCol(["TIPO_CPE", "TIPO", "COD_COMP", "TIPO_COMPROBANTE", "TIPO_CP"], 2);
        var cSerie = FindCol(["SERIE", "NUMERO_SERIE"], 3);
        var cNum = FindCol(["NUMERO", "NRO", "CORRELATIVO", "NRO_CP"], 4);
        var cFecha = FindCol(["FECHA_EMISION", "FECHA", "FEC_EMISION"], 5);
        var cMonto = FindCol(["MONTO", "IMPORTE_TOTAL", "IMPORTE", "TOTAL"], 6);
        var cRazon = FindCol(["RAZON_SOCIAL", "PROVEEDOR", "EMISOR"], 7);

        var items = new List<ValidarCpeItemInput>();
        var rows = range.RowsUsed().Skip(1);

        foreach (var row in rows)
        {
            var ruc = row.Cell(cRuc).GetFormattedString().Trim();
            var tipo = row.Cell(cTipo).GetFormattedString().Trim();
            var serie = row.Cell(cSerie).GetFormattedString().Trim();
            var numero = row.Cell(cNum).GetFormattedString().Trim();

            if (string.IsNullOrWhiteSpace(ruc) || string.IsNullOrWhiteSpace(serie) || string.IsNullOrWhiteSpace(numero))
                continue;

            var fechaCell = row.Cell(cFecha);
            string fechaStr;
            if (fechaCell.DataType == XLDataType.DateTime)
            {
                fechaStr = fechaCell.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            }
            else
            {
                fechaStr = fechaCell.GetFormattedString().Trim();
            }

            decimal? monto = null;
            if (cMonto <= range.ColumnCount())
            {
                var montoCell = row.Cell(cMonto);
                if (montoCell.DataType == XLDataType.Number)
                {
                    monto = Convert.ToDecimal(montoCell.GetDouble());
                }
                else
                {
                    var rawMonto = montoCell.GetFormattedString().Trim().Replace(",", "");
                    if (decimal.TryParse(rawMonto, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedMonto))
                        monto = parsedMonto;
                }
            }

            string? razon = cRazon <= range.ColumnCount()
                ? row.Cell(cRazon).GetFormattedString().Trim()
                : null;

            items.Add(new ValidarCpeItemInput(
                RucEmisor: ruc,
                TipoCpe: string.IsNullOrWhiteSpace(tipo) ? "01" : tipo.PadLeft(2, '0'),
                Serie: serie.ToUpperInvariant(),
                Numero: numero,
                FechaEmision: fechaStr,
                Monto: monto,
                RazonSocialEmisor: string.IsNullOrWhiteSpace(razon) ? null : razon));
        }

        return items;
    }

    public byte[] ExportSpotConsulta(
        SpotConsulta consulta,
        string rucEmpresa,
        string razonSocial,
        IReadOnlyList<SpotRegistroDto> registros)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"SPOT_{consulta.TipoSpot}");

        ws.Cell(1, 1).Value = $"RIQSIY SUNAT - {consulta.TipoSpot} ({consulta.RolContribuyente})";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Cell(2, 1).Value = $"Empresa: {razonSocial} (RUC {rucEmpresa}) | Rango: {consulta.FechaInicio:yyyy-MM-dd} al {consulta.FechaFin:yyyy-MM-dd}";
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#4B5563");

        string[] headers =
        [
            "Constancia / Nro", "Fecha Operación", "Periodo", "RUC Contraparte", "Razón Social Contraparte",
            "Tipo CPE", "Serie-Número", "Cód. Bien/Servicio", "Moneda", "Monto Base", "Monto SPOT", "Estado"
        ];

        const int headerRow = 4;
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1D4ED8");
            cell.Style.Font.FontColor = XLColor.White;
        }

        for (var r = 0; r < registros.Count; r++)
        {
            var item = registros[r];
            var row = headerRow + 1 + r;
            ws.Cell(row, 1).Value = item.NumeroConstancia;
            ws.Cell(row, 2).Value = item.FechaOperacion;
            ws.Cell(row, 3).Value = item.PeriodoTributario ?? string.Empty;
            ws.Cell(row, 4).Value = item.RucContraparte;
            ws.Cell(row, 5).Value = item.RazonSocialContraparte;
            ws.Cell(row, 6).Value = item.TipoComprobante ?? string.Empty;
            ws.Cell(row, 7).Value = item.SerieNumero ?? string.Empty;
            ws.Cell(row, 8).Value = item.CodigoBienServicio ?? string.Empty;
            ws.Cell(row, 9).Value = item.Moneda;
            ws.Cell(row, 10).Value = item.MontoBase;
            ws.Cell(row, 10).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 11).Value = item.MontoSpot;
            ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 12).Value = item.Estado ?? "Registrado";
        }

        var totalRow = headerRow + 1 + registros.Count;
        ws.Cell(totalRow, 10).Value = "TOTAL";
        ws.Cell(totalRow, 10).Style.Font.Bold = true;
        ws.Cell(totalRow, 11).Value = registros.Sum(x => x.MontoSpot);
        ws.Cell(totalRow, 11).Style.Font.Bold = true;
        ws.Cell(totalRow, 11).Style.NumberFormat.Format = "#,##0.00";

        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
