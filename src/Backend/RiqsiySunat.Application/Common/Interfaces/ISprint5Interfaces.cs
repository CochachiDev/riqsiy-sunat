namespace RiqsiySunat.Application.Common.Interfaces;

public record BuzonAdjuntoRaw(
    string CodigoArchivo,
    string NombreArchivo,
    string? UrlDescarga,
    byte[]? ContenidoBytes = null);

public record BuzonMensajeRaw(
    string SunatMsgId,
    string? CodigoDocumento,
    string Asunto,
    string Remitente,
    DateTime FechaNotificacionUtc,
    bool LeidoEnSunat,
    string? ResumenContenido,
    IReadOnlyList<BuzonAdjuntoRaw> Adjuntos,
    string RawJson);

public record BuzonSyncResult(
    bool Exito,
    IReadOnlyList<BuzonMensajeRaw> Mensajes,
    string? MensajeError = null);

public interface IBuzonSolClient
{
    Task<BuzonSyncResult> SincronizarMensajesAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        int maxMensajes = 40,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default);

    Task<(byte[]? Bytes, string? FileName, string? Error)> DescargarAdjuntoAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        string sunatMsgId,
        string codigoArchivo,
        string? urlDescarga,
        CancellationToken ct = default);
}

public interface INotificationSender
{
    Task<(bool Sent, string? InfoOrError)> SendEmailAsync(
        string toEmail,
        string subject,
        string htmlBody,
        CancellationToken ct = default);

    Task<(bool Sent, string? InfoOrError)> SendWhatsAppAsync(
        string destination,
        string title,
        string message,
        string? rucEmpresa = null,
        CancellationToken ct = default);
}

public interface IRecurringTaskScheduler
{
    void SyncRecurringJob(Guid tenantId, Guid tareaId, string hangfireJobId, string cronExpression, string zonaHoraria, bool activa);
    void RemoveRecurringJob(string hangfireJobId);
    string EnqueueImmediateExecution(Guid tenantId, Guid tareaId, string correlationId);
}
