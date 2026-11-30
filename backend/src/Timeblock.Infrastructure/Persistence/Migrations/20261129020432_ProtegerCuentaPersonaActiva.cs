using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timeblock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProtegerCuentaPersonaActiva : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION timeblock_cuenta_persona_activa() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."idPersona" IS NOT NULL THEN
                        PERFORM timeblock_exigir_activo('PERSONA', 'idPersona', NEW."idPersona");
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE TRIGGER "TR_Cuenta_PersonaActiva"
                    BEFORE INSERT OR UPDATE OF "idPersona" ON "CUENTA"
                    FOR EACH ROW EXECUTE FUNCTION timeblock_cuenta_persona_activa();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER "TR_Cuenta_PersonaActiva" ON "CUENTA";
                DROP FUNCTION timeblock_cuenta_persona_activa();
                """);
        }
    }
}
