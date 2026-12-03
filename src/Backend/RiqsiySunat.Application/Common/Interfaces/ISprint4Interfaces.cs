using RiqsiySunat.Contracts.Descargas;

namespace RiqsiySunat.Application.Common.Interfaces;

public interface IFileStorage
{
    Task SaveAsync(string storageKey, byte[] content, CancellationToken ct = default);
    Task<byte[]?> ReadAsync(string storageKey, CancellationToken ct = default);
    Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
}

public record CpeDownloadArtifact(
    string CpeKey,
    bool Exito,
    byte[]? XmlBytes,
    byte[]? CdrBytes,
    byte[]? PdfBytes,
    string? MetadataJson,
    string? MensajeError,
    bool ServicioSunatNoDisponible = false);

public interface IApiCpeDownloader
{
    Task<CpeDownloadArtifact> DescargarComprobanteAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        DescargaCpeItemInput item,
        bool incluirXml,
        bool incluirCdr,
        bool incluirPdf,
        CancellationToken ct = default);
}

public record UblLineItem(
    string? Codigo,
    string Unidad,
    decimal Cantidad,
    string Descripcion,
    decimal ValorUnitario,
    decimal PrecioUnitario,
    decimal TotalLinea);

public record UblParsedDocument(
    string TipoCodigo,
    string TipoNombre,
    string SerieNumero,
    string FechaEmision,
    string? HoraEmision,
    string Moneda,
    string EmisorRuc,
    string EmisorRazonSocial,
    string? EmisorNombreComercial,
    string? EmisorDireccion,
    string ReceptorDoc,
    string ReceptorRazonSocial,
    string? FormaPago,
    decimal OpGravadas,
    decimal OpExoneradas,
    decimal OpInafectas,
    decimal Igv,
    decimal ImporteTotal,
    string? LeyendaMonto,
    string? DigestValue,
    IReadOnlyList<UblLineItem> Items);

public interface IUblXmlToPdfConverter
{
    UblParsedDocument ParseUblXml(string xmlContent);
    (byte[] PdfBytes, string SuggestedFileName, UblParsedDocument Document) ConvertToPdf(
        string xmlContent,
        XmlToPdfOptions? options = null);
}

public interface ICreditLedgerService
{
    Task<(bool HasEnough, int SaldoActual)> CheckCreditsAsync(Guid tenantId, int requiredCredits, CancellationToken ct = default);
    Task<(bool Success, int SaldoRestante, string? Error)> ConsumeCreditsAtomicAsync(
        Guid tenantId,
        int cantidad,
        string modulo,
        string descripcion,
        Guid? empresaId = null,
        CancellationToken ct = default);
}
