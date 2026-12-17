using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Infrastructure.Persistence.Configurations;

public sealed class CuentaConfiguration : IEntityTypeConfiguration<Cuenta>
{
    public void Configure(EntityTypeBuilder<Cuenta> builder)
    {
        builder.ToTable("CUENTA", table =>
        {
            table.HasCheckConstraint("CK_CUENTA_UsuarioNoVacio", "btrim(\"usuario\") <> ''");
            table.HasCheckConstraint("CK_CUENTA_HashNoVacio", "btrim(\"hashContrasena\") <> ''");
        });

        builder.HasKey(cuenta => cuenta.Id);
        builder.Property(cuenta => cuenta.Id).HasColumnName("idCuenta").ValueGeneratedNever();
        builder.Property(cuenta => cuenta.Usuario).HasColumnName("usuario").IsRequired();
        builder.Property(cuenta => cuenta.HashContrasena).HasColumnName("hashContrasena").IsRequired();
        builder.Property(cuenta => cuenta.PersonaId).HasColumnName("idPersona");
        builder.Property(cuenta => cuenta.Activa).HasColumnName("activa").IsRequired();
        builder.Property(cuenta => cuenta.VersionSeguridad)
            .HasColumnName("versionSeguridad")
            .IsRequired()
            .IsConcurrencyToken();

        // EsAdministradora se deduce de PersonaId y no necesita otra columna.
        builder.Ignore(cuenta => cuenta.EsAdministradora);

        builder.HasOne<PersonaRecord>()
            .WithMany()
            .HasForeignKey(cuenta => cuenta.PersonaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(cuenta => cuenta.Usuario)
            .IsUnique()
            .HasDatabaseName("UX_CUENTA_Usuario");

        // PostgreSQL considera iguales dos valores NULL en este índice: permite
        // una cuenta por persona y una sola cuenta sin persona (administradora).
        builder.HasIndex(cuenta => cuenta.PersonaId)
            .IsUnique()
            .AreNullsDistinct(false)
            .HasDatabaseName("UX_CUENTA_Persona");
    }
}
