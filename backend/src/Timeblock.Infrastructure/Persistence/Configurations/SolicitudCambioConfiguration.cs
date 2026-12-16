using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Infrastructure.Persistence.Configurations;

/// <summary>
/// SOLICITUD_CAMBIO (§7.2.20). RII06, el apoyo y las transiciones de estado se
/// comprueban con el trigger de la migración <c>SolicitudesCambio</c>; el
/// resolutor y RII07, con el de <c>ResolucionSolicitudesCambio</c>.
/// </summary>
public sealed class SolicitudCambioConfiguration : IEntityTypeConfiguration<SolicitudCambio>
{
    public const string IndiceSolicitudActiva = "UX_SOLICITUD_CAMBIO_Activa";

    private const string Activa = "\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION')";

    public void Configure(EntityTypeBuilder<SolicitudCambio> builder)
    {
        builder.ToTable("SOLICITUD_CAMBIO", table =>
        {
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_Estado",
                "\"estadoSolicitud\" IN ('PENDIENTE', 'EN_REVISION', 'APROBADA', 'RECHAZADA', 'CANCELADA')");
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_Motivo",
                $"btrim(\"motivo\") <> '' AND char_length(\"motivo\") <= {SolicitudCambio.LongitudMaximaMotivo}");
            // Una solicitud activa no tiene datos de resolución; una concluida
            // tiene fecha de resolución, posterior a la de solicitud.
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_Resolucion",
                $"({Activa} AND \"fechaResolucion\" IS NULL AND \"resultado\" IS NULL " +
                "AND \"idCoordinadorResolutor\" IS NULL AND \"idHorarioNuevo\" IS NULL) " +
                $"OR (NOT ({Activa}) AND \"fechaResolucion\" IS NOT NULL " +
                "AND \"fechaResolucion\" >= \"fechaSolicitud\")");
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_Resuelta",
                "\"estadoSolicitud\" NOT IN ('APROBADA', 'RECHAZADA') " +
                "OR (\"resultado\" IS NOT NULL AND btrim(\"resultado\") <> '' AND \"idCoordinadorResolutor\" IS NOT NULL)");
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_Resultado",
                "\"resultado\" IS NULL OR (btrim(\"resultado\") <> '' " +
                $"AND char_length(\"resultado\") <= {SolicitudCambio.LongitudMaximaResultado})");
            table.HasCheckConstraint(
                "CK_SOLICITUD_CAMBIO_HorarioNuevo",
                "(\"estadoSolicitud\" = 'APROBADA') = (\"idHorarioNuevo\" IS NOT NULL) " +
                "AND (\"idHorarioNuevo\" IS NULL OR \"idHorarioNuevo\" <> \"idHorarioOriginal\")");
        });

        builder.HasKey(solicitud => solicitud.Id).HasName("PK_SOLICITUD_CAMBIO");
        builder.Property(solicitud => solicitud.Id).HasColumnName("idSolicitud").ValueGeneratedNever();
        builder.Property(solicitud => solicitud.FechaSolicitud)
            .HasColumnName("fechaSolicitud")
            .HasColumnType("timestamp with time zone")
            .IsRequired();
        builder.Property(solicitud => solicitud.Estado)
            .HasColumnName("estadoSolicitud")
            .HasConversion(estado => ToDatabase(estado), valor => FromDatabase(valor))
            .IsRequired();
        builder.Property(solicitud => solicitud.Motivo)
            .HasColumnName("motivo")
            .HasColumnType("text")
            .IsRequired();
        builder.Property(solicitud => solicitud.FechaResolucion)
            .HasColumnName("fechaResolucion")
            .HasColumnType("timestamp with time zone");
        builder.Property(solicitud => solicitud.Resultado)
            .HasColumnName("resultado")
            .HasColumnType("text");
        builder.Property(solicitud => solicitud.EstudianteId).HasColumnName("idEstudiante").IsRequired();
        builder.Property(solicitud => solicitud.HorarioOriginalId).HasColumnName("idHorarioOriginal").IsRequired();
        builder.Property(solicitud => solicitud.HorarioNuevoId).HasColumnName("idHorarioNuevo");
        builder.Property(solicitud => solicitud.CoordinadorApoyoId).HasColumnName("idCoordinadorApoyo");
        builder.Property(solicitud => solicitud.CoordinadorResolutorId).HasColumnName("idCoordinadorResolutor");
        builder.Ignore(solicitud => solicitud.EstaActiva);

        builder.HasOne<EstudiantePerfilRecord>()
            .WithMany()
            .HasForeignKey(solicitud => solicitud.EstudianteId)
            .HasConstraintName("FK_SOLICITUD_CAMBIO_ESTUDIANTE_idEstudiante")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Horario>()
            .WithMany()
            .HasForeignKey(solicitud => solicitud.HorarioOriginalId)
            .HasConstraintName("FK_SOLICITUD_CAMBIO_HORARIO_idHorarioOriginal")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Horario>()
            .WithMany()
            .HasForeignKey(solicitud => solicitud.HorarioNuevoId)
            .HasConstraintName("FK_SOLICITUD_CAMBIO_HORARIO_idHorarioNuevo")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CoordinadorPerfilRecord>()
            .WithMany()
            .HasForeignKey(solicitud => solicitud.CoordinadorApoyoId)
            .HasConstraintName("FK_SOLICITUD_CAMBIO_COORDINADOR_idCoordinadorApoyo")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CoordinadorPerfilRecord>()
            .WithMany()
            .HasForeignKey(solicitud => solicitud.CoordinadorResolutorId)
            .HasConstraintName("FK_SOLICITUD_CAMBIO_COORDINADOR_idCoordinadorResolutor")
            .OnDelete(DeleteBehavior.Restrict);

        // Una sola solicitud activa por estudiante y horario original, también
        // ante altas simultáneas.
        builder.HasIndex(solicitud => new { solicitud.EstudianteId, solicitud.HorarioOriginalId })
            .IsUnique()
            .HasFilter(Activa)
            .HasDatabaseName(IndiceSolicitudActiva);
        builder.HasIndex(solicitud => new { solicitud.EstudianteId, solicitud.FechaSolicitud })
            .HasDatabaseName("IX_SOLICITUD_CAMBIO_Estudiante_Fecha");
        builder.HasIndex(solicitud => solicitud.HorarioOriginalId)
            .HasDatabaseName("IX_SOLICITUD_CAMBIO_idHorarioOriginal");
        builder.HasIndex(solicitud => solicitud.HorarioNuevoId)
            .HasDatabaseName("IX_SOLICITUD_CAMBIO_idHorarioNuevo");
        builder.HasIndex(solicitud => solicitud.CoordinadorApoyoId)
            .HasDatabaseName("IX_SOLICITUD_CAMBIO_idCoordinadorApoyo");
        builder.HasIndex(solicitud => solicitud.CoordinadorResolutorId)
            .HasDatabaseName("IX_SOLICITUD_CAMBIO_idCoordinadorResolutor");
    }

    public static string ToDatabase(EstadoSolicitud estado) => estado switch
    {
        EstadoSolicitud.Pendiente => "PENDIENTE",
        EstadoSolicitud.EnRevision => "EN_REVISION",
        EstadoSolicitud.Aprobada => "APROBADA",
        EstadoSolicitud.Rechazada => "RECHAZADA",
        EstadoSolicitud.Cancelada => "CANCELADA",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static EstadoSolicitud FromDatabase(string valor) => valor switch
    {
        "PENDIENTE" => EstadoSolicitud.Pendiente,
        "EN_REVISION" => EstadoSolicitud.EnRevision,
        "APROBADA" => EstadoSolicitud.Aprobada,
        "RECHAZADA" => EstadoSolicitud.Rechazada,
        "CANCELADA" => EstadoSolicitud.Cancelada,
        _ => throw new ArgumentOutOfRangeException(nameof(valor)),
    };
}
