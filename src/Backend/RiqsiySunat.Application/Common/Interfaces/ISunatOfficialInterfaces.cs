using RiqsiySunat.Contracts.Comprobantes;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Common.Interfaces;

public record ParsedSireRow(
    string? CarSunat,
    string RucEmisor,
    string RazonSocialEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    DateOnly? FechaEmision,
    DateOnly? FechaVencimiento,
    string Moneda,
    decimal? TipoCambio,
    decimal BaseImponible,
    decimal Igv,
    decimal ImporteTotal,
    string MetadataJson);

public record SirePropuestaDownloadResult(
    string? NumTicketSunat,
    string? NombreArchivoSunat,
    IReadOnlyList<ParsedSireRow> Filas);

public interface ISunatOAuthClient
{
    Task<string> GetSireAccessTokenAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        string clientId,
        string clientSecret,
        bool forceRefresh = false,
        CancellationToken ct = default);

    Task<string> GetCpeAccessTokenAsync(
        Guid tenantId,
        string ruc,
        string clientId,
        string clientSecret,
        bool forceRefresh = false,
        CancellationToken ct = default);

    Task InvalidateOAuthTokenAsync(Guid tenantId, string scopeKey, string ruc, CancellationToken ct = default);
}

public interface ISireApiClient
{
    Task<SirePropuestaDownloadResult> ConsultarPropuestaAsync(
        Guid tenantId,
        string ruc,
        string usuarioSol,
        string claveSol,
        string sireClientId,
        string sireClientSecret,
        TipoRegistroSire tipoRegistro,
        string periodo,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);
}

public interface IValidacionCpeApiClient
{
    Task<IReadOnlyList<ValidacionCpeResultadoItemDto>> ValidarLoteAsync(
        Guid tenantId,
        string rucConsulta,
        string cpeClientId,
        string cpeClientSecret,
        IReadOnlyList<ValidarCpeItemInput> items,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);
}

public interface IExcelReportService
{
    byte[] ExportSirePropuesta(SirePropuesta propuesta, IReadOnlyList<SireComprobante> comprobantes);
    byte[] ExportValidacionLote(ValidacionLote lote, IReadOnlyList<ValidacionCpeResultadoItemDto> resultados);
    byte[] GenerateValidacionTemplate();
    IReadOnlyList<ValidarCpeItemInput> ParseValidacionExcel(Stream excelStream);
}
