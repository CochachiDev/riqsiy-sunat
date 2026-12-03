namespace RiqsiySunat.Contracts.Descargas;

public record DescargaCpeItemInput(
    string RucEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string Rol = "2", // "2" = Compras recibidas, "1" = Ventas emitidas
    string? RazonSocialEmisor = null);

public record SolicitarDescargaMasivaRequest(
    Guid EmpresaId,
    string? NombreJob,
    Guid? PropuestaId,
    Guid? ListaId,
    IReadOnlyList<DescargaCpeItemInput>? Items,
    bool IncluirXml = true,
    bool IncluirCdr = true,
    bool IncluirPdf = true,
    string Rol = "2");

public record DescargaCpeItemStatusDto(
    string CpeKey,
    string RucEmisor,
    string? RazonSocialEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string Rol,
    bool Exito,
    bool DesdeCache,
    bool TieneXml,
    bool TieneCdr,
    bool TienePdf,
    string? MensajeError,
    Guid? CpeArchivoId = null);

public record ProcesoJobDto(
    Guid Id,
    Guid EmpresaId,
    string RucEmpresa,
    string RazonSocialEmpresa,
    string TipoJob,
    string Nombre,
    string Origen,
    Guid? OrigenId,
    string Estado,
    int TotalItems,
    int Procesados,
    int Exitosos,
    int Fallidos,
    int DesdeCache,
    bool TieneZipDisponible,
    int CreditosConsumidos,
    string? MensajeError,
    DateTime? CompletadoUtc,
    DateTime CreatedAt);

public record ProcesoJobDetailDto(
    ProcesoJobDto Job,
    IReadOnlyList<DescargaCpeItemStatusDto> Items);

public record CpeArchivoDto(
    Guid Id,
    Guid EmpresaId,
    string CpeKey,
    string RucEmisor,
    string TipoCpe,
    string Serie,
    string Numero,
    string Rol,
    bool TieneXml,
    bool TieneCdr,
    bool TienePdf,
    DateTime DescargadoUtc);

public record XmlToPdfOptions(
    string? ColorPrimarioHex = "#1D4ED8",
    string? NombreComercial = null,
    string? PiePagina = null,
    byte[]? LogoBytes = null);
