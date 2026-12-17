using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParametrosGeneracionSemestral : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cantTotalBloques",
                table: "HORARIO",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_HORARIO_CantidadImparticiones",
                table: "HORARIO",
                sql: "\"cantTotalBloques\" IS NULL OR \"cantTotalBloques\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HORARIO_CantidadImparticiones",
                table: "HORARIO");

            migrationBuilder.DropColumn(
                name: "cantTotalBloques",
                table: "HORARIO");
        }
    }
}
