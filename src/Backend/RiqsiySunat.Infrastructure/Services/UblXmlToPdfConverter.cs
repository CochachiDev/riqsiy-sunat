using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Descargas;

namespace RiqsiySunat.Infrastructure.Services;

/// <summary>
/// Conversor local de XML UBL 2.1 (Invoice, CreditNote, DebitNote — SUNAT Perú) a PDF usando QuestPDF.
/// No consulta SUNAT ni consume créditos.
/// </summary>
public class UblXmlToPdfConverter : IUblXmlToPdfConverter
{
    static UblXmlToPdfConverter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public UblParsedDocument ParseUblXml(string xmlContent)
    {
        if (string.IsNullOrWhiteSpace(xmlContent))
            throw new InvalidOperationException("El archivo XML está vacío.");

        XDocument xdoc;
        try
        {
            xdoc = XDocument.Parse(xmlContent.Trim());
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("El archivo no tiene un formato XML UBL válido.", ex);
        }

        var root = xdoc.Root ?? throw new InvalidOperationException("El XML no contiene elemento raíz.");
        var rootName = root.Name.LocalName;

        var defaultTipo = rootName switch
        {
            "CreditNote" => "07",
            "DebitNote" => "08",
            _ => "01"
        };

        var tipoCodigo = FirstValue(root, "InvoiceTypeCode")
            ?? FirstValue(root, "CreditNoteTypeCode")
            ?? FirstValue(root, "DebitNoteTypeCode")
            ?? defaultTipo;

        var tipoNombre = tipoCodigo switch
        {
            "01" => "FACTURA ELECTRÓNICA",
            "03" => "BOLETA DE VENTA ELECTRÓNICA",
            "07" => "NOTA DE CRÉDITO ELECTRÓNICA",
            "08" => "NOTA DE DÉBITO ELECTRÓNICA",
            _ => "COMPROBANTE DE PAGO ELECTRÓNICO"
        };

        var serieNumero = FirstChildValue(root, "ID") ?? "SIN-NUMERO";
        var fechaEmision = FirstChildValue(root, "IssueDate") ?? "";
        var horaEmision = FirstChildValue(root, "IssueTime");
        var moneda = FirstChildValue(root, "DocumentCurrencyCode") ?? "PEN";

        // Emisor
        var supplier = FindDescendant(root, "AccountingSupplierParty");
        var emisorRuc = FirstValue(supplier, "ID") ?? "";
        var emisorRazon = FirstValue(supplier, "RegistrationName")
            ?? FirstValue(supplier, "Name")
            ?? "EMISOR NO ESPECIFICADO";
        var emisorComercial = FirstValue(FindDescendant(supplier, "PartyName"), "Name");
        var emisorDireccion = FirstValue(FindDescendant(supplier, "RegistrationAddress"), "Line")
            ?? FirstValue(FindDescendant(supplier, "PostalAddress"), "StreetName");

        // Receptor
        var customer = FindDescendant(root, "AccountingCustomerParty");
        var receptorDoc = FirstValue(customer, "ID") ?? "";
        var receptorRazon = FirstValue(customer, "RegistrationName")
            ?? FirstValue(customer, "Name")
            ?? "CLIENTE VARIOS";

        // Forma de pago
        var paymentTerms = root.Elements().Where(e => e.Name.LocalName == "PaymentTerms").ToList();
        var formaPago = paymentTerms
            .Select(pt => FirstChildValue(pt, "PaymentMeansID"))
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        // Leyenda (monto en letras)
        var leyenda = root.Elements()
            .Where(e => e.Name.LocalName == "Note")
            .FirstOrDefault(e => (string?)e.Attribute("languageLocaleID") == "1000")
            ?.Value?.Trim()
            ?? root.Elements().FirstOrDefault(e => e.Name.LocalName == "Note")?.Value?.Trim();

        // Hash DigestValue de la firma digital
        var digest = FindDescendant(root, "DigestValue")?.Value?.Trim();

        // Totales
        var monetary = FindDescendant(root, "LegalMonetaryTotal")
            ?? FindDescendant(root, "RequestedMonetaryTotal");
        var importeTotal = ParseDecimal(FirstChildValue(monetary, "PayableAmount"));

        decimal opGravadas = 0m;
        decimal opExoneradas = 0m;
        decimal opInafectas = 0m;
        decimal igv = 0m;

        var taxTotal = root.Elements().FirstOrDefault(e => e.Name.LocalName == "TaxTotal");
        if (taxTotal is not null)
        {
            igv = ParseDecimal(FirstChildValue(taxTotal, "TaxAmount"));
            foreach (var sub in taxTotal.Elements().Where(e => e.Name.LocalName == "TaxSubtotal"))
            {
                var taxable = ParseDecimal(FirstChildValue(sub, "TaxableAmount"));
                var taxCode = FirstValue(FindDescendant(sub, "TaxScheme"), "ID");
                if (taxCode == "1000") opGravadas += taxable;
                else if (taxCode == "9997") opExoneradas += taxable;
                else if (taxCode == "9998") opInafectas += taxable;
            }
        }

        if (opGravadas == 0 && opExoneradas == 0 && opInafectas == 0)
        {
            opGravadas = ParseDecimal(FirstChildValue(monetary, "LineExtensionAmount"));
        }

        // Líneas de detalle
        var lineElementName = rootName switch
        {
            "CreditNote" => "CreditNoteLine",
            "DebitNote" => "DebitNoteLine",
            _ => "InvoiceLine"
        };

        var items = new List<UblLineItem>();
        foreach (var line in root.Elements().Where(e => e.Name.LocalName == lineElementName))
        {
            var qtyEl = line.Elements().FirstOrDefault(e =>
                e.Name.LocalName is "InvoicedQuantity" or "CreditedQuantity" or "DebitedQuantity");
            var qty = ParseDecimal(qtyEl?.Value);
            var unit = qtyEl?.Attribute("unitCode")?.Value ?? "NIU";

            var itemEl = FindDescendant(line, "Item");
            var desc = string.Join(" ", itemEl?.Elements()
                .Where(e => e.Name.LocalName == "Description")
                .Select(e => e.Value.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s)) ?? []);
            if (string.IsNullOrWhiteSpace(desc)) desc = "Ítem sin descripción";

            var code = FirstValue(FindDescendant(itemEl, "SellersItemIdentification"), "ID");
            var valorUnit = ParseDecimal(FirstValue(FindDescendant(line, "Price"), "PriceAmount"));
            var totalLinea = ParseDecimal(FirstChildValue(line, "LineExtensionAmount"));

            decimal precioUnit = valorUnit;
            var altPrice = FindDescendant(line, "PricingReference")?
                .Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "AlternativeConditionPrice");
            if (altPrice is not null)
            {
                var p = ParseDecimal(FirstChildValue(altPrice, "PriceAmount"));
                if (p > 0) precioUnit = p;
            }

            items.Add(new UblLineItem(code, unit, qty, desc, valorUnit, precioUnit, totalLinea));
        }

        return new UblParsedDocument(
            tipoCodigo, tipoNombre, serieNumero, fechaEmision, horaEmision, moneda,
            emisorRuc, emisorRazon, emisorComercial, emisorDireccion,
            receptorDoc, receptorRazon, formaPago,
            opGravadas, opExoneradas, opInafectas, igv, importeTotal,
            leyenda, digest, items);
    }

    public (byte[] PdfBytes, string SuggestedFileName, UblParsedDocument Document) ConvertToPdf(
        string xmlContent,
        XmlToPdfOptions? options = null)
    {
        var doc = ParseUblXml(xmlContent);
        var brandHex = ValidateHexColor(options?.ColorPrimarioHex) ?? "#1D4ED8";
        var displayName = !string.IsNullOrWhiteSpace(options?.NombreComercial)
            ? options.NombreComercial!.Trim()
            : (!string.IsNullOrWhiteSpace(doc.EmisorNombreComercial) ? doc.EmisorNombreComercial : doc.EmisorRazonSocial);
        var currencyPrefix = doc.Moneda.Equals("USD", StringComparison.OrdinalIgnoreCase) ? "US$ " : "S/ ";

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#1F2937"));

                page.Header().Column(headerCol =>
                {
                    headerCol.Item().Row(row =>
                    {
                        row.RelativeItem(3).Row(left =>
                        {
                            if (options?.LogoBytes is { Length: > 0 })
                            {
                                left.ConstantItem(64).PaddingRight(12).AlignMiddle().Image(options.LogoBytes).FitArea();
                            }
                            left.RelativeItem().Column(info =>
                            {
                                info.Item().Text(displayName).FontSize(14).Bold().FontColor(brandHex);
                                if (!string.Equals(displayName, doc.EmisorRazonSocial, StringComparison.OrdinalIgnoreCase))
                                {
                                    info.Item().Text(doc.EmisorRazonSocial).FontSize(9).SemiBold().FontColor("#374151");
                                }
                                if (!string.IsNullOrWhiteSpace(doc.EmisorDireccion))
                                {
                                    info.Item().PaddingTop(2).Text(doc.EmisorDireccion).FontSize(8).FontColor("#6B7280");
                                }
                            });
                        });

                        row.ConstantItem(195).Border(1.5f).BorderColor(brandHex).CornerRadius(6).Padding(10).Column(box =>
                        {
                            box.Item().AlignCenter().Text($"R.U.C. {doc.EmisorRuc}").FontSize(10).Bold().FontColor("#111827");
                            box.Item().PaddingVertical(3).Background(brandHex).Padding(4).AlignCenter()
                                .Text(doc.TipoNombre).FontSize(8.5f).Bold().FontColor(Colors.White);
                            box.Item().AlignCenter().Text(doc.SerieNumero).FontSize(11).Bold().FontColor("#111827");
                        });
                    });

                    headerCol.Item().PaddingTop(14).Background("#F9FAFB").Border(0.75f).BorderColor("#E5E7EB").CornerRadius(6).Padding(10).Row(meta =>
                    {
                        meta.RelativeItem(3).Column(c =>
                        {
                            c.Item().Text(t =>
                            {
                                t.Span("Cliente: ").Bold().FontColor("#4B5563");
                                t.Span(doc.ReceptorRazonSocial);
                            });
                            c.Item().PaddingTop(2).Text(t =>
                            {
                                t.Span("RUC / Doc.: ").Bold().FontColor("#4B5563");
                                t.Span(doc.ReceptorDoc);
                            });
                        });

                        meta.RelativeItem(2).Column(c =>
                        {
                            c.Item().Text(t =>
                            {
                                t.Span("Fecha emisión: ").Bold().FontColor("#4B5563");
                                t.Span(string.IsNullOrWhiteSpace(doc.HoraEmision) ? doc.FechaEmision : $"{doc.FechaEmision} {doc.HoraEmision}");
                            });
                            c.Item().PaddingTop(2).Text(t =>
                            {
                                t.Span("Moneda: ").Bold().FontColor("#4B5563");
                                t.Span(doc.Moneda);
                                if (!string.IsNullOrWhiteSpace(doc.FormaPago))
                                {
                                    t.Span("   ·   Pago: ").Bold().FontColor("#4B5563");
                                    t.Span(doc.FormaPago);
                                }
                            });
                        });
                    });
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(45); // Cant
                            columns.ConstantColumn(42); // Und
                            columns.RelativeColumn(4);  // Descripción
                            columns.ConstantColumn(75); // V. Unit
                            columns.ConstantColumn(75); // Total
                        });

                        table.Header(header =>
                        {
                            static IContainer HeaderCell(IContainer c, string bg) =>
                                c.Background(bg).PaddingVertical(6).PaddingHorizontal(6);

                            header.Cell().Element(c => HeaderCell(c, brandHex)).AlignRight().Text("Cant.").FontSize(8.5f).Bold().FontColor(Colors.White);
                            header.Cell().Element(c => HeaderCell(c, brandHex)).AlignCenter().Text("Und.").FontSize(8.5f).Bold().FontColor(Colors.White);
                            header.Cell().Element(c => HeaderCell(c, brandHex)).Text("Descripción").FontSize(8.5f).Bold().FontColor(Colors.White);
                            header.Cell().Element(c => HeaderCell(c, brandHex)).AlignRight().Text("V. Unit.").FontSize(8.5f).Bold().FontColor(Colors.White);
                            header.Cell().Element(c => HeaderCell(c, brandHex)).AlignRight().Text("Subtotal").FontSize(8.5f).Bold().FontColor(Colors.White);
                        });

                        for (var i = 0; i < doc.Items.Count; i++)
                        {
                            var item = doc.Items[i];
                            var rowBg = i % 2 == 1 ? "#F9FAFB" : "#FFFFFF";

                            IContainer DataCell(IContainer c) =>
                                c.Background(rowBg).BorderBottom(0.5f).BorderColor("#E5E7EB").PaddingVertical(5).PaddingHorizontal(6);

                            table.Cell().Element(DataCell).AlignRight().Text(item.Cantidad.ToString("0.##", CultureInfo.InvariantCulture));
                            table.Cell().Element(DataCell).AlignCenter().Text(item.Unidad);
                            table.Cell().Element(DataCell).Text(string.IsNullOrWhiteSpace(item.Codigo) ? item.Descripcion : $"[{item.Codigo}] {item.Descripcion}");
                            table.Cell().Element(DataCell).AlignRight().Text($"{currencyPrefix}{item.ValorUnitario:N2}");
                            table.Cell().Element(DataCell).AlignRight().Text($"{currencyPrefix}{item.TotalLinea:N2}");
                        }
                    });

                    col.Item().PaddingTop(14).Row(bottom =>
                    {
                        bottom.RelativeItem(3).PaddingRight(16).Column(left =>
                        {
                            if (!string.IsNullOrWhiteSpace(doc.LeyendaMonto))
                            {
                                left.Item().Background("#F9FAFB").Border(0.5f).BorderColor("#E5E7EB").CornerRadius(4).Padding(8)
                                    .Text($"SON: {doc.LeyendaMonto}").FontSize(8).SemiBold().FontColor("#374151");
                            }
                            if (!string.IsNullOrWhiteSpace(doc.DigestValue))
                            {
                                left.Item().PaddingTop(6).Text($"Resumen firma digital (Hash): {doc.DigestValue}")
                                    .FontSize(7.5f).FontColor("#6B7280");
                            }
                        });

                        bottom.ConstantItem(210).Border(0.75f).BorderColor("#E5E7EB").CornerRadius(6).Padding(10).Column(totals =>
                        {
                            void TotalRow(string label, decimal amount, bool highlight = false)
                            {
                                totals.Item().PaddingVertical(2).Row(r =>
                                {
                                    r.RelativeItem().Text(label).FontSize(highlight ? 10 : 8.5f).FontColor(highlight ? brandHex : "#4B5563").SemiBold();
                                    r.ConstantItem(95).AlignRight().Text($"{currencyPrefix}{amount:N2}")
                                        .FontSize(highlight ? 10 : 8.5f).Bold().FontColor(highlight ? brandHex : "#111827");
                                });
                            }

                            if (doc.OpGravadas > 0) TotalRow("Op. Gravadas", doc.OpGravadas);
                            if (doc.OpExoneradas > 0) TotalRow("Op. Exoneradas", doc.OpExoneradas);
                            if (doc.OpInafectas > 0) TotalRow("Op. Inafectas", doc.OpInafectas);
                            TotalRow("I.G.V. (18%)", doc.Igv);
                            totals.Item().PaddingVertical(3).LineHorizontal(0.75f).LineColor("#E5E7EB");
                            TotalRow("IMPORTE TOTAL", doc.ImporteTotal, highlight: true);
                        });
                    });
                });

                page.Footer().AlignCenter().Column(foot =>
                {
                    var footerText = !string.IsNullOrWhiteSpace(options?.PiePagina)
                        ? options.PiePagina!.Trim()
                        : "Representación impresa generada desde XML UBL 2.1 · RIQSIY SUNAT";
                    foot.Item().Text(footerText).FontSize(7.5f).FontColor("#9CA3AF");
                });
            });
        }).GeneratePdf();

        var safeFileName = $"{doc.EmisorRuc}-{doc.TipoCodigo}-{doc.SerieNumero}.pdf".Replace(" ", "_");
        return (pdfBytes, safeFileName, doc);
    }

    private static string? ValidateHexColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var clean = hex.Trim();
        return Regex.IsMatch(clean, @"^#[0-9a-fA-F]{6}$") ? clean : null;
    }

    private static XElement? FindDescendant(XContainer? parent, string localName)
        => parent?.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string? FirstValue(XContainer? parent, string localName)
        => parent?.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim();

    private static string? FirstChildValue(XContainer? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim();

    private static decimal ParseDecimal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0m;
        return decimal.TryParse(raw.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var val) ? val : 0m;
    }
}
