namespace RiqsiySunat.Contracts.Tareas;

public record TareaProgramadaDto(
    Guid Id,
    Guid EmpresaId,
    string EmpresaRuc,
    string EmpresaRazonSocial,
    string Nombre,
    string TipoTarea,
    string CronExpression,
    string ZonaHoraria,
    string CanalNotificacion,
    string? DestinoNotificacion,
    bool Activa,
    string? TipoRegistroSire,
    bool SoloUrgentes,
    DateTime? UltimaEjecucionUtc,
    string? UltimoEstado,
    string? UltimoResumen,
    int TotalEjecuciones,
    DateTime CreatedAt);

public record CrearTareaProgramadaRequest(
    Guid EmpresaId,
    string Nombre,
    string TipoTarea,
    string CronExpression,
    string CanalNotificacion,
    string? DestinoNotificacion,
    bool Activa = true,
    string? TipoRegistroSire = null,
    bool SoloUrgentes = false);

public record ActualizarTareaProgramadaRequest(
    string Nombre,
    string TipoTarea,
    string CronExpression,
    string CanalNotificacion,
    string? DestinoNotificacion,
    bool Activa,
    string? TipoRegistroSire = null,
    bool SoloUrgentes = false);

public record CambiarEstadoTareaRequest(bool Activa);

public record EjecutarTareaAhoraResponse(
    Guid TareaId,
    string JobId,
    string Mensaje);
