namespace RiqsiySunat.Contracts.Sire;

public record ConsultarSirePropuestaRequest(
    Guid EmpresaId,
    string TipoRegistro, // "RceCompras" | "RvieVentas"
    string Periodo);     // "YYYYMM"

public record SirePropuestaDto(
    Guid Id,
    Guid EmpresaId,
    string RucEmpresa,
    string RazonSocialEmpresa,
    string TipoRegistro,
    string Periodo,
    string? NumTicketSunat,
    int TotalRegistros,
    decimal TotalBaseImponible,
    decimal TotalIgv,
    decimal MontoTotal,
    string Estado,
    string? MensajeError,
    DateTime? ConsultadoUtc,
    DateTime CreatedAt);

public record SireComprobanteDto(
    Guid Id,
    Guid PropuestaId,
    string? CarSunat,
    string RucEmisor,
    string RazonSocialEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string? FechaEmision,
    string Moneda,
    decimal? TipoCambio,
    decimal BaseImponible,
    decimal Igv,
    decimal ImporteTotal,
    string? EstadoValidacionSunat,
    string? EstadoContribuyente,
    string? CondicionDomicilio,
    DateTime? ValidadoUtc);

public record SireComprobantesPageDto(
    SirePropuestaDto Propuesta,
    int TotalFiltrados,
    decimal SumaBaseFiltrada,
    decimal SumaIgvFiltrado,
    decimal SumaTotalFiltrado,
    IReadOnlyList<SireComprobanteDto> Items);

public record ComprobanteListaItemDto(
    string RucEmisor,
    string? RazonSocialEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string FechaEmision, // YYYY-MM-DD o DD/MM/YYYY
    decimal ImporteTotal,
    string? Moneda = "PEN");

public record CrearListaComprobantesRequest(
    Guid EmpresaId,
    string Nombre,
    string Origen,
    string? Periodo,
    Guid? PropuestaId,
    IReadOnlyList<Guid>? ComprobanteIds,
    IReadOnlyList<ComprobanteListaItemDto>? Items);

public record ListaComprobantesDto(
    Guid Id,
    Guid EmpresaId,
    string Nombre,
    string Origen,
    string? Periodo,
    int TotalItems,
    DateTime CreatedAt,
    IReadOnlyList<ComprobanteListaItemDto>? Items = null);
