using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RiqsiySunat.Api.Security;
using RiqsiySunat.Application.Tareas;
using RiqsiySunat.Contracts.Tareas;
using RiqsiySunat.Domain.Constants;

namespace RiqsiySunat.Api.Controllers;

[ApiController]
[Route("api/v1/tareas")]
[Authorize]
public class TareasController : ControllerBase
{
    private readonly ITareasProgramadasService _tareasService;

    public TareasController(ITareasProgramadasService tareasService)
    {
        _tareasService = tareasService;
    }

    [HttpGet]
    [RequirePermission(Permissions.Tareas.Ver)]
    public async Task<IActionResult> Listar([FromQuery] Guid? empresaId, CancellationToken ct)
    {
        var list = await _tareasService.ListarAsync(empresaId, ct);
        return Ok(list);
    }

    [HttpPost]
    [RequirePermission(Permissions.Tareas.Gestionar)]
    public async Task<IActionResult> Crear([FromBody] CrearTareaProgramadaRequest request, CancellationToken ct)
    {
        var (data, error) = await _tareasService.CrearAsync(request, ct);
        if (data is null) return BadRequest(new { message = error ?? "No se pudo crear la tarea." });
        return CreatedAtAction(nameof(Listar), new { empresaId = data.EmpresaId }, data);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Tareas.Gestionar)]
    public async Task<IActionResult> Actualizar(Guid id, [FromBody] ActualizarTareaProgramadaRequest request, CancellationToken ct)
    {
        var (data, error) = await _tareasService.ActualizarAsync(id, request, ct);
        if (data is null) return BadRequest(new { message = error ?? "No se pudo actualizar la tarea." });
        return Ok(data);
    }

    [HttpPatch("{id:guid}/estado")]
    [RequirePermission(Permissions.Tareas.Gestionar)]
    public async Task<IActionResult> CambiarEstado(Guid id, [FromBody] CambiarEstadoTareaRequest request, CancellationToken ct)
    {
        var (data, error) = await _tareasService.CambiarEstadoAsync(id, request.Activa, ct);
        if (data is null) return NotFound(new { message = error ?? "Tarea no encontrada." });
        return Ok(data);
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.Tareas.Gestionar)]
    public async Task<IActionResult> Eliminar(Guid id, CancellationToken ct)
    {
        var (ok, error) = await _tareasService.EliminarAsync(id, ct);
        if (!ok) return NotFound(new { message = error ?? "Tarea no encontrada." });
        return NoContent();
    }

    [HttpPost("{id:guid}/ejecutar")]
    [RequirePermission(Permissions.Tareas.Gestionar)]
    public async Task<IActionResult> EjecutarAhora(Guid id, CancellationToken ct)
    {
        var (data, error) = await _tareasService.EjecutarAhoraAsync(id, ct);
        if (data is null) return NotFound(new { message = error ?? "Tarea no encontrada." });
        return Accepted(data);
    }
}
