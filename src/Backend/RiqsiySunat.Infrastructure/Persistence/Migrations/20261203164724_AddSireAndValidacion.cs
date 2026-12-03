using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiqsiySunat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSireAndValidacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ListasComprobantes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Origen = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Periodo = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    TotalItems = table.Column<int>(type: "integer", nullable: false),
                    ItemsJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListasComprobantes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ListasComprobantes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SirePropuestas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoRegistro = table.Column<int>(type: "integer", nullable: false),
                    Periodo = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    NumTicketSunat = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    NombreArchivoSunat = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    TotalRegistros = table.Column<int>(type: "integer", nullable: false),
                    TotalBaseImponible = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalIgv = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MontoTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    MensajeError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ConsultadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SirePropuestas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SirePropuestas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ValidacionLotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Origen = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OrigenId = table.Column<Guid>(type: "uuid", nullable: true),
                    TotalItems = table.Column<int>(type: "integer", nullable: false),
                    Procesados = table.Column<int>(type: "integer", nullable: false),
                    Validos = table.Column<int>(type: "integer", nullable: false),
                    NoValidos = table.Column<int>(type: "integer", nullable: false),
                    ConError = table.Column<int>(type: "integer", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    MensajeError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResultadosJson = table.Column<string>(type: "jsonb", nullable: false),
                    CompletadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ValidacionLotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ValidacionLotes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SireComprobantes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PropuestaId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    CarSunat = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    RucEmisor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RazonSocialEmisor = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    TipoCpe = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Serie = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FechaEmision = table.Column<DateOnly>(type: "date", nullable: true),
                    FechaVencimiento = table.Column<DateOnly>(type: "date", nullable: true),
                    Moneda = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    TipoCambio = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: true),
                    BaseImponible = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Igv = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ImporteTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EstadoValidacionSunat = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    EstadoContribuyente = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CondicionDomicilio = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ValidadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SireComprobantes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SireComprobantes_SirePropuestas_PropuestaId",
                        column: x => x.PropuestaId,
                        principalTable: "SirePropuestas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ListasComprobantes_EmpresaId",
                table: "ListasComprobantes",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ListasComprobantes_TenantId_EmpresaId_CreatedAt",
                table: "ListasComprobantes",
                columns: new[] { "TenantId", "EmpresaId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SireComprobantes_PropuestaId",
                table: "SireComprobantes",
                column: "PropuestaId");

            migrationBuilder.CreateIndex(
                name: "IX_SireComprobantes_TenantId_EmpresaId_RucEmisor_TipoCpe_Serie~",
                table: "SireComprobantes",
                columns: new[] { "TenantId", "EmpresaId", "RucEmisor", "TipoCpe", "Serie", "Numero" });

            migrationBuilder.CreateIndex(
                name: "IX_SireComprobantes_TenantId_PropuestaId",
                table: "SireComprobantes",
                columns: new[] { "TenantId", "PropuestaId" });

            migrationBuilder.CreateIndex(
                name: "IX_SirePropuestas_EmpresaId",
                table: "SirePropuestas",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_SirePropuestas_TenantId_EmpresaId_TipoRegistro_Periodo",
                table: "SirePropuestas",
                columns: new[] { "TenantId", "EmpresaId", "TipoRegistro", "Periodo" });

            migrationBuilder.CreateIndex(
                name: "IX_ValidacionLotes_EmpresaId",
                table: "ValidacionLotes",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ValidacionLotes_TenantId_EmpresaId_CreatedAt",
                table: "ValidacionLotes",
                columns: new[] { "TenantId", "EmpresaId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ListasComprobantes");

            migrationBuilder.DropTable(
                name: "SireComprobantes");

            migrationBuilder.DropTable(
                name: "ValidacionLotes");

            migrationBuilder.DropTable(
                name: "SirePropuestas");
        }
    }
}
