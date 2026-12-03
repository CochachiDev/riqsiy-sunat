using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Contracts.Descargas;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/xml-pdf")]
[EnableRateLimiting("general-limit")]
public class XmlPdfController(IUblXmlToPdfConverter converter) : ControllerBase
{
    private const long MaxUploadBytes = 5 * 1024 * 1024; // 5 MB

    [HttpPost("inspeccionar")]
    [RequirePermission(Permissions.Comprobantes.ConvertirPdf)]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> InspeccionarXml(IFormFile? xmlFile, CancellationToken ct)
    {
        if (xmlFile is null || xmlFile.Length == 0)
            return BadRequest(new { error = "Debes seleccionar un archivo XML UBL 2.1." });

        var xmlText = await ReadXmlTextAsync(xmlFile, ct);
        try
        {
            var doc = converter.ParseUblXml(xmlText);
            return Ok(doc);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("convertir")]
    [RequirePermission(Permissions.Comprobantes.ConvertirPdf)]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> ConvertirXmlAPdf(
        IFormFile? xmlFile,
        IFormFile? logoFile,
        [FromForm] string? colorPrimarioHex,
        [FromForm] string? nombreComercial,
        [FromForm] string? piePagina,
        CancellationToken ct)
    {
        if (xmlFile is null || xmlFile.Length == 0)
            return BadRequest(new { error = "Debes seleccionar un archivo XML UBL 2.1." });

        byte[]? logoBytes = null;
        if (logoFile is { Length: > 0 })
        {
            if (logoFile.Length > 2 * 1024 * 1024)
                return BadRequest(new { error = "El logotipo no debe superar 2 MB." });

            await using var ms = new MemoryStream();
            await logoFile.CopyToAsync(ms, ct);
            logoBytes = ms.ToArray();
        }

        var xmlText = await ReadXmlTextAsync(xmlFile, ct);
        try
        {
            var options = new XmlToPdfOptions(colorPrimarioHex, nombreComercial, piePagina, logoBytes);
            var (pdfBytes, fileName, _) = converter.ConvertToPdf(xmlText, options);
            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private static async Task<string> ReadXmlTextAsync(IFormFile file, CancellationToken ct)
    {
        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
