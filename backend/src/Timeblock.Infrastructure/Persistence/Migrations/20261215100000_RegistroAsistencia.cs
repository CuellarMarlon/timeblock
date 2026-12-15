using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistroAsistencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ASISTENCIA",
                columns: table => new
                {
                    idEstudiante = table.Column<Guid>(type: "uuid", nullable: false),
                    idHorario = table.Column<Guid>(type: "uuid", nullable: false),
                    idBloque = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    estadoAsistencia = table.Column<string>(type: "text", nullable: false),
                    fechaRegistro = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ASISTENCIA", x => new { x.idEstudiante, x.idHorario, x.idBloque, x.fecha });
                    table.CheckConstraint("CK_ASISTENCIA_Estado", "\"estadoAsistencia\" IN ('PRESENTE', 'AUSENTE', 'TARDANZA', 'AUSENCIA_JUSTIFICADA')");
                    table.ForeignKey(
                        name: "FK_ASISTENCIA_BLOQUE_EN_HORARIO_idHorario_idBloque_fecha",
                        columns: x => new { x.idHorario, x.idBloque, x.fecha },
                        principalTable: "BLOQUE_EN_HORARIO",
                        principalColumns: new[] { "idHorario", "idBloque", "fecha" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ASISTENCIA_ESTUDIANTE_idEstudiante",
                        column: x => x.idEstudiante,
                        principalTable: "ESTUDIANTE",
                        principalColumn: "idEstudiante",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ASISTENCIA_idHorario_idBloque_fecha",
                table: "ASISTENCIA",
                columns: new[] { "idHorario", "idBloque", "fecha" });

            migrationBuilder.Sql("""
                CREATE FUNCTION timeblock_asistencia_rii05() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND
                       (NEW."idEstudiante", NEW."idHorario", NEW."idBloque", NEW.fecha) IS DISTINCT FROM
                       (OLD."idEstudiante", OLD."idHorario", OLD."idBloque", OLD.fecha) THEN
                        RAISE EXCEPTION 'ASISTENCIA_RII05: La identidad del registro no se puede cambiar.' USING ERRCODE = '23514';
                    END IF;
                    -- El mismo bloqueo por estudiante que utiliza la escritura de asignaciones.
                    PERFORM 1 FROM "ESTUDIANTE" WHERE "idEstudiante" = NEW."idEstudiante" FOR UPDATE;
                    PERFORM 1 FROM "BLOQUE_EN_HORARIO"
                    WHERE "idHorario" = NEW."idHorario" AND "idBloque" = NEW."idBloque" AND fecha = NEW.fecha
                      AND "horaInicio" IS NOT NULL AND "horaFin" IS NOT NULL AND "idAula" IS NOT NULL FOR SHARE;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'ASISTENCIA_RII05: No existe una impartición completa.' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (
                        SELECT 1 FROM "HORARIO_ESTUDIANTE" he
                        WHERE he."idEstudiante" = NEW."idEstudiante" AND he."idHorario" = NEW."idHorario"
                          AND tstzrange(he."fechaAsignacion", he."fechaFinAsignacion", '[)') &&
                              tstzrange(NEW.fecha::timestamp AT TIME ZONE 'UTC', (NEW.fecha + 1)::timestamp AT TIME ZONE 'UTC', '[)')
                    ) THEN
                        RAISE EXCEPTION 'ASISTENCIA_RII05: El estudiante no tenía una asignación vigente en la fecha.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_ASISTENCIA_RII05" BEFORE INSERT OR UPDATE ON "ASISTENCIA"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_asistencia_rii05();

                CREATE FUNCTION timeblock_proteger_asistencia_asignacion() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM 1 FROM "ESTUDIANTE" WHERE "idEstudiante" = OLD."idEstudiante" FOR UPDATE;
                    IF EXISTS (
                        SELECT 1 FROM "ASISTENCIA" a
                        WHERE a."idEstudiante" = OLD."idEstudiante" AND a."idHorario" = OLD."idHorario"
                          AND NOT EXISTS (
                              SELECT 1 FROM "HORARIO_ESTUDIANTE" otra
                              WHERE otra."idEstudiante" = OLD."idEstudiante" AND otra."idHorario" = OLD."idHorario"
                                AND otra."fechaAsignacion" <> OLD."fechaAsignacion"
                                AND tstzrange(otra."fechaAsignacion", otra."fechaFinAsignacion", '[)') &&
                                    tstzrange(a.fecha::timestamp AT TIME ZONE 'UTC', (a.fecha + 1)::timestamp AT TIME ZONE 'UTC', '[)')
                          )
                          AND (TG_OP = 'DELETE' OR NOT (
                              tstzrange(NEW."fechaAsignacion", NEW."fechaFinAsignacion", '[)') &&
                              tstzrange(a.fecha::timestamp AT TIME ZONE 'UTC', (a.fecha + 1)::timestamp AT TIME ZONE 'UTC', '[)')
                          ))
                    ) THEN
                        RAISE EXCEPTION 'ASIGNACION_HORARIO: El cambio dejaría asistencia histórica sin asignación vigente.' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
                END $$;
                CREATE TRIGGER "TR_ASISTENCIA_ProtegerAsignacion" BEFORE UPDATE OR DELETE ON "HORARIO_ESTUDIANTE"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_asistencia_asignacion();

                CREATE FUNCTION timeblock_proteger_imparticion_asistencia() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (NEW."horaInicio" IS NULL OR NEW."horaFin" IS NULL OR NEW."idAula" IS NULL) AND EXISTS (
                        SELECT 1 FROM "ASISTENCIA" a WHERE a."idHorario" = OLD."idHorario"
                            AND a."idBloque" = OLD."idBloque" AND a.fecha = OLD.fecha
                    ) THEN
                        RAISE EXCEPTION 'ASISTENCIA_RII05: Una impartición con asistencia no puede quedar incompleta.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_ASISTENCIA_ProtegerImparticion" BEFORE UPDATE ON "BLOQUE_EN_HORARIO"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_imparticion_asistencia();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_ASISTENCIA_ProtegerImparticion" ON "BLOQUE_EN_HORARIO";
                DROP FUNCTION timeblock_proteger_imparticion_asistencia();
                DROP TRIGGER "TR_ASISTENCIA_ProtegerAsignacion" ON "HORARIO_ESTUDIANTE";
                DROP FUNCTION timeblock_proteger_asistencia_asignacion();
                DROP TRIGGER "TR_ASISTENCIA_RII05" ON "ASISTENCIA";
                DROP FUNCTION timeblock_asistencia_rii05();
                """);
            migrationBuilder.DropTable(
                name: "ASISTENCIA");
        }
    }
}
