using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

/// <summary>
/// REVISION (§7.2.19 del diseño), la clave foránea <c>HORARIO.idRevisionOrigen</c>
/// y las protecciones del flujo de revisión de M6-14: un sustituto por revisión,
/// transiciones de estado ligadas a su registro de revisión y revisiones inmutables.
/// </summary>
[DbContext(typeof(TimeblockDbContext))]
[Migration("20261207000000_Revisiones")]
public sealed class Revisiones : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "REVISION" (
            "idRevision" uuid NOT NULL,
            "fechaRevision" timestamp with time zone NOT NULL,
            "observacionesRevision" text NULL,
            "decision" text NOT NULL,
            "criteriosNuevaGeneracion" text NULL,
            "idJefeDepto" uuid NOT NULL,
            "idHorario" uuid NOT NULL,
            CONSTRAINT "PK_REVISION" PRIMARY KEY ("idRevision"),
            CONSTRAINT "CK_REVISION_Decision"
                CHECK ("decision" IN ('APROBADO', 'SOLICITAR_NUEVA_GENERACION')),
            CONSTRAINT "CK_REVISION_Criterios" CHECK (
                ("decision" = 'SOLICITAR_NUEVA_GENERACION'
                    AND "criteriosNuevaGeneracion" IS NOT NULL AND btrim("criteriosNuevaGeneracion") <> '')
                OR ("decision" = 'APROBADO' AND "criteriosNuevaGeneracion" IS NULL)),
            CONSTRAINT "CK_REVISION_Longitudes" CHECK (
                ("observacionesRevision" IS NULL OR char_length("observacionesRevision") <= 2000)
                AND ("criteriosNuevaGeneracion" IS NULL OR char_length("criteriosNuevaGeneracion") <= 4000)),
            CONSTRAINT "FK_REVISION_JEFE_DEPTO_idJefeDepto" FOREIGN KEY ("idJefeDepto")
                REFERENCES "JEFE_DEPTO" ("idJefeDepto") ON DELETE RESTRICT,
            CONSTRAINT "FK_REVISION_HORARIO_idHorario" FOREIGN KEY ("idHorario")
                REFERENCES "HORARIO" ("idHorario") ON DELETE RESTRICT
        );

        -- Un horario se revisa una sola vez: el único estado desde el que se revisa es EN_REVISION y
        -- la revisión lo cambia. Esto protege las decisiones simultáneas de dos jefes.
        CREATE UNIQUE INDEX "UX_REVISION_Horario" ON "REVISION" ("idHorario");
        CREATE INDEX "IX_REVISION_idJefeDepto" ON "REVISION" ("idJefeDepto");

        ALTER TABLE "HORARIO" ADD CONSTRAINT "FK_HORARIO_REVISION_idRevisionOrigen"
            FOREIGN KEY ("idRevisionOrigen") REFERENCES "REVISION" ("idRevision") ON DELETE RESTRICT;

        -- Cada revisión origina como máximo un horario nuevo.
        CREATE UNIQUE INDEX "UX_HORARIO_RevisionOrigen" ON "HORARIO" ("idRevisionOrigen")
            WHERE "idRevisionOrigen" IS NOT NULL;

        CREATE FUNCTION timeblock_validar_revision() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (SELECT "estadoHorario" FROM "HORARIO" WHERE "idHorario" = NEW."idHorario") IS DISTINCT FROM 'EN_REVISION' THEN
                RAISE EXCEPTION 'REVISION_ESTADO: solo se revisa un horario en EN_REVISION.'
                    USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END $$;

        CREATE TRIGGER "TR_REVISION_Validar" BEFORE INSERT ON "REVISION"
            FOR EACH ROW EXECUTE FUNCTION timeblock_validar_revision();

        CREATE FUNCTION timeblock_proteger_revision_inmutable() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'REVISION_INMUTABLE: una revisión registrada no se modifica ni se elimina.'
                USING ERRCODE = 'check_violation';
        END $$;

        CREATE TRIGGER "TR_REVISION_Inmutable" BEFORE UPDATE OR DELETE ON "REVISION"
            FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_revision_inmutable();

        -- Ata los estados APROBADO, REQUIERE_REGENERACION y RECHAZADO a su registro de revisión
        -- y exige que el sustituto sea del mismo programa y nazca en GENERADO.
        CREATE FUNCTION timeblock_proteger_revision_horario() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF NEW."idRevisionOrigen" IS NOT NULL THEN
                    IF NEW."estadoHorario" <> 'GENERADO' OR NOT EXISTS (
                        SELECT 1 FROM "REVISION" r JOIN "HORARIO" o ON o."idHorario" = r."idHorario"
                        WHERE r."idRevision" = NEW."idRevisionOrigen"
                          AND r."decision" = 'SOLICITAR_NUEVA_GENERACION'
                          AND o."estadoHorario" = 'REQUIERE_REGENERACION'
                          AND o."idPrograma" = NEW."idPrograma") THEN
                        RAISE EXCEPTION 'REVISION_SUSTITUTO: el sustituto debe ser un horario GENERADO del mismo programa que reemplaza a un horario en REQUIERE_REGENERACION.'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END IF;
                RETURN NEW;
            END IF;

            IF NEW."idRevisionOrigen" IS DISTINCT FROM OLD."idRevisionOrigen" THEN
                RAISE EXCEPTION 'REVISION_ORIGEN: la revisión de origen de un horario no cambia.'
                    USING ERRCODE = 'check_violation';
            END IF;

            IF NEW."estadoHorario" IS DISTINCT FROM OLD."estadoHorario" THEN
                IF OLD."estadoHorario" IN ('APROBADO', 'RECHAZADO') THEN
                    RAISE EXCEPTION 'REVISION_ESTADO: un horario % no cambia de estado.', OLD."estadoHorario"
                        USING ERRCODE = 'check_violation';
                END IF;
                IF NEW."estadoHorario" = 'APROBADO' AND NOT (OLD."estadoHorario" = 'EN_REVISION' AND EXISTS (
                        SELECT 1 FROM "REVISION" WHERE "idHorario" = NEW."idHorario" AND "decision" = 'APROBADO')) THEN
                    RAISE EXCEPTION 'REVISION_ESTADO: APROBADO exige un horario en EN_REVISION con una revisión aprobada.'
                        USING ERRCODE = 'check_violation';
                END IF;
                IF NEW."estadoHorario" = 'REQUIERE_REGENERACION' AND NOT (OLD."estadoHorario" = 'EN_REVISION' AND EXISTS (
                        SELECT 1 FROM "REVISION" WHERE "idHorario" = NEW."idHorario" AND "decision" = 'SOLICITAR_NUEVA_GENERACION')) THEN
                    RAISE EXCEPTION 'REVISION_ESTADO: REQUIERE_REGENERACION exige un horario en EN_REVISION con una revisión que solicita otra generación.'
                        USING ERRCODE = 'check_violation';
                END IF;
                IF OLD."estadoHorario" = 'REQUIERE_REGENERACION' AND NEW."estadoHorario" <> 'RECHAZADO' THEN
                    RAISE EXCEPTION 'REVISION_ESTADO: un horario en REQUIERE_REGENERACION solo pasa a RECHAZADO.'
                        USING ERRCODE = 'check_violation';
                END IF;
                IF NEW."estadoHorario" = 'RECHAZADO' AND NOT EXISTS (
                        SELECT 1 FROM "HORARIO" s JOIN "REVISION" r ON r."idRevision" = s."idRevisionOrigen"
                        WHERE r."idHorario" = NEW."idHorario") THEN
                    RAISE EXCEPTION 'REVISION_ESTADO: RECHAZADO exige que ya exista el horario sustituto.'
                        USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END $$;

        CREATE TRIGGER "TR_HORARIO_ProtegerRevision" BEFORE INSERT OR UPDATE ON "HORARIO"
            FOR EACH ROW EXECUTE FUNCTION timeblock_proteger_revision_horario();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER "TR_HORARIO_ProtegerRevision" ON "HORARIO";
        DROP FUNCTION timeblock_proteger_revision_horario();
        DROP INDEX "UX_HORARIO_RevisionOrigen";
        ALTER TABLE "HORARIO" DROP CONSTRAINT "FK_HORARIO_REVISION_idRevisionOrigen";
        DROP TABLE "REVISION";
        DROP FUNCTION timeblock_proteger_revision_inmutable();
        DROP FUNCTION timeblock_validar_revision();
        """);
}
