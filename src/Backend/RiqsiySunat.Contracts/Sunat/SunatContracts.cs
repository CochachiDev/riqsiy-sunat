namespace RiqsiySunat.Contracts.Sunat;

public record SunatJobEnqueuedResponse(
    string JobId,
    Guid EmpresaId,
    string TipoOperacion,
    string Mensaje);

public record SunatJobProgressEvent(
    Guid TenantId,
    Guid EmpresaId,
    string JobId,
    string TipoOperacion,
    string Estado,       // "en_progreso" | "completado" | "error"
    int Porcentaje,      // 0..100
    string Mensaje,
    DateTime TimestampUtc);

public record SunatSessionStatusDto(
    Guid EmpresaId,
    string Ruc,
    bool SesionActiva,
    DateTime? ExpiraEnUtc,
    int MinutosRestantes);

public record ObtenerCredencialesApiRequest(
    bool ObtenerSire = true,
    bool ObtenerValidacionCpe = true);
