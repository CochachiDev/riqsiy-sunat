namespace RiqsiySunat.Contracts.Spot;

public record SpotRegistroDto(
    string ClaveUnica,
    string TipoSpot,
    string NumeroConstancia,
    string FechaOperacion,
    string RucContraparte,
    string RazonSocialContraparte,
    string? TipoComprobante,
    string? SerieNumero,
    string? CodigoBienServicio,
    string Moneda,
    decimal MontoBase,
    decimal MontoSpot,
    string? PeriodoTributario,
    string? Estado);

public record SpotConsultaDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaRuc,
    string EmpresaRazonSocial,
    string TipoSpot,
    string RolContribuyente,
    string FechaInicio,
    string FechaFin,
    string Estado,
    int TotalVentanas,
    int TotalRegistros,
    decimal MontoTotal,
    string? MensajeError,
    DateTime? ConsultadoUtc,
    DateTime CreatedAt);

public record SpotConsultaDetailDto(
    SpotConsultaDto Consulta,
    IReadOnlyList<SpotRegistroDto> Registros);

public record ConsultarSpotRequest(
    Guid EmpresaId,
    string TipoSpot,
    string RolContribuyente,
    string FechaInicio,
    string FechaFin);

public record ConsultarSpotResponse(
    string JobId,
    SpotConsultaDto Consulta,
    string Mensaje);
