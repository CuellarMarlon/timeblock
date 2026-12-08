using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence.Configurations;

public sealed class RevisionConfiguration : IEntityTypeConfiguration<Revision>
{
    public void Configure(EntityTypeBuilder<Revision> builder)
    {
        builder.ToTable("REVISION", table =>
        {
            table.HasCheckConstraint("CK_REVISION_Decision",
                "\"decision\" IN ('APROBADO', 'SOLICITAR_NUEVA_GENERACION')");
            table.HasCheckConstraint("CK_REVISION_Criterios",
                "(\"decision\" = 'SOLICITAR_NUEVA_GENERACION' AND \"criteriosNuevaGeneracion\" IS NOT NULL AND btrim(\"criteriosNuevaGeneracion\") <> '') " +
                "OR (\"decision\" = 'APROBADO' AND \"criteriosNuevaGeneracion\" IS NULL)");
            table.HasCheckConstraint("CK_REVISION_Longitudes",
                "(\"observacionesRevision\" IS NULL OR char_length(\"observacionesRevision\") <= 2000) " +
                "AND (\"criteriosNuevaGeneracion\" IS NULL OR char_length(\"criteriosNuevaGeneracion\") <= 4000)");
        });

        builder.HasKey(revision => revision.Id).HasName("PK_REVISION");
        builder.Property(revision => revision.Id).HasColumnName("idRevision").ValueGeneratedNever();
        builder.Property(revision => revision.Fecha)
            .HasColumnName("fechaRevision")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder.Property(revision => revision.Observaciones)
            .HasColumnName("observacionesRevision")
            .HasColumnType("text");
        builder.Property(revision => revision.Decision)
            .HasColumnName("decision")
            .HasConversion(
                decision => decision == DecisionRevision.Aprobado ? "APROBADO" : "SOLICITAR_NUEVA_GENERACION",
                valor => valor == "APROBADO" ? DecisionRevision.Aprobado : DecisionRevision.SolicitarNuevaGeneracion)
            .IsRequired();
        builder.Property(revision => revision.CriteriosNuevaGeneracion)
            .HasColumnName("criteriosNuevaGeneracion")
            .HasColumnType("text");
        builder.Property(revision => revision.JefeDepartamentoId).HasColumnName("idJefeDepto").IsRequired();
        builder.Property(revision => revision.HorarioId).HasColumnName("idHorario").IsRequired();

        builder.HasOne<JefeDepartamentoPerfilRecord>()
            .WithMany()
            .HasForeignKey(revision => revision.JefeDepartamentoId)
            .HasConstraintName("FK_REVISION_JEFE_DEPTO_idJefeDepto")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Horario>()
            .WithMany()
            .HasForeignKey(revision => revision.HorarioId)
            .HasConstraintName("FK_REVISION_HORARIO_idHorario")
            .OnDelete(DeleteBehavior.Restrict);

        // Un horario se revisa una sola vez.
        builder.HasIndex(revision => revision.HorarioId).IsUnique().HasDatabaseName("UX_REVISION_Horario");
        builder.HasIndex(revision => revision.JefeDepartamentoId);
    }
}
