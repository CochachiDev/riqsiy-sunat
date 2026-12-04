namespace RiqsiySunat.Contracts.Buzon;

public record BuzonAdjuntoDto(
    int Index,
    string CodigoArchivo,
    string NombreArchivo,
    bool Descargado);

public record BuzonMensajeDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaRuc,
    string EmpresaRazonSocial,
    string SunatMsgId,
    string? CodigoDocumento,
    string Asunto,
    string Remitente,
    string Categoria,
    bool Urgente,
    bool Leido,
    bool TieneAdjuntos,
    DateTime FechaNotificacionUtc,
    string? ResumenContenido,
    IReadOnlyList<BuzonAdjuntoDto> Adjuntos,
    DateTime SincronizadoUtc);

public record BuzonResumenDto(
    int TotalMensajes,
    int NoLeidos,
    int Urgentes,
    int ConAdjuntos,
    int CitacionesYResoluciones,
    DateTime? UltimaSincronizacionUtc);

public record SincronizarBuzonRequest(
    Guid? EmpresaId,
    bool TodasLasEmpresas = false,
    int MaxMensajes = 40);

public record SincronizarBuzonResponse(
    string JobId,
    int TotalEmpresas,
    string Mensaje);

public record MarcarLeidoRequest(bool Leido);
