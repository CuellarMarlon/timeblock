using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Timeblock.Infrastructure.Persistence.Migrations;

[DbContext(typeof(TimeblockDbContext))]
[Migration("20261214150000_LiberarAulasHorarioRechazado")]
public sealed class LiberarAulasHorarioRechazado : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE OR REPLACE FUNCTION timeblock_congelar_programacion() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE horario uuid; estado text; reemplazando boolean;
        BEGIN
            horario := CASE WHEN TG_OP = 'DELETE' THEN OLD."idHorario" ELSE NEW."idHorario" END;
            reemplazando := TG_OP = 'DELETE'
                AND current_setting('timeblock.reemplazar_horario', true) = 'on';
            SELECT "estadoHorario" INTO estado FROM "HORARIO" WHERE "idHorario" = horario FOR SHARE;
            IF FOUND AND estado <> 'GENERADO'
               AND NOT (reemplazando AND estado = 'REQUIERE_REGENERACION') THEN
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
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE OR REPLACE FUNCTION timeblock_congelar_programacion() RETURNS trigger LANGUAGE plpgsql AS $$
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
        """);
}
