using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence.Configurations;

public sealed class AsistenciaConfiguration : IEntityTypeConfiguration<Asistencia>
{
    public void Configure(EntityTypeBuilder<Asistencia> builder)
    {
        builder.ToTable("ASISTENCIA", t => t.HasCheckConstraint("CK_ASISTENCIA_Estado",
            "\"estadoAsistencia\" IN ('PRESENTE', 'AUSENTE', 'TARDANZA', 'AUSENCIA_JUSTIFICADA')"));
        builder.HasKey(a => new { a.EstudianteId, a.HorarioId, a.BloqueId, a.Fecha });
        builder.Property(a => a.EstudianteId).HasColumnName("idEstudiante");
        builder.Property(a => a.HorarioId).HasColumnName("idHorario");
        builder.Property(a => a.BloqueId).HasColumnName("idBloque");
        builder.Property(a => a.Fecha).HasColumnName("fecha");
        builder.Property(a => a.Estado).HasColumnName("estadoAsistencia")
            .HasConversion(e => ATexto(e), v => DeTexto(v)).IsRequired();
        builder.Property(a => a.FechaRegistro).HasColumnName("fechaRegistro").HasColumnType("timestamp with time zone").IsRequired();
        builder.HasOne<EstudiantePerfilRecord>().WithMany().HasForeignKey(a => a.EstudianteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BloqueEnHorario>().WithMany().HasForeignKey(a => new { a.HorarioId, a.BloqueId, a.Fecha })
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static string ATexto(EstadoAsistencia estado) => estado switch
    {
        EstadoAsistencia.Presente => "PRESENTE",
        EstadoAsistencia.Ausente => "AUSENTE",
        EstadoAsistencia.Tardanza => "TARDANZA",
        EstadoAsistencia.AusenciaJustificada => "AUSENCIA_JUSTIFICADA",
        _ => throw new ArgumentOutOfRangeException(nameof(estado))
    };

    private static EstadoAsistencia DeTexto(string texto) => texto switch
    {
        "PRESENTE" => EstadoAsistencia.Presente,
        "AUSENTE" => EstadoAsistencia.Ausente,
        "TARDANZA" => EstadoAsistencia.Tardanza,
        "AUSENCIA_JUSTIFICADA" => EstadoAsistencia.AusenciaJustificada,
        _ => throw new ArgumentOutOfRangeException(nameof(texto))
    };
}
