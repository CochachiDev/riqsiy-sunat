using Hangfire;
using Microsoft.Extensions.Logging;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Application.Tareas;

namespace RiqsiySunat.Infrastructure.Services;

public class HangfireRecurringTaskScheduler : IRecurringTaskScheduler
{
    private readonly IRecurringJobManager _recurringJobs;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly ILogger<HangfireRecurringTaskScheduler> _logger;

    public HangfireRecurringTaskScheduler(
        IRecurringJobManager recurringJobs,
        IBackgroundJobClient backgroundJobs,
        ILogger<HangfireRecurringTaskScheduler> logger)
    {
        _recurringJobs = recurringJobs;
        _backgroundJobs = backgroundJobs;
        _logger = logger;
    }

    public void SyncRecurringJob(
        Guid tenantId,
        Guid tareaId,
        string hangfireJobId,
        string cronExpression,
        string zonaHoraria,
        bool activa)
    {
        if (!activa)
        {
            RemoveRecurringJob(hangfireJobId);
            return;
        }

        var tz = ResolveTimeZoneSafe(zonaHoraria);
        var options = new RecurringJobOptions { TimeZone = tz };

        _recurringJobs.AddOrUpdate<ITareasProgramadasService>(
            hangfireJobId,
            "scheduled",
            service => service.EjecutarTareaProgramadaAsync(tenantId, tareaId, $"cron-{tareaId:N}", CancellationToken.None),
            cronExpression,
            options);

        _logger.LogInformation("Tarea recurrente Hangfire sincronizada: {JobId} ({Cron}, TZ={Tz})",
            hangfireJobId, cronExpression, tz.Id);
    }

    public void RemoveRecurringJob(string hangfireJobId)
    {
        if (string.IsNullOrWhiteSpace(hangfireJobId)) return;
        _recurringJobs.RemoveIfExists(hangfireJobId);
        _logger.LogInformation("Tarea recurrente Hangfire removida: {JobId}", hangfireJobId);
    }

    public string EnqueueImmediateExecution(Guid tenantId, Guid tareaId, string correlationId)
    {
        return _backgroundJobs.Enqueue<ITareasProgramadasService>(
            service => service.EjecutarTareaProgramadaAsync(tenantId, tareaId, correlationId, CancellationToken.None));
    }

    private static TimeZoneInfo ResolveTimeZoneSafe(string? tzId)
    {
        var candidates = new[] { tzId, "America/Lima", "SA Pacific Standard Time" };
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(candidate);
            }
            catch
            {
                // try next candidate
            }
        }

        return TimeZoneInfo.Utc;
    }
}
