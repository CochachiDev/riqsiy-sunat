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
    public DbSet<SirePropuesta> SirePropuestas => Set<SirePropuesta>();
    public DbSet<SireComprobante> SireComprobantes => Set<SireComprobante>();
    public DbSet<ListaComprobantes> ListasComprobantes => Set<ListaComprobantes>();
    public DbSet<ValidacionLote> ValidacionLotes => Set<ValidacionLote>();
    public DbSet<ProcesoJob> ProcesoJobs => Set<ProcesoJob>();
    public DbSet<CpeArchivo> CpeArchivos => Set<CpeArchivo>();
    public DbSet<BuzonMensaje> BuzonMensajes => Set<BuzonMensaje>();
    public DbSet<TareaProgramada> TareasProgramadas => Set<TareaProgramada>();
    public DbSet<SpotConsulta> SpotConsultas => Set<SpotConsulta>();
    public DbSet<PlanSuscripcion> PlanesSuscripcion => Set<PlanSuscripcion>();
    public DbSet<SuscripcionPago> SuscripcionPagos => Set<SuscripcionPago>();
    public DbSet<PlataformaConfig> PlataformaConfigs => Set<PlataformaConfig>();
    public DbSet<TrialRucRegistro> TrialRucRegistros => Set<TrialRucRegistro>();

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

        modelBuilder.Entity<SirePropuesta>(b =>
        {
            b.HasKey(p => p.Id);
            b.Property(p => p.Periodo).HasMaxLength(6).IsRequired();
            b.Property(p => p.NumTicketSunat).HasMaxLength(80);
            b.Property(p => p.NombreArchivoSunat).HasMaxLength(250);
            b.Property(p => p.MensajeError).HasMaxLength(500);
            b.Property(p => p.TotalBaseImponible).HasPrecision(18, 2);
            b.Property(p => p.TotalIgv).HasPrecision(18, 2);
            b.Property(p => p.MontoTotal).HasPrecision(18, 2);
            b.HasIndex(p => new { p.TenantId, p.EmpresaId, p.TipoRegistro, p.Periodo });
            b.HasOne(p => p.Empresa).WithMany().HasForeignKey(p => p.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<SireComprobante>(b =>
        {
            b.HasKey(c => c.Id);
            b.Property(c => c.CarSunat).HasMaxLength(60);
            b.Property(c => c.RucEmisor).HasMaxLength(20).IsRequired();
            b.Property(c => c.RazonSocialEmisor).HasMaxLength(250).IsRequired();
            b.Property(c => c.TipoCpe).HasMaxLength(4).IsRequired();
            b.Property(c => c.Serie).HasMaxLength(15).IsRequired();
            b.Property(c => c.Numero).HasMaxLength(20).IsRequired();
            b.Property(c => c.Moneda).HasMaxLength(5).IsRequired();
            b.Property(c => c.TipoCambio).HasPrecision(10, 4);
            b.Property(c => c.BaseImponible).HasPrecision(18, 2);
            b.Property(c => c.Igv).HasPrecision(18, 2);
            b.Property(c => c.ImporteTotal).HasPrecision(18, 2);
            b.Property(c => c.EstadoValidacionSunat).HasMaxLength(60);
            b.Property(c => c.EstadoContribuyente).HasMaxLength(60);
            b.Property(c => c.CondicionDomicilio).HasMaxLength(60);
            b.Property(c => c.MetadataJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(c => new { c.TenantId, c.PropuestaId });
            b.HasIndex(c => new { c.TenantId, c.EmpresaId, c.RucEmisor, c.TipoCpe, c.Serie, c.Numero });
            b.HasOne(c => c.Propuesta).WithMany(p => p.Comprobantes).HasForeignKey(c => c.PropuestaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<ListaComprobantes>(b =>
        {
            b.HasKey(l => l.Id);
            b.Property(l => l.Nombre).HasMaxLength(150).IsRequired();
            b.Property(l => l.Origen).HasMaxLength(40).IsRequired();
            b.Property(l => l.Periodo).HasMaxLength(6);
            b.Property(l => l.ItemsJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(l => new { l.TenantId, l.EmpresaId, l.CreatedAt });
            b.HasOne(l => l.Empresa).WithMany().HasForeignKey(l => l.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<ValidacionLote>(b =>
        {
            b.HasKey(v => v.Id);
            b.Property(v => v.Nombre).HasMaxLength(150).IsRequired();
            b.Property(v => v.Origen).HasMaxLength(40).IsRequired();
            b.Property(v => v.MensajeError).HasMaxLength(500);
            b.Property(v => v.ResultadosJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(v => new { v.TenantId, v.EmpresaId, v.CreatedAt });
            b.HasOne(v => v.Empresa).WithMany().HasForeignKey(v => v.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<ProcesoJob>(b =>
        {
            b.HasKey(j => j.Id);
            b.Property(j => j.TipoJob).HasMaxLength(50).IsRequired();
            b.Property(j => j.Nombre).HasMaxLength(150).IsRequired();
            b.Property(j => j.Origen).HasMaxLength(40).IsRequired();
            b.Property(j => j.ResultadoStorageKey).HasMaxLength(300);
            b.Property(j => j.MensajeError).HasMaxLength(500);
            b.Property(j => j.DetalleJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(j => new { j.TenantId, j.EmpresaId, j.CreatedAt });
            b.HasOne(j => j.Empresa).WithMany().HasForeignKey(j => j.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<CpeArchivo>(b =>
        {
            b.HasKey(a => a.Id);
            b.Property(a => a.CpeKey).HasMaxLength(80).IsRequired();
            b.Property(a => a.RucEmisor).HasMaxLength(20).IsRequired();
            b.Property(a => a.TipoCpe).HasMaxLength(4).IsRequired();
            b.Property(a => a.Serie).HasMaxLength(15).IsRequired();
            b.Property(a => a.Numero).HasMaxLength(20).IsRequired();
            b.Property(a => a.Rol).HasMaxLength(2).IsRequired();
            b.Property(a => a.XmlStorageKey).HasMaxLength(300);
            b.Property(a => a.CdrStorageKey).HasMaxLength(300);
            b.Property(a => a.PdfStorageKey).HasMaxLength(300);
            b.Property(a => a.MetadataJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(a => new { a.TenantId, a.EmpresaId, a.CpeKey }).IsUnique();
            b.HasOne(a => a.Empresa).WithMany().HasForeignKey(a => a.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<BuzonMensaje>(b =>
        {
            b.HasKey(m => m.Id);
            b.Property(m => m.SunatMsgId).HasMaxLength(80).IsRequired();
            b.Property(m => m.CodigoDocumento).HasMaxLength(80);
            b.Property(m => m.Asunto).HasMaxLength(400).IsRequired();
            b.Property(m => m.Remitente).HasMaxLength(150).IsRequired();
            b.Property(m => m.Categoria).HasMaxLength(60).IsRequired();
            b.Property(m => m.ResumenContenido).HasMaxLength(4000);
            b.Property(m => m.AdjuntosJson).HasColumnType("jsonb").IsRequired();
            b.Property(m => m.RawMetadataJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(m => new { m.TenantId, m.EmpresaId, m.SunatMsgId }).IsUnique();
            b.HasIndex(m => new { m.TenantId, m.EmpresaId, m.FechaNotificacionUtc });
            b.HasOne(m => m.Empresa).WithMany().HasForeignKey(m => m.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<TareaProgramada>(b =>
        {
            b.HasKey(t => t.Id);
            b.Property(t => t.Nombre).HasMaxLength(150).IsRequired();
            b.Property(t => t.CronExpression).HasMaxLength(80).IsRequired();
            b.Property(t => t.ZonaHoraria).HasMaxLength(60).IsRequired();
            b.Property(t => t.ParametrosJson).HasColumnType("jsonb").IsRequired();
            b.Property(t => t.DestinoNotificacion).HasMaxLength(200);
            b.Property(t => t.HangfireJobId).HasMaxLength(120).IsRequired();
            b.Property(t => t.UltimoEstado).HasMaxLength(40);
            b.Property(t => t.UltimoResumen).HasMaxLength(500);
            b.HasIndex(t => new { t.TenantId, t.EmpresaId, t.Activa });
            b.HasIndex(t => t.HangfireJobId).IsUnique();
            b.HasOne(t => t.Empresa).WithMany().HasForeignKey(t => t.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<SpotConsulta>(b =>
        {
            b.HasKey(s => s.Id);
            b.Property(s => s.RolContribuyente).HasMaxLength(20).IsRequired();
            b.Property(s => s.MontoTotal).HasPrecision(18, 2);
            b.Property(s => s.MensajeError).HasMaxLength(500);
            b.Property(s => s.DatosJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(s => new { s.TenantId, s.EmpresaId, s.TipoSpot, s.CreatedAt });
            b.HasOne(s => s.Empresa).WithMany().HasForeignKey(s => s.EmpresaId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<PlanSuscripcion>(b =>
        {
            b.HasKey(p => p.Id);
            b.Property(p => p.Codigo).HasMaxLength(40).IsRequired();
            b.Property(p => p.Nombre).HasMaxLength(100).IsRequired();
            b.Property(p => p.Descripcion).HasMaxLength(300).IsRequired();
            b.Property(p => p.PrecioMensualSoles).HasPrecision(10, 2);
            b.Property(p => p.FeatureFlagsJson).HasColumnType("jsonb").IsRequired();
            b.HasIndex(p => p.Codigo).IsUnique();
        });

        modelBuilder.Entity<SuscripcionPago>(b =>
        {
            b.HasKey(p => p.Id);
            b.Property(p => p.PlanCodigo).HasMaxLength(40).IsRequired();
            b.Property(p => p.MontoSoles).HasPrecision(10, 2);
            b.Property(p => p.MetodoPago).HasMaxLength(40).IsRequired();
            b.Property(p => p.ReferenciaOperacion).HasMaxLength(120);
            b.Property(p => p.Notas).HasMaxLength(300);
            b.HasIndex(p => new { p.TenantId, p.CreatedAt });
            b.HasOne(p => p.Tenant).WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Cascade);
            b.HasQueryFilter(e => _tenantContext.TenantId == null || e.TenantId == _tenantContext.TenantId);
        });

        modelBuilder.Entity<PlataformaConfig>(b =>
        {
            b.HasKey(c => c.Id);
            b.Property(c => c.WhatsappVentas).HasMaxLength(40).IsRequired();
            b.Property(c => c.NombreContactoVentas).HasMaxLength(100).IsRequired();
            b.Property(c => c.InstruccionesPago).HasMaxLength(600).IsRequired();
        });

        modelBuilder.Entity<TrialRucRegistro>(b =>
        {
            b.HasKey(r => r.Id);
            b.Property(r => r.Ruc).HasMaxLength(11).IsRequired();
            b.HasIndex(r => r.Ruc).IsUnique();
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
