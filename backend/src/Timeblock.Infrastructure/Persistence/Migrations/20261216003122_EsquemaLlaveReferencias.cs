using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EsquemaLlaveReferencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "ESQUEMA_LLAVE",
                comment: "R16: clave candidata del esquema universal (§6.6). Se conserva para la pérdida nula de unión de la descomposición formal; ningún caso de uso la alimenta (docs/revisiones/esquema-llave-m6.md).");

            migrationBuilder.CreateIndex(
                name: "IX_ESQUEMA_LLAVE_idRevision",
                table: "ESQUEMA_LLAVE",
                column: "idRevision");

            migrationBuilder.CreateIndex(
                name: "IX_ESQUEMA_LLAVE_idSolicitud",
                table: "ESQUEMA_LLAVE",
                column: "idSolicitud");

            migrationBuilder.CreateIndex(
                name: "IX_ESQUEMA_LLAVE_idValidacion",
                table: "ESQUEMA_LLAVE",
                column: "idValidacion");

            migrationBuilder.AddForeignKey(
                name: "FK_ESQUEMA_LLAVE_REVISION_idRevision",
                table: "ESQUEMA_LLAVE",
                column: "idRevision",
                principalTable: "REVISION",
                principalColumn: "idRevision",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ESQUEMA_LLAVE_SOLICITUD_CAMBIO_idSolicitud",
                table: "ESQUEMA_LLAVE",
                column: "idSolicitud",
                principalTable: "SOLICITUD_CAMBIO",
                principalColumn: "idSolicitud",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ESQUEMA_LLAVE_VALIDACION_idValidacion",
                table: "ESQUEMA_LLAVE",
                column: "idValidacion",
                principalTable: "VALIDACION",
                principalColumn: "idValidacion",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ESQUEMA_LLAVE_REVISION_idRevision",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.DropForeignKey(
                name: "FK_ESQUEMA_LLAVE_SOLICITUD_CAMBIO_idSolicitud",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.DropForeignKey(
                name: "FK_ESQUEMA_LLAVE_VALIDACION_idValidacion",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.DropIndex(
                name: "IX_ESQUEMA_LLAVE_idRevision",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.DropIndex(
                name: "IX_ESQUEMA_LLAVE_idSolicitud",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.DropIndex(
                name: "IX_ESQUEMA_LLAVE_idValidacion",
                table: "ESQUEMA_LLAVE");

            migrationBuilder.AlterTable(
                name: "ESQUEMA_LLAVE",
                oldComment: "R16: clave candidata del esquema universal (§6.6). Se conserva para la pérdida nula de unión de la descomposición formal; ningún caso de uso la alimenta (docs/revisiones/esquema-llave-m6.md).");
        }
    }
}
