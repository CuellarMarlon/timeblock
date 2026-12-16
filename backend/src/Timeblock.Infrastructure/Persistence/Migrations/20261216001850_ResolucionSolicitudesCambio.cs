using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResolucionSolicitudesCambio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_SOLICITUD_CAMBIO_Resultado",
                table: "SOLICITUD_CAMBIO",
                sql: "\"resultado\" IS NULL OR (btrim(\"resultado\") <> '' AND char_length(\"resultado\") <= 2000)");

            // Se ejecuta después de TR_SOLICITUD_CAMBIO_Reglas (orden por
            // nombre), que ya impide modificar una solicitud concluida: dos
            // resoluciones o una cancelación y una aprobación simultáneas se
            // esperan en la fila y la segunda falla.
            //
            // El resolutor debe ser el coordinador asignado o el de apoyo y
            // atender hoy el programa; su autorización se toma FOR SHARE para
            // que no pueda retirarse mientras resuelve. Al aprobar, las dos
            // asignaciones deben existir ya con la fecha de resolución (RII07):
            // la aplicación las escribe antes en la misma transacción, y
            // TR_HORARIO_ESTUDIANTE_Asignacion comprueba RII08 al crear la nueva.
            migrationBuilder.Sql("""
                CREATE FUNCTION timeblock_solicitud_cambio_resolucion() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    programa uuid;
                    periodo text;
                    hoy date := (now() AT TIME ZONE 'UTC')::date;
                BEGIN
                    IF NEW."estadoSolicitud" NOT IN ('APROBADA', 'RECHAZADA', 'CANCELADA') THEN
                        RETURN NEW;
                    END IF;

                    SELECT "idPrograma", "periodoAcademico" INTO programa, periodo
                    FROM "HORARIO" WHERE "idHorario" = NEW."idHorarioOriginal";

                    IF NEW."idCoordinadorResolutor" IS NOT NULL THEN
                        IF NEW."idCoordinadorResolutor" IS DISTINCT FROM NEW."idCoordinadorApoyo"
                            AND NOT EXISTS (
                                SELECT 1 FROM "ESTUDIANTE"
                                WHERE "idEstudiante" = NEW."idEstudiante"
                                  AND "idCoordinadorAsig" = NEW."idCoordinadorResolutor") THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: Solo el coordinador asignado al estudiante o el de apoyo pueden resolver o cancelar la solicitud.'
                                USING ERRCODE = '23514';
                        END IF;

                        PERFORM 1 FROM "COORDINADOR_EN_PROGRAMA"
                        WHERE "idCoordinador" = NEW."idCoordinadorResolutor"
                          AND "idPrograma" = programa
                          AND "fechaInicio" <= hoy
                          AND ("fechaFin" IS NULL OR "fechaFin" >= hoy)
                        FOR SHARE;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: El coordinador que resuelve debe atender el programa del horario original.'
                                USING ERRCODE = '23514';
                        END IF;

                        IF NEW."estadoSolicitud" = 'CANCELADA' AND NEW."resultado" IS NULL THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: El coordinador debe indicar el motivo de la cancelación.'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    IF NEW."estadoSolicitud" = 'APROBADA' THEN
                        IF NOT EXISTS (
                            SELECT 1 FROM "HORARIO"
                            WHERE "idHorario" = NEW."idHorarioNuevo"
                              AND "idPrograma" = programa
                              AND "periodoAcademico" = periodo) THEN
                            RAISE EXCEPTION 'RII07: El horario nuevo debe ser del mismo programa y período académico que el horario original.'
                                USING ERRCODE = '23514';
                        END IF;

                        IF NOT EXISTS (
                            SELECT 1 FROM "HORARIO_ESTUDIANTE"
                            WHERE "idEstudiante" = NEW."idEstudiante"
                              AND "idHorario" = NEW."idHorarioOriginal"
                              AND "fechaFinAsignacion" = NEW."fechaResolucion") THEN
                            RAISE EXCEPTION 'RII07: Al aprobar, la asignación al horario original debe cerrarse en la fecha de resolución.'
                                USING ERRCODE = '23514';
                        END IF;

                        IF NOT EXISTS (
                            SELECT 1 FROM "HORARIO_ESTUDIANTE"
                            WHERE "idEstudiante" = NEW."idEstudiante"
                              AND "idHorario" = NEW."idHorarioNuevo"
                              AND "fechaAsignacion" = NEW."fechaResolucion"
                              AND "fechaFinAsignacion" IS NULL) THEN
                            RAISE EXCEPTION 'RII07: Al aprobar, debe crearse la asignación al horario nuevo desde la fecha de resolución.'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    RETURN NEW;
                END $$;

                CREATE TRIGGER "TR_SOLICITUD_CAMBIO_Resolucion"
                    BEFORE UPDATE ON "SOLICITUD_CAMBIO"
                    FOR EACH ROW
                    WHEN (OLD."estadoSolicitud" IS DISTINCT FROM NEW."estadoSolicitud")
                    EXECUTE FUNCTION timeblock_solicitud_cambio_resolucion();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_SOLICITUD_CAMBIO_Resolucion" ON "SOLICITUD_CAMBIO";
                DROP FUNCTION timeblock_solicitud_cambio_resolucion();
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_SOLICITUD_CAMBIO_Resultado",
                table: "SOLICITUD_CAMBIO");
        }
    }
}
