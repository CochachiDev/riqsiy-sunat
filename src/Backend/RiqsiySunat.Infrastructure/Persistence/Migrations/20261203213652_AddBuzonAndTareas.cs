using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RiqsiySunat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBuzonAndTareas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BuzonMensajes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    SunatMsgId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CodigoDocumento = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Asunto = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Remitente = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Categoria = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Urgente = table.Column<bool>(type: "boolean", nullable: false),
                    Leido = table.Column<bool>(type: "boolean", nullable: false),
                    TieneAdjuntos = table.Column<bool>(type: "boolean", nullable: false),
                    FechaNotificacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResumenContenido = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AdjuntosJson = table.Column<string>(type: "jsonb", nullable: false),
                    RawMetadataJson = table.Column<string>(type: "jsonb", nullable: false),
                    SincronizadoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuzonMensajes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuzonMensajes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TareasProgramadas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    TipoTarea = table.Column<int>(type: "integer", nullable: false),
                    CronExpression = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ZonaHoraria = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ParametrosJson = table.Column<string>(type: "jsonb", nullable: false),
                    CanalNotificacion = table.Column<int>(type: "integer", nullable: false),
                    DestinoNotificacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Activa = table.Column<bool>(type: "boolean", nullable: false),
                    HangfireJobId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    UltimaEjecucionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UltimoEstado = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    UltimoResumen = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TotalEjecuciones = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TareasProgramadas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TareasProgramadas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BuzonMensajes_EmpresaId",
                table: "BuzonMensajes",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_BuzonMensajes_TenantId_EmpresaId_FechaNotificacionUtc",
                table: "BuzonMensajes",
                columns: new[] { "TenantId", "EmpresaId", "FechaNotificacionUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BuzonMensajes_TenantId_EmpresaId_SunatMsgId",
                table: "BuzonMensajes",
                columns: new[] { "TenantId", "EmpresaId", "SunatMsgId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TareasProgramadas_EmpresaId",
                table: "TareasProgramadas",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_TareasProgramadas_HangfireJobId",
                table: "TareasProgramadas",
                column: "HangfireJobId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TareasProgramadas_TenantId_EmpresaId_Activa",
                table: "TareasProgramadas",
                columns: new[] { "TenantId", "EmpresaId", "Activa" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BuzonMensajes");

            migrationBuilder.DropTable(
                name: "TareasProgramadas");
        }
    }
}
