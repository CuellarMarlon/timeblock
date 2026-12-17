using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ValidacionesHorarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VALIDACION",
                columns: table => new
                {
                    idValidacion = table.Column<Guid>(type: "uuid", nullable: false),
                    idHorario = table.Column<Guid>(type: "uuid", nullable: false),
                    idPrograma = table.Column<Guid>(type: "uuid", nullable: false),
                    idCoordinadorVal = table.Column<Guid>(type: "uuid", nullable: false),
                    fechaInicioVal = table.Column<DateOnly>(type: "date", nullable: false),
                    fechaValidacion = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    observacionesValidacion = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VALIDACION", x => x.idValidacion);
                    table.ForeignKey(
                        name: "FK_VALIDACION_COORDINADOR_EN_PROGRAMA_idCoordinadorVal_idProgr~",
                        columns: x => new { x.idCoordinadorVal, x.idPrograma, x.fechaInicioVal },
                        principalTable: "COORDINADOR_EN_PROGRAMA",
                        principalColumns: new[] { "idCoordinador", "idPrograma", "fechaInicio" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VALIDACION_HORARIO_idHorario",
                        column: x => x.idHorario,
                        principalTable: "HORARIO",
                        principalColumn: "idHorario",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VALIDACION_idCoordinadorVal_idPrograma_fechaInicioVal",
                table: "VALIDACION",
                columns: new[] { "idCoordinadorVal", "idPrograma", "fechaInicioVal" });

            migrationBuilder.CreateIndex(
                name: "IX_VALIDACION_idHorario",
                table: "VALIDACION",
                column: "idHorario",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE "VALIDACION" ADD CONSTRAINT "FK_VALIDACION_HorarioPrograma"
                    FOREIGN KEY ("idHorario", "idPrograma") REFERENCES "HORARIO" ("idHorario", "idPrograma") ON DELETE RESTRICT;

                CREATE FUNCTION timeblock_validacion_autorizada() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE autorizacion "COORDINADOR_EN_PROGRAMA"%ROWTYPE;
                BEGIN
                    SELECT * INTO autorizacion FROM "COORDINADOR_EN_PROGRAMA"
                    WHERE "idCoordinador" = NEW."idCoordinadorVal" AND "idPrograma" = NEW."idPrograma"
                      AND "fechaInicio" = NEW."fechaInicioVal" FOR SHARE;
                    IF FOUND AND (NOT autorizacion."puedeValidar"
                        OR (NEW."fechaValidacion" AT TIME ZONE 'UTC')::date < autorizacion."fechaInicio"
                        OR (autorizacion."fechaFin" IS NOT NULL AND
                            (NEW."fechaValidacion" AT TIME ZONE 'UTC')::date > autorizacion."fechaFin")) THEN
                        RAISE EXCEPTION 'VALIDACION_AUTORIZACION: la autorización no permite validar en la fecha indicada.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_VALIDACION_Autorizacion"
                    BEFORE INSERT OR UPDATE ON "VALIDACION" FOR EACH ROW EXECUTE FUNCTION timeblock_validacion_autorizada();

                CREATE FUNCTION timeblock_proteger_autorizacion_validacion() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM "VALIDACION" v
                        WHERE v."idCoordinadorVal" = OLD."idCoordinador" AND v."idPrograma" = OLD."idPrograma"
                          AND v."fechaInicioVal" = OLD."fechaInicio"
                          AND (NOT NEW."puedeValidar" OR NEW."fechaInicio" > (v."fechaValidacion" AT TIME ZONE 'UTC')::date
                            OR (NEW."fechaFin" IS NOT NULL AND NEW."fechaFin" < (v."fechaValidacion" AT TIME ZONE 'UTC')::date))
                    ) THEN
                        RAISE EXCEPTION 'VALIDACION_AUTORIZACION: el cambio invalidaría una validación histórica.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_AUTORIZACION_ProtegerValidaciones"
                    BEFORE UPDATE OF "fechaInicio", "fechaFin", "puedeValidar" ON "COORDINADOR_EN_PROGRAMA"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_autorizacion_validacion();

                CREATE FUNCTION timeblock_congelar_programacion() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE horario uuid; estado text;
                BEGIN
                    horario := CASE WHEN TG_OP = 'DELETE' THEN OLD."idHorario" ELSE NEW."idHorario" END;
                    SELECT "estadoHorario" INTO estado FROM "HORARIO" WHERE "idHorario" = horario FOR SHARE;
                    IF FOUND AND estado <> 'GENERADO' THEN
                        RAISE EXCEPTION 'HORARIO_CONGELADO: la programación solo se modifica en GENERADO.' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'UPDATE' AND NEW."idHorario" IS DISTINCT FROM OLD."idHorario" THEN
                        SELECT "estadoHorario" INTO estado FROM "HORARIO" WHERE "idHorario" = OLD."idHorario" FOR SHARE;
                        IF FOUND AND estado <> 'GENERADO' THEN
                            RAISE EXCEPTION 'HORARIO_CONGELADO: la programación solo se modifica en GENERADO.' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
                END $$;
                CREATE TRIGGER "TR_BH_CongelarHorario" BEFORE INSERT OR UPDATE OR DELETE ON "BLOQUE_EN_HORARIO"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_congelar_programacion();

                CREATE FUNCTION timeblock_congelar_criterios() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."estadoHorario" IN ('GENERADO', 'PENDIENTE_VALIDACION', 'CANCELADO') AND
                       NEW."estadoHorario" IS DISTINCT FROM OLD."estadoHorario" AND
                       EXISTS (SELECT 1 FROM "VALIDACION" WHERE "idHorario" = OLD."idHorario") THEN
                        RAISE EXCEPTION 'HORARIO_CONGELADO: un horario validado no puede volver a un estado editable.' USING ERRCODE = '23514';
                    END IF;
                    IF OLD."estadoHorario" <> 'GENERADO' AND
                       (NEW."periodoAcademico", NEW."cantTotalBloques", NEW."nivelComplejidadHorario", NEW."propTeorica",
                        NEW."propPractica", NEW."propLaboratorio", NEW."coberturaAsignatura") IS DISTINCT FROM
                       (OLD."periodoAcademico", OLD."cantTotalBloques", OLD."nivelComplejidadHorario", OLD."propTeorica",
                        OLD."propPractica", OLD."propLaboratorio", OLD."coberturaAsignatura") THEN
                        RAISE EXCEPTION 'HORARIO_CONGELADO: no se pueden modificar los criterios.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_HORARIO_CongelarCriterios" BEFORE UPDATE ON "HORARIO"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_congelar_criterios();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_HORARIO_CongelarCriterios" ON "HORARIO";
                DROP FUNCTION timeblock_congelar_criterios();
                DROP TRIGGER "TR_BH_CongelarHorario" ON "BLOQUE_EN_HORARIO";
                DROP FUNCTION timeblock_congelar_programacion();
                DROP TRIGGER "TR_AUTORIZACION_ProtegerValidaciones" ON "COORDINADOR_EN_PROGRAMA";
                DROP FUNCTION timeblock_proteger_autorizacion_validacion();
                DROP TRIGGER "TR_VALIDACION_Autorizacion" ON "VALIDACION";
                DROP FUNCTION timeblock_validacion_autorizada();
                """);
            migrationBuilder.DropTable(
                name: "VALIDACION");
        }
    }
}
