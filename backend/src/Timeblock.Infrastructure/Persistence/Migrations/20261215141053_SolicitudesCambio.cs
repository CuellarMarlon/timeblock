using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SolicitudesCambio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SOLICITUD_CAMBIO",
                columns: table => new
                {
                    idSolicitud = table.Column<Guid>(type: "uuid", nullable: false),
                    idEstudiante = table.Column<Guid>(type: "uuid", nullable: false),
                    idHorarioOriginal = table.Column<Guid>(type: "uuid", nullable: false),
                    fechaSolicitud = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estadoSolicitud = table.Column<string>(type: "text", nullable: false),
                    motivo = table.Column<string>(type: "text", nullable: false),
                    idCoordinadorApoyo = table.Column<Guid>(type: "uuid", nullable: true),
                    fechaResolucion = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resultado = table.Column<string>(type: "text", nullable: true),
                    idHorarioNuevo = table.Column<Guid>(type: "uuid", nullable: true),
                    idCoordinadorResolutor = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SOLICITUD_CAMBIO", x => x.idSolicitud);
                    table.CheckConstraint("CK_SOLICITUD_CAMBIO_Estado", "\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION', 'APROBADA', 'RECHAZADA', 'CANCELADA')");
                    table.CheckConstraint("CK_SOLICITUD_CAMBIO_HorarioNuevo", "(\"estadoSolicitud\" = 'APROBADA') = (\"idHorarioNuevo\" IS NOT NULL) AND (\"idHorarioNuevo\" IS NULL OR \"idHorarioNuevo\" <> \"idHorarioOriginal\")");
                    table.CheckConstraint("CK_SOLICITUD_CAMBIO_Motivo", "btrim(\"motivo\") <> '' AND char_length(\"motivo\") <= 2000");
                    table.CheckConstraint("CK_SOLICITUD_CAMBIO_Resolucion", "(\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION') AND \"fechaResolucion\" IS NULL AND \"resultado\" IS NULL AND \"idCoordinadorResolutor\" IS NULL AND \"idHorarioNuevo\" IS NULL) OR (NOT (\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION')) AND \"fechaResolucion\" IS NOT NULL AND \"fechaResolucion\" >= \"fechaSolicitud\")");
                    table.CheckConstraint("CK_SOLICITUD_CAMBIO_Resuelta", "\"estadoSolicitud\" NOT IN ('APROBADA', 'RECHAZADA') OR (\"resultado\" IS NOT NULL AND btrim(\"resultado\") <> '' AND \"idCoordinadorResolutor\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_SOLICITUD_CAMBIO_COORDINADOR_idCoordinadorApoyo",
                        column: x => x.idCoordinadorApoyo,
                        principalTable: "COORDINADOR",
                        principalColumn: "idCoordinador",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SOLICITUD_CAMBIO_COORDINADOR_idCoordinadorResolutor",
                        column: x => x.idCoordinadorResolutor,
                        principalTable: "COORDINADOR",
                        principalColumn: "idCoordinador",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SOLICITUD_CAMBIO_ESTUDIANTE_idEstudiante",
                        column: x => x.idEstudiante,
                        principalTable: "ESTUDIANTE",
                        principalColumn: "idEstudiante",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SOLICITUD_CAMBIO_HORARIO_idHorarioNuevo",
                        column: x => x.idHorarioNuevo,
                        principalTable: "HORARIO",
                        principalColumn: "idHorario",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SOLICITUD_CAMBIO_HORARIO_idHorarioOriginal",
                        column: x => x.idHorarioOriginal,
                        principalTable: "HORARIO",
                        principalColumn: "idHorario",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SOLICITUD_CAMBIO_Estudiante_Fecha",
                table: "SOLICITUD_CAMBIO",
                columns: new[] { "idEstudiante", "fechaSolicitud" });

            migrationBuilder.CreateIndex(
                name: "IX_SOLICITUD_CAMBIO_idCoordinadorApoyo",
                table: "SOLICITUD_CAMBIO",
                column: "idCoordinadorApoyo");

            migrationBuilder.CreateIndex(
                name: "IX_SOLICITUD_CAMBIO_idCoordinadorResolutor",
                table: "SOLICITUD_CAMBIO",
                column: "idCoordinadorResolutor");

            migrationBuilder.CreateIndex(
                name: "IX_SOLICITUD_CAMBIO_idHorarioNuevo",
                table: "SOLICITUD_CAMBIO",
                column: "idHorarioNuevo");

            migrationBuilder.CreateIndex(
                name: "IX_SOLICITUD_CAMBIO_idHorarioOriginal",
                table: "SOLICITUD_CAMBIO",
                column: "idHorarioOriginal");

            migrationBuilder.CreateIndex(
                name: "UX_SOLICITUD_CAMBIO_Activa",
                table: "SOLICITUD_CAMBIO",
                columns: new[] { "idEstudiante", "idHorarioOriginal" },
                unique: true,
                filter: "\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION')");

            // RII06, el coordinador de apoyo y el ciclo de estados se comprueban
            // también al guardar. FOR SHARE sobre la asignación choca con su
            // cierre simultáneo: si el cierre confirma antes, la solicitud se
            // rechaza; si no, el cierre espera. Lo mismo con la autorización
            // del apoyo. El índice único parcial resuelve las altas duplicadas.
            migrationBuilder.Sql("""
                CREATE FUNCTION timeblock_solicitud_cambio() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    programa uuid;
                    hoy date := (now() AT TIME ZONE 'UTC')::date;
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NEW."estadoSolicitud" <> 'PENDIENTE' THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: Una solicitud nueva comienza pendiente.'
                                USING ERRCODE = '23514';
                        END IF;

                        PERFORM 1 FROM "HORARIO_ESTUDIANTE"
                        WHERE "idEstudiante" = NEW."idEstudiante"
                          AND "idHorario" = NEW."idHorarioOriginal"
                          AND "fechaAsignacion" <= NEW."fechaSolicitud"
                          AND ("fechaFinAsignacion" IS NULL OR "fechaFinAsignacion" > NEW."fechaSolicitud")
                        FOR SHARE;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'RII06: Solo puedes solicitar el cambio de un horario que tienes asignado (RII06).'
                                USING ERRCODE = '23514';
                        END IF;
                    ELSE
                        IF (NEW."idSolicitud", NEW."idEstudiante", NEW."idHorarioOriginal", NEW."fechaSolicitud", NEW."motivo")
                            IS DISTINCT FROM (OLD."idSolicitud", OLD."idEstudiante", OLD."idHorarioOriginal", OLD."fechaSolicitud", OLD."motivo") THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: La solicitud no puede cambiar de estudiante, horario original, fecha ni motivo.'
                                USING ERRCODE = '23514';
                        END IF;

                        IF OLD."estadoSolicitud" NOT IN ('PENDIENTE', 'EN_REVISION') THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: La solicitud ya está concluida y no puede modificarse.'
                                USING ERRCODE = '23514';
                        END IF;

                        IF OLD."estadoSolicitud" = 'EN_REVISION' AND NEW."estadoSolicitud" = 'PENDIENTE' THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: Una solicitud en revisión no vuelve a pendiente.'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    IF NEW."idCoordinadorApoyo" IS NOT NULL
                        AND (TG_OP = 'INSERT' OR NEW."idCoordinadorApoyo" IS DISTINCT FROM OLD."idCoordinadorApoyo") THEN
                        IF EXISTS (
                            SELECT 1 FROM "ESTUDIANTE"
                            WHERE "idEstudiante" = NEW."idEstudiante"
                              AND "idCoordinadorAsig" = NEW."idCoordinadorApoyo") THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: El coordinador de apoyo debe ser distinto del coordinador que tienes asignado.'
                                USING ERRCODE = '23514';
                        END IF;

                        SELECT "idPrograma" INTO programa FROM "HORARIO" WHERE "idHorario" = NEW."idHorarioOriginal";
                        PERFORM 1 FROM "COORDINADOR_EN_PROGRAMA"
                        WHERE "idCoordinador" = NEW."idCoordinadorApoyo"
                          AND "idPrograma" = programa
                          AND "fechaInicio" <= hoy
                          AND ("fechaFin" IS NULL OR "fechaFin" >= hoy)
                        FOR SHARE;
                        IF NOT FOUND THEN
                            RAISE EXCEPTION 'SOLICITUD_CAMBIO: El coordinador de apoyo debe atender el programa del horario original.'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;

                    RETURN NEW;
                END $$;

                CREATE TRIGGER "TR_SOLICITUD_CAMBIO_Reglas"
                    BEFORE INSERT OR UPDATE ON "SOLICITUD_CAMBIO"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_solicitud_cambio();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_SOLICITUD_CAMBIO_Reglas" ON "SOLICITUD_CAMBIO";
                DROP FUNCTION timeblock_solicitud_cambio();
                """);

            migrationBuilder.DropTable(
                name: "SOLICITUD_CAMBIO");
        }
    }
}
