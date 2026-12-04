using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiqsiySunat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanesSuscripcion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxComprobantesPorLote",
                table: "Tenants",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.AddColumn<int>(
                name: "MaxEmpresas",
                table: "Tenants",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<int>(
                name: "MaxTareasProgramadas",
                table: "Tenants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MaxUsuarios",
                table: "Tenants",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubscriptionEndsAtUtc",
                table: "Tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlanesSuscripcion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PrecioMensualSoles = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    DuracionDias = table.Column<int>(type: "integer", nullable: false),
                    MaxEmpresas = table.Column<int>(type: "integer", nullable: false),
                    MaxUsuarios = table.Column<int>(type: "integer", nullable: false),
                    MaxTareasProgramadas = table.Column<int>(type: "integer", nullable: false),
                    MaxComprobantesPorLote = table.Column<int>(type: "integer", nullable: false),
                    CreditosMensuales = table.Column<int>(type: "integer", nullable: false),
                    FeatureFlagsJson = table.Column<string>(type: "jsonb", nullable: false),
                    EsPublico = table.Column<bool>(type: "boolean", nullable: false),
                    Destacado = table.Column<bool>(type: "boolean", nullable: false),
                    Orden = table.Column<int>(type: "integer", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanesSuscripcion", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlataformaConfigs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistroPublicoHabilitado = table.Column<bool>(type: "boolean", nullable: false),
                    DiasTrial = table.Column<int>(type: "integer", nullable: false),
                    WhatsappVentas = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    NombreContactoVentas = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    InstruccionesPago = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlataformaConfigs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SuscripcionPagos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanCodigo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    MontoSoles = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    MetodoPago = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReferenciaOperacion = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Meses = table.Column<int>(type: "integer", nullable: false),
                    CreditosOtorgados = table.Column<int>(type: "integer", nullable: false),
                    Notas = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RegistradoPorUsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SuscripcionPagos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SuscripcionPagos_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrialRucRegistros",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Ruc = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistradoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrialRucRegistros", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlanesSuscripcion_Codigo",
                table: "PlanesSuscripcion",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionPagos_TenantId_CreatedAt",
                table: "SuscripcionPagos",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TrialRucRegistros_Ruc",
                table: "TrialRucRegistros",
                column: "Ruc",
                unique: true);

            // Backfill seguro para tenants existentes:
            // - Si pertenece a un PlatformAdmin, asignar cuotas Corporativo (Active sin vencimiento)
            // - Si estaba en Trial sin fecha fin, otorgar 15 días desde hoy
            migrationBuilder.Sql("""
                UPDATE "Tenants"
                SET "PlanCodigo" = 'CORPORATIVO',
                    "Estado" = 1,
                    "MaxEmpresas" = 200,
                    "MaxUsuarios" = 25,
                    "MaxTareasProgramadas" = 100,
                    "MaxComprobantesPorLote" = 5000,
                    "SubscriptionEndsAtUtc" = NULL
                WHERE "Id" IN (SELECT DISTINCT "TenantId" FROM "Usuarios" WHERE "IsPlatformAdmin" = true);

                UPDATE "Tenants"
                SET "SubscriptionEndsAtUtc" = NOW() + INTERVAL '15 days'
                WHERE "Estado" = 0 AND "SubscriptionEndsAtUtc" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlanesSuscripcion");

            migrationBuilder.DropTable(
                name: "PlataformaConfigs");

            migrationBuilder.DropTable(
                name: "SuscripcionPagos");

            migrationBuilder.DropTable(
                name: "TrialRucRegistros");

            migrationBuilder.DropColumn(
                name: "MaxComprobantesPorLote",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MaxEmpresas",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MaxTareasProgramadas",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "MaxUsuarios",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SubscriptionEndsAtUtc",
                table: "Tenants");
        }
    }
}
