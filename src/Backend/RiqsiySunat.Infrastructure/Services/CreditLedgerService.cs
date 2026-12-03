using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Entities;
using RiqsiySunat.Infrastructure.Persistence;

namespace RiqsiySunat.Infrastructure.Services;

/// <summary>
/// Motor atómico de créditos multi-tenant respaldado por PostgreSQL + ledger inmutable CreditoMovimientos.
/// </summary>
public class CreditLedgerService : ICreditLedgerService
{
    private readonly AppDbContext _db;

    public CreditLedgerService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<(bool HasEnough, int SaldoActual)> CheckCreditsAsync(
        Guid tenantId, int requiredCredits, CancellationToken ct = default)
    {
        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        if (tenant is null)
            return (false, 0);

        return (tenant.CreditosDisponibles >= requiredCredits, tenant.CreditosDisponibles);
    }

    public async Task<(bool Success, int SaldoRestante, string? Error)> ConsumeCreditsAtomicAsync(
        Guid tenantId,
        int cantidad,
        string modulo,
        string descripcion,
        Guid? empresaId = null,
        CancellationToken ct = default)
    {
        if (cantidad <= 0)
        {
            var (_, saldo) = await CheckCreditsAsync(tenantId, 0, ct);
            return (true, saldo, null);
        }

        // En PostgreSQL real usamos transacción explícita + UPDATE atómico con condición de saldo >= cantidad
        if (_db.Database.IsRelational())
        {
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            var rowsAffected = await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE "Tenants"
                SET "CreditosDisponibles" = "CreditosDisponibles" - {cantidad},
                    "UpdatedAt" = {DateTime.UtcNow}
                WHERE "Id" = {tenantId} AND "CreditosDisponibles" >= {cantidad}
                """, ct);

            if (rowsAffected == 0)
            {
                await tx.RollbackAsync(ct);
                var (_, saldo) = await CheckCreditsAsync(tenantId, cantidad, ct);
                return (false, saldo, $"Créditos insuficientes. Necesitas {cantidad} crédito(s) y tienes {saldo} disponibles.");
            }

            var newBalance = await _db.Tenants
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(t => t.Id == tenantId)
                .Select(t => t.CreditosDisponibles)
                .FirstAsync(ct);

            _db.CreditoMovimientos.Add(new CreditoMovimiento
            {
                TenantId = tenantId,
                Cantidad = -cantidad,
                SaldoResultante = newBalance,
                Modulo = modulo,
                Descripcion = descripcion.Length > 300 ? descripcion[..300] : descripcion,
                EmpresaId = empresaId
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (true, newBalance, null);
        }

        // Ruta para proveedor InMemory en pruebas unitarias
        var tenant = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
            return (false, 0, "Espacio de trabajo no encontrado.");

        if (tenant.CreditosDisponibles < cantidad)
            return (false, tenant.CreditosDisponibles, $"Créditos insuficientes. Necesitas {cantidad} crédito(s) y tienes {tenant.CreditosDisponibles} disponibles.");

        tenant.CreditosDisponibles -= cantidad;
        tenant.UpdatedAt = DateTime.UtcNow;

        _db.CreditoMovimientos.Add(new CreditoMovimiento
        {
            TenantId = tenantId,
            Cantidad = -cantidad,
            SaldoResultante = tenant.CreditosDisponibles,
            Modulo = modulo,
            Descripcion = descripcion.Length > 300 ? descripcion[..300] : descripcion,
            EmpresaId = empresaId
        });

        await _db.SaveChangesAsync(ct);
        return (true, tenant.CreditosDisponibles, null);
    }
}
