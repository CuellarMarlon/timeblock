using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AsignacionesHorario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HORARIO_ESTUDIANTE",
                columns: table => new
                {
                    idEstudiante = table.Column<Guid>(type: "uuid", nullable: false),
                    idHorario = table.Column<Guid>(type: "uuid", nullable: false),
                    fechaAsignacion = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fechaFinAsignacion = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HORARIO_ESTUDIANTE", x => new { x.idEstudiante, x.idHorario, x.fechaAsignacion });
                    table.CheckConstraint("CK_HORARIO_ESTUDIANTE_FinPosterior", "\"fechaFinAsignacion\" IS NULL OR \"fechaFinAsignacion\" >= \"fechaAsignacion\"");
                    table.ForeignKey(
                        name: "FK_HORARIO_ESTUDIANTE_ESTUDIANTE_idEstudiante",
                        column: x => x.idEstudiante,
                        principalTable: "ESTUDIANTE",
                        principalColumn: "idEstudiante",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HORARIO_ESTUDIANTE_HORARIO_idHorario",
                        column: x => x.idHorario,
                        principalTable: "HORARIO",
                        principalColumn: "idHorario",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HORARIO_ESTUDIANTE_idHorario",
                table: "HORARIO_ESTUDIANTE",
                column: "idHorario");

            // RII08 y las condiciones de RF23 se comprueban también al guardar.
            // Bloquear la fila del estudiante serializa sus asignaciones
            // simultáneas; FOR KEY SHARE sobre la matrícula choca con su
            // borrado, que a su vez comprueba las asignaciones activas.
            migrationBuilder.Sql("""
                CREATE FUNCTION timeblock_asignacion_horario() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    programa uuid;
                    periodo text;
                    estado text;
                BEGIN
                    IF TG_OP = 'UPDATE' AND (NEW."idEstudiante", NEW."idHorario", NEW."fechaAsignacion")
                        IS DISTINCT FROM (OLD."idEstudiante", OLD."idHorario", OLD."fechaAsignacion") THEN
                        RAISE EXCEPTION 'ASIGNACION_HORARIO: La asignación no puede cambiar de estudiante, horario ni fecha de asignación.'
                            USING ERRCODE = '23514';
                    END IF;

                    IF TG_OP = 'UPDATE' AND OLD."fechaFinAsignacion" IS NOT NULL
                        AND NEW."fechaFinAsignacion" IS DISTINCT FROM OLD."fechaFinAsignacion" THEN
                        RAISE EXCEPTION 'ASIGNACION_HORARIO: La asignación ya está cerrada.'
                            USING ERRCODE = '23514';
                    END IF;

                    PERFORM 1 FROM "ESTUDIANTE" WHERE "idEstudiante" = NEW."idEstudiante" FOR NO KEY UPDATE;
                    SELECT "idPrograma", "periodoAcademico", "estadoHorario" INTO programa, periodo, estado
                    FROM "HORARIO" WHERE "idHorario" = NEW."idHorario";

                    IF TG_OP = 'INSERT' THEN
                        IF estado IS DISTINCT FROM 'APROBADO' THEN
                            RAISE EXCEPTION 'ASIGNACION_HORARIO: Solo pueden asignarse horarios aprobados.'
                                USING ERRCODE = '23514';
                        END IF;

                        PERFORM 1 FROM "MATRICULA"
                        WHERE "idEstudiante" = NEW."idEstudiante" AND "idPrograma" = programa
                        FOR KEY SHARE;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'ASIGNACION_HORARIO: El estudiante no está matriculado en el programa del horario.'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM "HORARIO_ESTUDIANTE" AS he
                        JOIN "HORARIO" AS h ON h."idHorario" = he."idHorario"
                        WHERE he."idEstudiante" = NEW."idEstudiante"
                          AND h."idPrograma" = programa
                          AND h."periodoAcademico" = periodo
                          AND he."idHorario" <> NEW."idHorario"
                          AND tstzrange(he."fechaAsignacion", he."fechaFinAsignacion", '[)')
                              && tstzrange(NEW."fechaAsignacion", NEW."fechaFinAsignacion", '[)')) THEN
                        RAISE EXCEPTION 'RII08: El estudiante ya tiene asignado otro horario del mismo programa y período académico (RII08).'
                            USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM "HORARIO_ESTUDIANTE" AS he
                        WHERE he."idEstudiante" = NEW."idEstudiante"
                          AND he."idHorario" = NEW."idHorario"
                          AND he."fechaAsignacion" <> NEW."fechaAsignacion"
                          AND tstzrange(he."fechaAsignacion", he."fechaFinAsignacion", '[)')
                              && tstzrange(NEW."fechaAsignacion", NEW."fechaFinAsignacion", '[)')) THEN
                        RAISE EXCEPTION 'ASIGNACION_HORARIO: El estudiante ya tiene asignado este horario.'
                            USING ERRCODE = '23514';
                    END IF;

                    RETURN NEW;
                END $$;

                CREATE TRIGGER "TR_HORARIO_ESTUDIANTE_Asignacion"
                    BEFORE INSERT OR UPDATE ON "HORARIO_ESTUDIANTE"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_asignacion_horario();

                CREATE FUNCTION timeblock_matricula_sin_asignaciones() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM "HORARIO_ESTUDIANTE" AS he
                        JOIN "HORARIO" AS h ON h."idHorario" = he."idHorario"
                        WHERE he."idEstudiante" = OLD."idEstudiante"
                          AND h."idPrograma" = OLD."idPrograma"
                          AND (he."fechaFinAsignacion" IS NULL OR he."fechaFinAsignacion" > now())) THEN
                        RAISE EXCEPTION 'ASIGNACION_ACTIVA: El estudiante tiene asignaciones activas en el programa: ciérralas antes de desmatricularlo.'
                            USING ERRCODE = '23514';
                    END IF;

                    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
                END $$;

                CREATE TRIGGER "TR_MATRICULA_SinAsignacionesActivas"
                    BEFORE DELETE OR UPDATE OF "idEstudiante", "idPrograma" ON "MATRICULA"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_matricula_sin_asignaciones();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_MATRICULA_SinAsignacionesActivas" ON "MATRICULA";
                DROP FUNCTION timeblock_matricula_sin_asignaciones();
                DROP TRIGGER "TR_HORARIO_ESTUDIANTE_Asignacion" ON "HORARIO_ESTUDIANTE";
                DROP FUNCTION timeblock_asignacion_horario();
                """);

            migrationBuilder.DropTable(
                name: "HORARIO_ESTUDIANTE");
        }
    }
}
