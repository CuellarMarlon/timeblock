using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence.Configurations;

/// <summary>
/// HORARIO_ESTUDIANTE (§7.2.16). RII08, la matrícula y el estado del horario
/// se comprueban con triggers de la migración <c>AsignacionesHorario</c>.
/// </summary>
public sealed class AsignacionHorarioConfiguration : IEntityTypeConfiguration<AsignacionHorario>
{
    public void Configure(EntityTypeBuilder<AsignacionHorario> builder)
    {
        builder.ToTable("HORARIO_ESTUDIANTE", table => table.HasCheckConstraint(
            "CK_HORARIO_ESTUDIANTE_FinPosterior",
            "\"fechaFinAsignacion\" IS NULL OR \"fechaFinAsignacion\" >= \"fechaAsignacion\""));

        builder.HasKey(asignacion => new
        {
            asignacion.EstudianteId,
            asignacion.HorarioId,
            asignacion.FechaAsignacion,
        });

        builder.Property(asignacion => asignacion.EstudianteId)
            .HasColumnName("idEstudiante")
            .ValueGeneratedNever();
        builder.Property(asignacion => asignacion.HorarioId)
            .HasColumnName("idHorario")
            .ValueGeneratedNever();
        builder.Property(asignacion => asignacion.FechaAsignacion)
            .HasColumnName("fechaAsignacion")
            .ValueGeneratedNever();
        builder.Property(asignacion => asignacion.FechaFinAsignacion)
            .HasColumnName("fechaFinAsignacion");

        builder.HasIndex(asignacion => asignacion.HorarioId)
            .HasDatabaseName("IX_HORARIO_ESTUDIANTE_idHorario");

        builder.HasOne<EstudiantePerfilRecord>()
            .WithMany()
            .HasForeignKey(asignacion => asignacion.EstudianteId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Horario>()
            .WithMany()
            .HasForeignKey(asignacion => asignacion.HorarioId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
