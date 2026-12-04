using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Contracts.Spot;
using RiqsiySunat.Domain.Enums;

namespace RiqsiySunat.Application.Common.Interfaces;

public interface IRucLookupClient
{
    Task<(RucLookupDto? Data, string? Error)> LookupAsync(string ruc, CancellationToken ct = default);
}

public record SpotWindowResult(
    bool Exito,
    DateOnly VentanaInicio,
    DateOnly VentanaFin,
    IReadOnlyList<SpotRegistroDto> Registros,
    string? MensajeError = null);

public interface ISpotClient
{
    Task<SpotWindowResult> ConsultarVentanaAsync(
        Guid tenantId,
        string rucEmpresa,
        string usuarioSol,
        string claveSol,
        TipoSpot tipoSpot,
        string rolContribuyente,
        DateOnly inicio,
        DateOnly fin,
        CancellationToken ct = default);
}

public record ResolvedProxyConfig(
    string Server,
    string? Username,
    string? Password,
    int PoolSlotIndex);

public interface IStickyProxyResolver
{
    ResolvedProxyConfig? ResolveForRuc(string? ruc);
    int PoolSize { get; }
}
