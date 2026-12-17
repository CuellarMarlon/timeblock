using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Infrastructure.Persistence.Configurations;

/// <summary>
/// ESQUEMA_LLAVE (R16, §6.6, §6.9.2 y §7.2.21): contiene la clave candidata
/// del esquema universal y se materializa como relación física. Cada columna
/// referencia la relación base que identifica por sí sola; las que solo forman
/// parte de una clave compuesta se refieren a FECHA. El análisis está en
/// <c>docs/revisiones/esquema-llave-m6.md</c>.
/// </summary>
public sealed class EsquemaLlaveConfiguration
    : IEntityTypeConfiguration<EsquemaLlaveRecord>
{
    public void Configure(EntityTypeBuilder<EsquemaLlaveRecord> builder)
    {
        builder.ToTable("ESQUEMA_LLAVE", table => table.HasComment(
            "R16: clave candidata del esquema universal (§6.6). Se conserva para la pérdida nula de unión " +
            "de la descomposición formal; ningún caso de uso la alimenta (docs/revisiones/esquema-llave-m6.md)."));

        builder.HasKey(clave => new
        {
            clave.IdPersona,
            clave.IdCoordinador,
            clave.FechaInicio,
            clave.Fecha,
            clave.FechaAsignacion,
            clave.IdBloque,
            clave.IdValidacion,
            clave.IdRevision,
            clave.IdSolicitud
        });

        builder.Property(clave => clave.IdPersona)
            .HasColumnName("idPersona");
        builder.Property(clave => clave.IdCoordinador)
            .HasColumnName("idCoordinador");
        builder.Property(clave => clave.FechaInicio)
            .HasColumnName("fechaInicio");
        builder.Property(clave => clave.Fecha)
            .HasColumnName("fecha");
        builder.Property(clave => clave.FechaAsignacion)
            .HasColumnName("fechaAsignacion")
            .HasColumnType("timestamp with time zone");
        builder.Property(clave => clave.IdBloque)
            .HasColumnName("idBloque");
        builder.Property(clave => clave.IdValidacion)
            .HasColumnName("idValidacion");
        builder.Property(clave => clave.IdRevision)
            .HasColumnName("idRevision");
        builder.Property(clave => clave.IdSolicitud)
            .HasColumnName("idSolicitud");

        // R16 conserva todas las columnas y la clave compuesta del diseño.
        // fechaAsignacion no referencia HORARIO_ESTUDIANTE: su clave es
        // (idEstudiante, idHorario, fechaAsignacion) y R16 no tiene las otras
        // dos columnas. Por lo mismo, (idCoordinador, fechaInicio) no
        // referencia COORDINADOR_EN_PROGRAMA, cuya clave incluye idPrograma,
        // ni (idBloque, fecha) una impartición, que necesita idHorario.
        builder.HasOne<PersonaRecord>()
            .WithMany()
            .HasForeignKey(clave => clave.IdPersona)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CoordinadorPerfilRecord>()
            .WithMany()
            .HasForeignKey(clave => clave.IdCoordinador)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FechaRecord>()
            .WithMany()
            .HasForeignKey(clave => clave.FechaInicio)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FechaRecord>()
            .WithMany()
            .HasForeignKey(clave => clave.Fecha)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BloqueContenido>()
            .WithMany()
            .HasForeignKey(clave => clave.IdBloque)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ValidacionHorario>()
            .WithMany()
            .HasForeignKey(clave => clave.IdValidacion)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Revision>()
            .WithMany()
            .HasForeignKey(clave => clave.IdRevision)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SolicitudCambio>()
            .WithMany()
            .HasForeignKey(clave => clave.IdSolicitud)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
