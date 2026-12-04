using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiqsiySunat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SpotConsultas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoSpot = table.Column<int>(type: "integer", nullable: false),
                    RolContribuyente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FechaInicio = table.Column<DateOnly>(type: "date", nullable: false),
                    FechaFin = table.Column<DateOnly>(type: "date", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    TotalVentanas = table.Column<int>(type: "integer", nullable: false),
                    TotalRegistros = table.Column<int>(type: "integer", nullable: false),
                    MontoTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MensajeError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DatosJson = table.Column<string>(type: "jsonb", nullable: false),
                    ConsultadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpotConsultas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpotConsultas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpotConsultas_EmpresaId",
                table: "SpotConsultas",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_SpotConsultas_TenantId_EmpresaId_TipoSpot_CreatedAt",
                table: "SpotConsultas",
                columns: new[] { "TenantId", "EmpresaId", "TipoSpot", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpotConsultas");
        }
    }
}
