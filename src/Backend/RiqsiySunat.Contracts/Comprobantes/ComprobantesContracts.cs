namespace RiqsiySunat.Contracts.Comprobantes;

public record ValidarCpeItemInput(
    string RucEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string FechaEmision, // DD/MM/YYYY o YYYY-MM-DD
    decimal? Monto,
    string? RazonSocialEmisor = null,
    Guid? SireComprobanteId = null);

public record ValidarComprobantesRequest(
    Guid EmpresaId,
    string? NombreLote,
    Guid? PropuestaId,
    Guid? ListaId,
    IReadOnlyList<ValidarCpeItemInput>? Items);

public record ValidacionCpeResultadoItemDto(
    string RucEmisor,
    string? RazonSocialEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string FechaEmision,
    decimal? Monto,
    bool ExitoConsulta,
    string EstadoCpCodigo,
    string EstadoCpDescripcion,
    string? EstadoRucCodigo,
    string? EstadoRucDescripcion,
    string? CondicionDomicilioCodigo,
    string? CondicionDomicilioDescripcion,
    string? Observaciones,
    Guid? SireComprobanteId = null);

public record ValidacionLoteDto(
    Guid Id,
    Guid EmpresaId,
    string RucEmpresa,
    string RazonSocialEmpresa,
    string Nombre,
    string Origen,
    Guid? OrigenId,
    int TotalItems,
    int Procesados,
    int Validos,
    int NoValidos,
    int ConError,
    string Estado,
    string? MensajeError,
    DateTime? CompletadoUtc,
    DateTime CreatedAt);

public record ValidacionLoteDetailDto(
    ValidacionLoteDto Lote,
    IReadOnlyList<ValidacionCpeResultadoItemDto> Resultados);
