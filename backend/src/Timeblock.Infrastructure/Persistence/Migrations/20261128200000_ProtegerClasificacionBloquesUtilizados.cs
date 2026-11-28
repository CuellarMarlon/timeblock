using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

/// <summary>
/// Un bloque incluido en algún horario conserva su asignatura, tipo de
/// actividad y complejidad, que interpretan esos horarios y sus reportes. La
/// descripción puede corregirse.
/// </summary>
/// <remarks>
/// Al incluir un bloque en un horario, <c>timeblock_relacion_activa</c> toma
/// <c>FOR SHARE</c> sobre su fila, que choca con el <c>UPDATE</c>. Si el
/// horario confirma primero, el trigger ve la asociación al continuar; si el
/// cambio confirma primero, el horario recibe el bloque ya modificado.
/// </remarks>
[DbContext(typeof(TimeblockDbContext))]
[Migration("20261128200000_ProtegerClasificacionBloquesUtilizados")]
public sealed class ProtegerClasificacionBloquesUtilizados : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION timeblock_proteger_clasificacion_bloque() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (NEW."idAsignatura", NEW."tipoActividad", NEW."nivelComplejidad")
                   IS DISTINCT FROM (OLD."idAsignatura", OLD."tipoActividad", OLD."nivelComplejidad")
               AND EXISTS (SELECT 1 FROM "BLOQUE_EN_HORARIO" WHERE "idBloque" = OLD."idBloque") THEN
                RAISE EXCEPTION 'BLOQUE_UTILIZADO: el bloque se utiliza en horarios y conserva su clasificación.'
                    USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER "TR_BLOQUE_CONTENIDO_ClasificacionUtilizada"
            BEFORE UPDATE OF "idAsignatura", "tipoActividad", "nivelComplejidad" ON "BLOQUE_CONTENIDO"
            FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_clasificacion_bloque();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER "TR_BLOQUE_CONTENIDO_ClasificacionUtilizada" ON "BLOQUE_CONTENIDO";
        DROP FUNCTION timeblock_proteger_clasificacion_bloque();
        """);
}
