using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TimeblockDbContext))]
[Migration("20261216130000_SincronizacionAnalitica")]
public sealed class SincronizacionAnalitica : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE SEQUENCE "SEQ_SINCRONIZACION_ANALITICA_VERSION" AS bigint START WITH 1;

            CREATE TABLE "SINCRONIZACION_ANALITICA" (
                "id" smallint NOT NULL PRIMARY KEY CHECK ("id" = 1),
                "estado" character varying(16) NOT NULL
                    CHECK ("estado" IN ('nunca', 'ejecutando', 'correcto', 'error')),
                "ultimoIntento" timestamp with time zone NULL,
                "ultimaActualizacion" timestamp with time zone NULL,
                "ultimaVersion" bigint NOT NULL DEFAULT 0,
                "filasUltimaCarga" bigint NOT NULL DEFAULT 0 CHECK ("filasUltimaCarga" >= 0),
                "ultimoError" text NULL
            );

            INSERT INTO "SINCRONIZACION_ANALITICA" ("id", "estado") VALUES (1, 'nunca');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "SINCRONIZACION_ANALITICA";
            DROP SEQUENCE IF EXISTS "SEQ_SINCRONIZACION_ANALITICA_VERSION";
            """);
    }
}
