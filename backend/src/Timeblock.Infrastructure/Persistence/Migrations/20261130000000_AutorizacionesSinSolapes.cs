using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TimeblockDbContext))]
[Migration("20261130000000_AutorizacionesSinSolapes")]
public sealed class AutorizacionesSinSolapes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE EXTENSION IF NOT EXISTS btree_gist;

        DO $$
        BEGIN
            IF EXISTS (
                SELECT 1
                FROM "COORDINADOR_EN_PROGRAMA" a
                JOIN "COORDINADOR_EN_PROGRAMA" b
                  ON a."idCoordinador" = b."idCoordinador"
                 AND a."idPrograma" = b."idPrograma"
                 AND a."fechaInicio" < b."fechaInicio"
                 AND daterange(a."fechaInicio", a."fechaFin", '[]') &&
                     daterange(b."fechaInicio", b."fechaFin", '[]')
            ) THEN
                RAISE EXCEPTION 'Existen autorizaciones superpuestas. Revísalas antes de aplicar la migración.';
            END IF;
        END $$;

        ALTER TABLE "COORDINADOR_EN_PROGRAMA"
            ADD CONSTRAINT "EX_AUTORIZACION_SinSolapes"
            EXCLUDE USING gist (
                "idCoordinador" WITH =,
                "idPrograma" WITH =,
                daterange("fechaInicio", "fechaFin", '[]') WITH &&
            );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "COORDINADOR_EN_PROGRAMA" DROP CONSTRAINT IF EXISTS "EX_AUTORIZACION_SinSolapes";
        """);
}
