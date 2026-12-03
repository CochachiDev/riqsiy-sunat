using Microsoft.EntityFrameworkCore;
using RiqsiySunat.Application.Common.Interfaces;
using RiqsiySunat.Domain.Common;
using RiqsiySunat.Domain.Entities;

namespace RiqsiySunat.Infrastructure.Persistence;

public class AppDbContext : DbContext, IAppDbContext
{
    private readonly ITenantContext _tenantContext;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    public DbSet<Domain.Entities.Tenant> Tenants => Set<Domain.Entities.Tenant>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Permiso> Permisos => Set<Permiso>();
    public DbSet<UsuarioRol> UsuarioRoles => Set<UsuarioRol>();
    public DbSet<RolPermiso> RolPermisos => Set<RolPermiso>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<CreditoMovimiento> CreditoMovimientos => Set<CreditoMovimiento>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Domain.Entities.Tenant>(b =>
        {
            b.HasKey(t => t.Id);
            b.Property(t => t.Nombre).HasMaxLength(150).IsRequired();
            b.Property(t => t.Slug).HasMaxLength(150).IsRequired();
            b.Property(t => t.PlanCodigo).HasMaxLength(40).IsRequired();
            b.Property(t => t.FeatureFlagsJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(t => t.Slug).IsUnique();
        });

        modelBuilder.Entity<Usuario>(b =>
        {
            b.HasKey(u => u.Id);
            b.Property(u => u.Email).HasMaxLength(150).IsRequired();
            b.Property(u => u.Nombres).HasMaxLength(100).IsRequired();
            b.Property(u => u.Apellidos).HasMaxLength(100).IsRequired();
            b.Property(u => u.PasswordHash).HasMaxLength(200).IsRequired();
            b.HasIndex(u => u.Email).IsUnique();
            b.HasIndex(u => u.TenantId);
            b.HasOne(u => u.Tenant).WithMany(t => t.Usuarios).HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<Rol>(b =>
        {
            b.HasKey(r => r.Id);
            b.Property(r => r.Nombre).HasMaxLength(80).IsRequired();
            b.HasIndex(r => new { r.TenantId, r.Nombre }).IsUnique();
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<Permiso>(b =>
        {
            b.HasKey(p => p.Id);
            b.Property(p => p.Codigo).HasMaxLength(120).IsRequired();
            b.HasIndex(p => p.Codigo).IsUnique();
        });

        modelBuilder.Entity<UsuarioRol>(b =>
        {
            b.HasKey(ur => new { ur.UsuarioId, ur.RolId });
            b.HasOne(ur => ur.Usuario).WithMany(u => u.UsuarioRoles).HasForeignKey(ur => ur.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(ur => ur.Rol).WithMany(r => r.UsuarioRoles).HasForeignKey(ur => ur.RolId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RolPermiso>(b =>
        {
            b.HasKey(rp => new { rp.RolId, rp.PermisoId });
            b.HasOne(rp => rp.Rol).WithMany(r => r.RolPermisos).HasForeignKey(rp => rp.RolId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(rp => rp.Permiso).WithMany(p => p.RolPermisos).HasForeignKey(rp => rp.PermisoId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.HasKey(rt => rt.Id);
            b.Property(rt => rt.TokenHash).HasMaxLength(128).IsRequired();
            b.HasIndex(rt => rt.TokenHash).IsUnique();
            b.HasIndex(rt => rt.UsuarioId);
            b.HasOne(rt => rt.Usuario).WithMany(u => u.RefreshTokens).HasForeignKey(rt => rt.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<Empresa>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.Ruc).HasMaxLength(11).IsRequired();
            b.Property(e => e.RazonSocial).HasMaxLength(200).IsRequired();
            b.Property(e => e.CorreoNotificacion).HasMaxLength(150);
            b.Property(e => e.UsuarioSolEnc).HasMaxLength(512).IsRequired();
            b.Property(e => e.ClaveSolEnc).HasMaxLength(512).IsRequired();
            b.Property(e => e.SireClientIdEnc).HasMaxLength(512);
            b.Property(e => e.SireClientSecretEnc).HasMaxLength(512);
            b.Property(e => e.CpeClientIdEnc).HasMaxLength(512);
            b.Property(e => e.CpeClientSecretEnc).HasMaxLength(512);
            b.HasIndex(e => new { e.TenantId, e.Ruc }).IsUnique();
            b.HasOne(e => e.Tenant).WithMany(t => t.Empresas).HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<CreditoMovimiento>(b =>
        {
            b.HasKey(m => m.Id);
            b.Property(m => m.Modulo).HasMaxLength(60).IsRequired();
            b.Property(m => m.Descripcion).HasMaxLength(300).IsRequired();
            b.HasIndex(m => new { m.TenantId, m.CreatedAt });
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<AuditLog>(b =>
        {
            b.HasKey(a => a.Id);
            b.Property(a => a.Accion).HasMaxLength(100).IsRequired();
            b.Property(a => a.Entidad).HasMaxLength(80);
            b.Property(a => a.Detalle).HasMaxLength(500);
            b.HasIndex(a => new { a.TenantId, a.CreatedAt });
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (_tenantContext.TenantId.HasValue)
        {
            foreach (var entry in ChangeTracker.Entries<ITenantEntity>())
            {
                if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
                {
                    entry.Entity.TenantId = _tenantContext.TenantId.Value;
                }
            }
        }

        return base.SaveChangesAsync(ct);
    }
}
