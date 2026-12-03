using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiqsiySunat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCpeArchivosAndJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CpeArchivos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    CpeKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    RucEmisor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TipoCpe = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Serie = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Rol = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    XmlStorageKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CdrStorageKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PdfStorageKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MetadataJson = table.Column<string>(type: "jsonb", nullable: false),
                    DescargadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CpeArchivos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CpeArchivos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProcesoJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoJob = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Origen = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OrigenId = table.Column<Guid>(type: "uuid", nullable: true),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    TotalItems = table.Column<int>(type: "integer", nullable: false),
                    Procesados = table.Column<int>(type: "integer", nullable: false),
                    Exitosos = table.Column<int>(type: "integer", nullable: false),
                    Fallidos = table.Column<int>(type: "integer", nullable: false),
                    DesdeCache = table.Column<int>(type: "integer", nullable: false),
                    ResultadoStorageKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreditosConsumidos = table.Column<int>(type: "integer", nullable: false),
                    MensajeError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DetalleJson = table.Column<string>(type: "jsonb", nullable: false),
                    CompletadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcesoJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProcesoJobs_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CpeArchivos_EmpresaId",
                table: "CpeArchivos",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_CpeArchivos_TenantId_EmpresaId_CpeKey",
                table: "CpeArchivos",
                columns: new[] { "TenantId", "EmpresaId", "CpeKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProcesoJobs_EmpresaId",
                table: "ProcesoJobs",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcesoJobs_TenantId_EmpresaId_CreatedAt",
                table: "ProcesoJobs",
                columns: new[] { "TenantId", "EmpresaId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CpeArchivos");

            migrationBuilder.DropTable(
                name: "ProcesoJobs");
        }
    }
}
