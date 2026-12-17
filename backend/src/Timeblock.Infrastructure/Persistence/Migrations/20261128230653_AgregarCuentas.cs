using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarCuentas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CUENTA",
                columns: table => new
                {
                    idCuenta = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario = table.Column<string>(type: "text", nullable: false),
                    hashContrasena = table.Column<string>(type: "text", nullable: false),
                    idPersona = table.Column<Guid>(type: "uuid", nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    versionSeguridad = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CUENTA", x => x.idCuenta);
                    table.CheckConstraint("CK_CUENTA_HashNoVacio", "btrim(\"hashContrasena\") <> ''");
                    table.CheckConstraint("CK_CUENTA_UsuarioNoVacio", "btrim(\"usuario\") <> ''");
                    table.ForeignKey(
                        name: "FK_CUENTA_PERSONA_idPersona",
                        column: x => x.idPersona,
                        principalTable: "PERSONA",
                        principalColumn: "idPersona",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_CUENTA_Persona",
                table: "CUENTA",
                column: "idPersona",
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "UX_CUENTA_Usuario",
                table: "CUENTA",
                column: "usuario",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CUENTA");
        }
    }
}
