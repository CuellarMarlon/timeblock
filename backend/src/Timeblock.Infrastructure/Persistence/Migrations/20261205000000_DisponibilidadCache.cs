using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TimeblockDbContext))]
[Migration("20261205000000_DisponibilidadCache")]
public sealed class DisponibilidadCache : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "DISPONIBILIDAD_VERSION" (id integer PRIMARY KEY CHECK (id = 1), version bigint NOT NULL);
        INSERT INTO "DISPONIBILIDAD_VERSION" (id, version) VALUES (1, 0);
        CREATE FUNCTION timeblock_invalidar_disponibilidad() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            UPDATE "DISPONIBILIDAD_VERSION" SET version = version + 1 WHERE id = 1;
            RETURN NULL;
        END $$;
        CREATE TRIGGER "TR_Disponibilidad_Aula" AFTER INSERT OR UPDATE OR DELETE ON "AULA"
            FOR EACH STATEMENT EXECUTE FUNCTION timeblock_invalidar_disponibilidad();
        CREATE TRIGGER "TR_Disponibilidad_Horario" AFTER INSERT OR UPDATE OR DELETE ON "HORARIO"
            FOR EACH STATEMENT EXECUTE FUNCTION timeblock_invalidar_disponibilidad();
        CREATE TRIGGER "TR_Disponibilidad_Imparticion" AFTER INSERT OR UPDATE OR DELETE ON "BLOQUE_EN_HORARIO"
            FOR EACH STATEMENT EXECUTE FUNCTION timeblock_invalidar_disponibilidad();
        CREATE TRIGGER "TR_Disponibilidad_Programa" AFTER INSERT OR UPDATE OR DELETE ON "PROGRAMA_ACADEMICO"
            FOR EACH STATEMENT EXECUTE FUNCTION timeblock_invalidar_disponibilidad();
        CREATE INDEX "IX_BLOQUE_EN_HORARIO_Disponibilidad"
            ON "BLOQUE_EN_HORARIO" (fecha, "horaInicio", "horaFin", "idAula", "idHorario")
            WHERE "idAula" IS NOT NULL AND "horaInicio" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX "IX_BLOQUE_EN_HORARIO_Disponibilidad";
        DROP TRIGGER "TR_Disponibilidad_Programa" ON "PROGRAMA_ACADEMICO";
        DROP TRIGGER "TR_Disponibilidad_Imparticion" ON "BLOQUE_EN_HORARIO";
        DROP TRIGGER "TR_Disponibilidad_Horario" ON "HORARIO";
        DROP TRIGGER "TR_Disponibilidad_Aula" ON "AULA";
        DROP FUNCTION timeblock_invalidar_disponibilidad();
        DROP TABLE "DISPONIBILIDAD_VERSION";
        """);
}
