namespace RiqsiySunat.Domain.Enums;

public enum TenantStatus
{
    Trial = 0,
    Active = 1,
    Suspended = 2,
    Expired = 3
}

public enum TipoUsuarioSol
{
    Desconocido = 0,
    Primario = 1,
    Secundario = 2
}

public enum TipoRegistroSire
{
    RceCompras = 1,
    RvieVentas = 2
}

public enum TipoSpot
{
    Detracciones = 1,
    Percepciones = 2,
    Retenciones = 3
}

public enum EstadoJob
{
    Pendiente = 0,
    Procesando = 1,
    Completado = 2,
    Fallido = 3
}

public enum TipoTareaProgramada
{
    BuzonSol = 1,
    SirePropuesta = 2
}

public enum CanalNotificacion
{
    Ninguno = 0,
    Email = 1,
    WhatsApp = 2
}
