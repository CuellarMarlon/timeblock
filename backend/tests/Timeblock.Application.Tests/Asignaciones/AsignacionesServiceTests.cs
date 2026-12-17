using Timeblock.Application.Asignaciones;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Tests.Horarios;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Asignaciones;

public sealed class AsignacionesServiceTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private readonly FakeAsignacionRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly HorarioAsignable _horario;

    public AsignacionesServiceTests()
    {
        _repositorio.Coordinadores.Add(_coordinador);
        _repositorio.Autorizaciones.Add(new AutorizacionCoordinador(
            _coordinador, _programa, new DateOnly(2026, 9, 1), fechaFin: null,
            puedeGenerar: false, puedeValidar: true));
        _horario = _repositorio.AgregarHorario(_programa);
    }

    private AsignacionesService Servicio(DateTimeOffset? ahora = null) =>
        new(_repositorio, new RelojFijo(ahora ?? Ahora));

    private Task<IReadOnlyList<ResultadoAsignacion>> Asignar(
        Guid horarioId,
        params Guid[] estudiantes) =>
        Servicio().AsignarAsync(
            horarioId, new AsignarHorarioCommand(_coordinador, estudiantes), CancellationToken.None);

    // ---------------------------------------------------------------- Asignar

    [Fact]
    public async Task TieneAsignacion_ExigeEstudianteYHorarioYConservaElHistorial()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        await Asignar(_horario.Id, estudiante);
        HorarioAsignable otro = _repositorio.AgregarHorario(_programa);
        Assert.True(await Servicio().TieneAsignacionAsync(estudiante, _horario.Id, CancellationToken.None));
        Assert.False(await Servicio().TieneAsignacionAsync(Guid.NewGuid(), _horario.Id, CancellationToken.None));
        Assert.False(await Servicio().TieneAsignacionAsync(estudiante, otro.Id, CancellationToken.None));

        await Servicio(Ahora.AddDays(1)).CerrarAsync(
            _horario.Id, estudiante, new CerrarAsignacionCommand(_coordinador), CancellationToken.None);
        Assert.True(await Servicio(Ahora.AddDays(2)).TieneAsignacionAsync(estudiante, _horario.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Asignar_AVariosMatriculados_CreaUnaAsignacionAbiertaPorEstudiante()
    {
        Guid ana = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid luis = _repositorio.AgregarEstudianteMatriculado(_programa);

        IReadOnlyList<ResultadoAsignacion> resultados = await Asignar(_horario.Id, ana, luis, ana);

        Assert.Equal([ana, luis], resultados.Select(r => r.EstudianteId));
        Assert.All(resultados, r => Assert.True(r.Asignada));
        Assert.All(_repositorio.Asignaciones, a =>
        {
            Assert.Equal(_horario.Id, a.HorarioId);
            Assert.Equal(Ahora, a.FechaAsignacion);
            Assert.True(a.EstaAbierta);
        });
        Assert.Equal(2, _repositorio.Asignaciones.Count);
    }

    [Fact]
    public async Task Asignar_ConEstudiantesQueNoCumplen_AsignaLosDemasEInformaElMotivo()
    {
        Guid valido = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid inexistente = Guid.NewGuid();
        Guid noMatriculado = Guid.NewGuid();
        _repositorio.Estudiantes.Add(noMatriculado);
        Guid rechazadoEnBase = _repositorio.AgregarEstudianteMatriculado(_programa);
        _repositorio.RechazosAlGuardar.Add(rechazadoEnBase, "Rechazado por PostgreSQL.");

        IReadOnlyList<ResultadoAsignacion> resultados =
            await Asignar(_horario.Id, valido, inexistente, noMatriculado, rechazadoEnBase);

        Assert.True(resultados[0].Asignada);
        Assert.Equal(AsignacionesService.MotivoEstudianteInexistente, resultados[1].Motivo);
        Assert.Equal(AsignacionesService.MotivoNoMatriculado, resultados[2].Motivo);
        Assert.Equal("Rechazado por PostgreSQL.", resultados[3].Motivo);
        Assert.Equal(valido, Assert.Single(_repositorio.Asignaciones).EstudianteId);
    }

    [Fact]
    public async Task Asignar_ConOtroHorarioVigenteDelMismoProgramaYPeriodo_SeRechazaPorRii08()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        HorarioAsignable otro = _repositorio.AgregarHorario(_programa);
        await Asignar(otro.Id, estudiante);

        ResultadoAsignacion resultado = Assert.Single(await Asignar(_horario.Id, estudiante));

        Assert.False(resultado.Asignada);
        Assert.Equal(AsignacionesService.MotivoOtroHorarioVigente, resultado.Motivo);
    }

    [Fact]
    public async Task Asignar_ConOtroHorarioDeOtroPeriodoOPrograma_SePermite()
    {
        Guid otroPrograma = Guid.NewGuid();
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        _repositorio.Matriculas.Add((estudiante, otroPrograma));
        await Asignar(_repositorio.AgregarHorario(_programa, "2027-2028").Id, estudiante);
        _repositorio.Asignaciones.Add(AsignacionHorario.Crear(
            estudiante, _repositorio.AgregarHorario(otroPrograma).Id, Ahora.AddDays(-1)));

        ResultadoAsignacion resultado = Assert.Single(await Asignar(_horario.Id, estudiante));

        Assert.True(resultado.Asignada);
    }

    [Fact]
    public async Task Asignar_ElMismoHorarioAbierto_SeRechazaYTrasCerrarloSePuedeVolverAAsignar()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        await Asignar(_horario.Id, estudiante);

        ResultadoAsignacion repetida = Assert.Single(await Asignar(_horario.Id, estudiante));
        await Servicio(Ahora.AddDays(5)).CerrarAsync(
            _horario.Id, estudiante, new CerrarAsignacionCommand(_coordinador), CancellationToken.None);
        ResultadoAsignacion nueva = Assert.Single(await Servicio(Ahora.AddDays(5)).AsignarAsync(
            _horario.Id, new AsignarHorarioCommand(_coordinador, [estudiante]), CancellationToken.None));

        Assert.Equal(AsignacionesService.MotivoYaAsignado, repetida.Motivo);
        Assert.True(nueva.Asignada);
        Assert.Equal(2, _repositorio.Asignaciones.Count);
    }

    [Fact]
    public async Task Asignar_TrasCerrarOtroHorarioDelMismoProgramaEnElMismoInstante_SePermite()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        HorarioAsignable otro = _repositorio.AgregarHorario(_programa);
        await Asignar(otro.Id, estudiante);
        AsignacionesService despues = Servicio(Ahora.AddDays(3));

        await despues.CerrarAsync(otro.Id, estudiante, new CerrarAsignacionCommand(_coordinador), CancellationToken.None);
        ResultadoAsignacion resultado = Assert.Single(await despues.AsignarAsync(
            _horario.Id, new AsignarHorarioCommand(_coordinador, [estudiante]), CancellationToken.None));

        Assert.True(resultado.Asignada);
    }

    [Fact]
    public async Task Asignar_HorarioNoAprobado_EsConflictoSinGuardar()
    {
        HorarioAsignable horario = _repositorio.AgregarHorario(_programa, estado: EstadoHorario.Generado);
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);

        await Assert.ThrowsAsync<ResourceConflictException>(() => Asignar(horario.Id, estudiante));

        Assert.Empty(_repositorio.Asignaciones);
    }

    [Fact]
    public async Task Asignar_CoordinadorSinAutorizacionVigente_EsAutorizacionDeNegocio()
    {
        Guid otro = Guid.NewGuid();
        _repositorio.Coordinadores.Add(otro);
        _repositorio.Autorizaciones.Add(new AutorizacionCoordinador(
            otro, _programa, new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30),
            puedeGenerar: true, puedeValidar: true));
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);

        var error = await Assert.ThrowsAsync<DomainException>(() => Servicio().AsignarAsync(
            _horario.Id, new AsignarHorarioCommand(otro, [estudiante]), CancellationToken.None));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
        Assert.Empty(_repositorio.Asignaciones);
    }

    [Fact]
    public async Task Asignar_ReferenciasInexistentes_NoEncontrado()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Asignar(Guid.NewGuid(), estudiante));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().AsignarAsync(
            _horario.Id, new AsignarHorarioCommand(Guid.NewGuid(), [estudiante]), CancellationToken.None));
    }

    public static TheoryData<Guid, Guid[]?> SolicitudesInvalidas => new()
    {
        { Guid.Empty, [Guid.NewGuid()] },
        { Guid.NewGuid(), null },
        { Guid.NewGuid(), [] },
        { Guid.NewGuid(), [Guid.NewGuid(), Guid.Empty] },
    };

    [Theory]
    [MemberData(nameof(SolicitudesInvalidas))]
    public async Task Asignar_SolicitudInvalida_EsSolicitudInvalida(Guid coordinador, Guid[]? estudiantes)
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().AsignarAsync(
            _horario.Id, new AsignarHorarioCommand(coordinador, estudiantes), CancellationToken.None));
    }

    // ----------------------------------------------------------------- Cerrar

    [Fact]
    public async Task Cerrar_GuardaLaFechaDeFinYConservaLaAsignacion()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        await Asignar(_horario.Id, estudiante);

        AsignacionDetalle cerrada = await Servicio(Ahora.AddDays(7)).CerrarAsync(
            _horario.Id, estudiante, new CerrarAsignacionCommand(_coordinador), CancellationToken.None);

        Assert.Equal(Ahora.AddDays(7), cerrada.Asignacion.FechaFinAsignacion);
        Assert.Equal(_programa, cerrada.ProgramaId);
        Assert.Same(cerrada.Asignacion, Assert.Single(_repositorio.Asignaciones));
    }

    [Fact]
    public async Task Cerrar_SinAsignacionAbierta_NoEncontrado()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().CerrarAsync(
            _horario.Id, estudiante, new CerrarAsignacionCommand(_coordinador), CancellationToken.None));
    }

    // ---------------------------------------------------------------- Listar

    [Fact]
    public async Task Listar_FiltraVigentesYCerradas()
    {
        Guid ana = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid luis = _repositorio.AgregarEstudianteMatriculado(_programa);
        await Asignar(_horario.Id, ana, luis);
        await Servicio(Ahora.AddDays(1)).CerrarAsync(
            _horario.Id, luis, new CerrarAsignacionCommand(_coordinador), CancellationToken.None);
        AsignacionesService despues = Servicio(Ahora.AddDays(2));

        var todas = await despues.ListarPorHorarioAsync(_horario.Id, null, null, null, CancellationToken.None);
        var vigentes = await despues.ListarPorHorarioAsync(_horario.Id, true, null, null, CancellationToken.None);
        var cerradas = await despues.ListarPorEstudianteAsync(luis, false, null, null, CancellationToken.None);

        Assert.Equal(2, todas.TotalItems);
        Assert.Equal(ana, Assert.Single(vigentes.Items).Asignacion.EstudianteId);
        Assert.Equal(luis, Assert.Single(cerradas.Items).Asignacion.EstudianteId);
    }

    [Fact]
    public async Task Listar_ReferenciaInexistente_NoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().ListarPorHorarioAsync(
            Guid.NewGuid(), null, null, null, CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().ListarPorEstudianteAsync(
            Guid.NewGuid(), null, null, null, CancellationToken.None));
    }
}
