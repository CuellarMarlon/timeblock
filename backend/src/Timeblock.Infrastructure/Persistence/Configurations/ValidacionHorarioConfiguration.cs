using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Infrastructure.Persistence.Configurations;

public sealed class ValidacionHorarioConfiguration : IEntityTypeConfiguration<ValidacionHorario>
{
    public void Configure(EntityTypeBuilder<ValidacionHorario> builder)
    {
        builder.ToTable("VALIDACION");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("idValidacion").ValueGeneratedNever();
        builder.Property(v => v.HorarioId).HasColumnName("idHorario").IsRequired();
        builder.Property(v => v.ProgramaId).HasColumnName("idPrograma").IsRequired();
        builder.Property(v => v.CoordinadorId).HasColumnName("idCoordinadorVal").IsRequired();
        builder.Property(v => v.FechaInicioAutorizacion).HasColumnName("fechaInicioVal").IsRequired();
        builder.Property(v => v.FechaValidacion).HasColumnName("fechaValidacion").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(v => v.Observaciones).HasColumnName("observacionesValidacion");
        builder.HasIndex(v => v.HorarioId).IsUnique();
        builder.HasOne<Horario>().WithMany().HasForeignKey(v => v.HorarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AutorizacionCoordinador>().WithMany()
            .HasForeignKey(v => new { v.CoordinadorId, v.ProgramaId, v.FechaInicioAutorizacion })
            .HasPrincipalKey(a => new { a.CoordinadorId, a.ProgramaId, a.FechaInicio })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
