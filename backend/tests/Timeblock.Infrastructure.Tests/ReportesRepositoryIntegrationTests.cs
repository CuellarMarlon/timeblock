using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Analitica;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Personas;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Matriculas;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// Reportes de horarios y bloques (M6-23) contra PostgreSQL: traducción de las
/// consultas, alcance del coordinador aplicado antes de agregar y conteo de una
/// fila de <c>BLOQUE_EN_HORARIO</c> como una impartición.
/// Los horarios finales (<c>APROBADO</c>) se llevan a ese estado con el flujo
/// real de revisión, porque la base no permite cambiar el estado a mano. La
/// limpieza desactiva un instante el congelado de la programación y la
/// inmutabilidad de las revisiones.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class ReportesRepositoryIntegrationTests
{
    private static readonly PeriodoAcademico Periodo =
        new(new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 31));

    private static readonly DateOnly InicioAutorizacion = new(2031, 3, 1);
    private static readonly DateOnly FinAutorizacionCorta = new(2031, 3, 5);
    private static readonly DateOnly Vigencia = new(2031, 3, 10);

    private static readonly DateTimeOffset Creacion =
        new(2031, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!)
            .Options;

    private sealed record Escenario(
        Guid ProgramaA,
        Guid ProgramaB,
        Guid ProgramaC,
        Guid AsignaturaA,
        Guid AsignaturaB,
        Guid AsignaturaC,
        BloqueContenido TeoriaA,
        BloqueContenido PracticaA,
        BloqueContenido LaboratorioA,
        BloqueContenido TeoriaB,
        BloqueContenido PracticaB,
        BloqueContenido TeoriaC,
        Guid Coordinador,
        Guid CoordinadorDos,
        Guid CoordinadorSinPermisos,
        Guid Jefe)
    {
        public Guid[] Programas => [ProgramaA, ProgramaB, ProgramaC];

        public Guid[] Asignaturas => [AsignaturaA, AsignaturaB, AsignaturaC];

        public BloqueContenido[] Bloques =>
            [TeoriaA, PracticaA, LaboratorioA, TeoriaB, PracticaB, TeoriaC];

        public Guid[] Coordinadores => [Coordinador, CoordinadorDos, CoordinadorSinPermisos];
    }

    private sealed class Limpieza
    {
        public List<Guid> Horarios { get; } = [];
    }

    /// <summary>
    /// Dos programas con autorización vigente y uno con una autorización que ya
    /// terminó, para comprobar el alcance por programa.
    /// </summary>
    private static async Task<Escenario> CrearEscenarioAsync(TimeblockDbContext db)
    {
        string sufijo = Guid.NewGuid().ToString("N")[..8];
        var personas = new PersonasService(new PersonaRepository(db));

        Guid coordinador = (await personas.CrearAsync(
            new CrearPersonaCommand(
                $"Coordinadora reportes {sufijo}",
                new PerfilCoordinadorCrearCommand("Bases de datos")),
            CancellationToken.None)).Id;
        Guid coordinadorDos = (await personas.CrearAsync(
            new CrearPersonaCommand(
                $"Coordinador auxiliar {sufijo}",
                new PerfilCoordinadorCrearCommand("Bases de datos")),
            CancellationToken.None)).Id;
        Guid coordinadorSinPermisos = (await personas.CrearAsync(
            new CrearPersonaCommand(
                $"Coordinador sin permisos {sufijo}",
                new PerfilCoordinadorCrearCommand("Bases de datos")),
            CancellationToken.None)).Id;
        Guid jefe = (await personas.CrearAsync(
            new CrearPersonaCommand(
                $"Jefe reportes {sufijo}",
                new PerfilJefeDepartamentoCrearCommand()),
            CancellationToken.None)).Id;

        Asignatura asignaturaA = Asignatura.Crear(Guid.NewGuid(), $"Bases de datos A {sufijo}");
        Asignatura asignaturaB = Asignatura.Crear(Guid.NewGuid(), $"Bases de datos B {sufijo}");
        Asignatura asignaturaC = Asignatura.Crear(Guid.NewGuid(), $"Bases de datos C {sufijo}");
        ProgramaAcademico programaA = ProgramaAcademico.Crear(
            Guid.NewGuid(), $"Informática A {sufijo}", "Plan 2031");
        ProgramaAcademico programaB = ProgramaAcademico.Crear(
            Guid.NewGuid(), $"Informática B {sufijo}", "Plan 2031");
        ProgramaAcademico programaC = ProgramaAcademico.Crear(
            Guid.NewGuid(), $"Informática C {sufijo}", "Plan 2031");
        programaA.AsociarAsignatura(asignaturaA.Id);
        programaB.AsociarAsignatura(asignaturaB.Id);
        programaC.AsociarAsignatura(asignaturaC.Id);
        db.Asignaturas.AddRange(asignaturaA, asignaturaB, asignaturaC);
        db.Programas.AddRange(programaA, programaB, programaC);

        BloqueContenido teoriaA = BloqueContenido.Crear(
            $"Teoría A {sufijo}", TipoActividad.Teoria, NivelComplejidad.Bajo,
            asignaturaA.Id, coordinador);
        BloqueContenido practicaA = BloqueContenido.Crear(
            $"Práctica A {sufijo}", TipoActividad.Practica, NivelComplejidad.Medio,
            asignaturaA.Id, coordinador);
        BloqueContenido laboratorioA = BloqueContenido.Crear(
            $"Laboratorio A {sufijo}", TipoActividad.Laboratorio, NivelComplejidad.Alto,
            asignaturaA.Id, coordinador);
        BloqueContenido teoriaB = BloqueContenido.Crear(
            $"Teoría B {sufijo}", TipoActividad.Teoria, NivelComplejidad.Medio,
            asignaturaB.Id, coordinador);
        BloqueContenido practicaB = BloqueContenido.Crear(
            $"Práctica B {sufijo}", TipoActividad.Practica, NivelComplejidad.Medio,
            asignaturaB.Id, coordinador);
        BloqueContenido teoriaC = BloqueContenido.Crear(
            $"Teoría C {sufijo}", TipoActividad.Teoria, NivelComplejidad.Medio,
            asignaturaC.Id, coordinador);
        teoriaA.AsociarPrograma(programaA);
        practicaA.AsociarPrograma(programaA);
        laboratorioA.AsociarPrograma(programaA);
        teoriaB.AsociarPrograma(programaB);
        practicaB.AsociarPrograma(programaB);
        teoriaC.AsociarPrograma(programaC);
        db.Bloques.AddRange(teoriaA, practicaA, laboratorioA, teoriaB, practicaB, teoriaC);
        await db.SaveChangesAsync();

        await personas.CrearAutorizacionAsync(
            coordinador, programaA.Id, InicioAutorizacion, null, true, true, CancellationToken.None);
        await personas.CrearAutorizacionAsync(
            coordinador, programaB.Id, InicioAutorizacion, null, true, true, CancellationToken.None);
        await personas.CrearAutorizacionAsync(
            coordinador, programaC.Id, InicioAutorizacion, FinAutorizacionCorta, true, true,
            CancellationToken.None);
        // El segundo coordinador valida en A; el tercero atiende A sin permisos.
        await personas.CrearAutorizacionAsync(
            coordinadorDos, programaA.Id, InicioAutorizacion, null, true, true, CancellationToken.None);
        await personas.CrearAutorizacionAsync(
            coordinadorSinPermisos, programaA.Id, InicioAutorizacion, null, false, false,
            CancellationToken.None);
        db.ChangeTracker.Clear();

        return new Escenario(
            programaA.Id, programaB.Id, programaC.Id,
            asignaturaA.Id, asignaturaB.Id, asignaturaC.Id,
            teoriaA, practicaA, laboratorioA, teoriaB, practicaB, teoriaC,
            coordinador, coordinadorDos, coordinadorSinPermisos, jefe);
    }

    private static async Task<Guid> SembrarHorarioAsync(
        TimeblockDbContext db,
        Escenario escenario,
        Guid programaId,
        ParametrosGeneracion? parametros,
        IReadOnlyList<(BloqueContenido Bloque, DateOnly Fecha)> imparticiones,
        DateTimeOffset creacion,
        bool aprobado,
        Limpieza limpieza)
    {
        AutorizacionCoordinador autorizacion = await db.Autorizaciones.AsNoTracking()
            .Where(a => a.CoordinadorId == escenario.Coordinador && a.ProgramaId == programaId)
            .OrderByDescending(a => a.FechaInicio)
            .FirstAsync();
        Horario horario = parametros is null
            ? Horario.Crear(Guid.NewGuid(), creacion, Periodo.ToString(), programaId,
                escenario.Coordinador, autorizacion)
            : Horario.CrearGenerado(Guid.NewGuid(), creacion, Periodo, programaId,
                escenario.Coordinador, autorizacion, parametros);
        foreach ((BloqueContenido bloque, DateOnly fecha) in imparticiones)
            horario.AgregarBloque(bloque, fecha);

        await new HorarioRepository(db).AgregarAsync(horario, CancellationToken.None);
        limpieza.Horarios.Add(horario.Id);
        db.ChangeTracker.Clear();

        if (aprobado)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'EN_REVISION' WHERE \"idHorario\" = {horario.Id}");
            var revision = Revision.Crear(
                Guid.NewGuid(), horario.Id, escenario.Jefe, creacion.AddHours(1),
                DecisionRevision.Aprobado, "Aprobado en prueba", null);
            await new RevisionRepository(db).RegistrarAsync(revision, CancellationToken.None);
            db.ChangeTracker.Clear();
        }

        return horario.Id;
    }

    private static async Task SembrarValidacionAsync(
        TimeblockDbContext db,
        Guid horarioId,
        Guid programaId,
        Guid coordinadorId,
        DateTimeOffset fecha,
        string? observaciones)
    {
        DateOnly inicio = await db.Autorizaciones.AsNoTracking()
            .Where(a => a.CoordinadorId == coordinadorId && a.ProgramaId == programaId)
            .Select(a => a.FechaInicio)
            .SingleAsync();
        db.Validaciones.Add(ValidacionHorario.Crear(
            Guid.NewGuid(), horarioId, programaId, coordinadorId, inicio, fecha, observaciones));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static async Task LimpiarAsync(Escenario escenario, Limpieza limpieza)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] horarios = limpieza.Horarios.Distinct().ToArray();
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"REVISION\" DISABLE TRIGGER \"TR_REVISION_Inmutable\"");
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"BLOQUE_EN_HORARIO\" DISABLE TRIGGER \"TR_BH_CongelarHorario\"");
        try
        {
            if (horarios.Length > 0)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"VALIDACION\" WHERE \"idHorario\" = ANY({horarios})");
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"BLOQUE_EN_HORARIO\" WHERE \"idHorario\" = ANY({horarios})");
                // Los sustitutos apuntan a su revisión: se borran antes que ella.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"HORARIO\" WHERE \"idHorario\" = ANY({horarios}) AND \"idRevisionOrigen\" IS NOT NULL");
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"REVISION\" WHERE \"idHorario\" = ANY({horarios})");
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"HORARIO\" WHERE \"idHorario\" = ANY({horarios})");
            }

            Guid[] programas = escenario.Programas;
            Guid[] asignaturas = escenario.Asignaturas;
            Guid[] coordinadores = escenario.Coordinadores;
            Guid[] personas = [.. coordinadores, escenario.Jefe];
            Guid[] bloques = escenario.Bloques.Select(bloque => bloque.Id).ToArray();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"COORDINADOR_EN_PROGRAMA\" WHERE \"idCoordinador\" = ANY({coordinadores}) AND \"idPrograma\" = ANY({programas})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"BLOQUE_PROGRAMA\" WHERE \"idBloque\" = ANY({bloques})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"BLOQUE_CONTENIDO\" WHERE \"idBloque\" = ANY({bloques})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"PROGRAMA_ASIGNATURA\" WHERE \"idPrograma\" = ANY({programas})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"PROGRAMA_ACADEMICO\" WHERE \"idPrograma\" = ANY({programas})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"ASIGNATURA\" WHERE \"idAsignatura\" = ANY({asignaturas})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"COORDINADOR\" WHERE \"idCoordinador\" = ANY({coordinadores})");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"JEFE_DEPTO\" WHERE \"idJefeDepto\" = {escenario.Jefe}");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"PERSONA\" WHERE \"idPersona\" = ANY({personas})");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"REVISION\" ENABLE TRIGGER \"TR_REVISION_Inmutable\"");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE \"BLOQUE_EN_HORARIO\" ENABLE TRIGGER \"TR_BH_CongelarHorario\"");
        }
    }

    private static ParametrosGeneracion Parametros(
        int cantidad, decimal teoria, decimal practica, decimal laboratorio,
        NivelComplejidad complejidad) =>
        new(cantidad, teoria, practica, laboratorio, 1m, complejidad);

    private static IEnumerable<(BloqueContenido, DateOnly)> Veces(
        BloqueContenido bloque, params int[] dias) =>
        dias.Select(dia => (bloque, new DateOnly(2031, 3, dia)));

    [PostgreSqlFact]
    public async Task HorariosGenerados_FiltraSoloConParametrosYRespetaEstadoPeriodoYPagina()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            Guid aprobado = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(4, .5m, .25m, .25m, NivelComplejidad.Medio),
                Veces(escenario.TeoriaA, 10, 11)
                    .Concat(Veces(escenario.PracticaA, 12))
                    .Concat(Veces(escenario.LaboratorioA, 13))
                    .ToArray(),
                Creacion, aprobado: true, limpieza);
            Guid aprobadoDos = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(2, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 14), .. Veces(escenario.PracticaA, 15)],
                Creacion.AddMinutes(1), aprobado: true, limpieza);
            Guid generado = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 16)],
                Creacion.AddMinutes(2), aprobado: false, limpieza);
            Guid cancelado = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 17)],
                Creacion.AddMinutes(3), aprobado: false, limpieza);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'CANCELADO' WHERE \"idHorario\" = {cancelado}");
            db.ChangeTracker.Clear();
            Guid sinParametros = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                null, [.. Veces(escenario.TeoriaA, 18)],
                Creacion.AddMinutes(4), aprobado: true, limpieza);
            Guid enProgramaC = await SembrarHorarioAsync(db, escenario, escenario.ProgramaC,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaC, 2)],
                new DateTimeOffset(2031, 3, 2, 12, 0, 0, TimeSpan.Zero), aprobado: true, limpieza);

            var repositorio = new ReportesRepository(db);
            var todos = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA),
                PageRequest.Default, CancellationToken.None);

            Assert.Equal(4, todos.TotalItems);
            Assert.Equal([cancelado, generado, aprobadoDos, aprobado],
                todos.Items.Select(item => item.HorarioId).ToArray());
            Assert.DoesNotContain(todos.Items, item => item.HorarioId == sinParametros);
            Assert.All(todos.Items, item => Assert.Equal(escenario.ProgramaA, item.ProgramaId));
            Assert.StartsWith("Coordinadora reportes", todos.Items[0].CreadorNombre);
            Assert.StartsWith("Informática A", todos.Items[0].ProgramaNombre);
            Assert.Equal(Periodo.ToString(), todos.Items[0].PeriodoAcademico);

            var soloAprobados = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaA, Estado: EstadoHorario.Aprobado),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(2, soloAprobados.TotalItems);
            Assert.DoesNotContain(soloAprobados.Items, item => item.HorarioId == generado);

            var segundaPagina = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA),
                PageRequest.Create(2, 2), CancellationToken.None);
            Assert.Equal(4, segundaPagina.TotalItems);
            Assert.Equal([aprobadoDos, aprobado],
                segundaPagina.Items.Select(item => item.HorarioId).ToArray());

            var otroPeriodo = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaA, PeriodoAcademico: "01-04-2031 - 30-04-2031"),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(0, otroPeriodo.TotalItems);

            // El alcance se aplica en la consulta base: C ya no está vigente.
            var sinVigencia = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaC,
                    Alcance: new AlcanceReporte(escenario.Coordinador, Vigencia)),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(0, sinVigencia.TotalItems);

            var conVigencia = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaC,
                    Alcance: new AlcanceReporte(escenario.Coordinador, new DateOnly(2031, 3, 3))),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(enProgramaC, Assert.Single(conVigencia.Items).HorarioId);

            // El alcance depende de la autorización, no de puedeGenerar/puedeValidar.
            var sinPermisos = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaA,
                    Alcance: new AlcanceReporte(escenario.CoordinadorSinPermisos, Vigencia)),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(4, sinPermisos.TotalItems);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task BloquesMasImpartidos_CuentaUnaImparticionPorFilaYExcluyeHorariosNoAprobados()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(4, .5m, .25m, .25m, NivelComplejidad.Medio),
                Veces(escenario.TeoriaA, 10, 11)
                    .Concat(Veces(escenario.PracticaA, 12))
                    .Concat(Veces(escenario.LaboratorioA, 13))
                    .ToArray(),
                Creacion, aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(2, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 14), .. Veces(escenario.PracticaA, 15)],
                Creacion.AddMinutes(1), aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                null, [.. Veces(escenario.TeoriaA, 16)],
                Creacion.AddMinutes(2), aprobado: true, limpieza);
            // Un horario no aprobado no suma aunque repita el bloque más usado.
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(5, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 17, 18, 19, 20, 21)],
                Creacion.AddMinutes(3), aprobado: false, limpieza);

            var repositorio = new ReportesRepository(db);
            IReadOnlyList<BloqueMasImpartidoReporte> bloques =
                await repositorio.ListarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(escenario.ProgramaA),
                    CancellationToken.None);

            Assert.Equal(
                [escenario.TeoriaA.Id, escenario.PracticaA.Id, escenario.LaboratorioA.Id],
                bloques.Select(bloque => bloque.BloqueId).ToArray());
            Assert.Equal([4, 2, 1], bloques.Select(bloque => bloque.Imparticiones).ToArray());

            IReadOnlyList<BloqueMasImpartidoReporte> alto =
                await repositorio.ListarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(
                        escenario.ProgramaA, Complejidad: NivelComplejidad.Alto),
                    CancellationToken.None);
            Assert.Equal(escenario.LaboratorioA.Id, Assert.Single(alto).BloqueId);
            Assert.Equal(1, alto[0].Imparticiones);

            IReadOnlyList<BloqueMasImpartidoReporte> porAsignatura =
                await repositorio.ListarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(
                        escenario.ProgramaA, AsignaturaId: escenario.AsignaturaB),
                    CancellationToken.None);
            Assert.Empty(porAsignatura);

            IReadOnlyList<BloqueMasImpartidoReporte> limite =
                await repositorio.ListarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(escenario.ProgramaA, Limite: 1),
                    CancellationToken.None);
            Assert.Equal(escenario.TeoriaA.Id, Assert.Single(limite).BloqueId);

            IReadOnlyList<BloqueMasImpartidoReporte> fueraDeAlcance =
                await repositorio.ListarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(
                        escenario.ProgramaA,
                        Alcance: new AlcanceReporte(Guid.NewGuid(), Vigencia)),
                    CancellationToken.None);
            Assert.Empty(fueraDeAlcance);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task HorariosValidados_FiltraPorFechasYPorElAlcanceVigenteDelActor()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            Guid enA = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 10)], Creacion, aprobado: true, limpieza);
            Guid enB = await SembrarHorarioAsync(db, escenario, escenario.ProgramaB,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaB, 11)], Creacion.AddMinutes(1), aprobado: true, limpieza);
            Guid enC = await SembrarHorarioAsync(db, escenario, escenario.ProgramaC,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaC, 2)],
                new DateTimeOffset(2031, 3, 2, 12, 0, 0, TimeSpan.Zero), aprobado: true, limpieza);
            Guid deOtroCoordinador = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 18)], Creacion.AddMinutes(2), aprobado: true, limpieza);

            await SembrarValidacionAsync(db, enA, escenario.ProgramaA, escenario.Coordinador,
                new DateTimeOffset(2031, 3, 11, 9, 0, 0, TimeSpan.Zero), "Todo correcto");
            await SembrarValidacionAsync(db, enB, escenario.ProgramaB, escenario.Coordinador,
                new DateTimeOffset(2031, 3, 12, 9, 0, 0, TimeSpan.Zero), null);
            await SembrarValidacionAsync(db, enC, escenario.ProgramaC, escenario.Coordinador,
                new DateTimeOffset(2031, 3, 3, 9, 0, 0, TimeSpan.Zero), "Validado en plazo");
            await SembrarValidacionAsync(db, deOtroCoordinador, escenario.ProgramaA,
                escenario.CoordinadorDos,
                new DateTimeOffset(2031, 3, 13, 9, 0, 0, TimeSpan.Zero), "Otra revisión");

            var repositorio = new ReportesRepository(db);
            var todos = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(escenario.Coordinador),
                PageRequest.Default, CancellationToken.None);

            Assert.Equal(3, todos.TotalItems);
            Assert.Equal([enB, enA, enC], todos.Items.Select(item => item.HorarioId).ToArray());
            Assert.Equal("Todo correcto", todos.Items[1].Observaciones);
            Assert.StartsWith("Informática A", todos.Items[1].ProgramaNombre);

            // Solo las validaciones del coordinador pedido.
            var delOtro = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(escenario.CoordinadorDos),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(deOtroCoordinador, Assert.Single(delOtro.Items).HorarioId);
            Assert.Equal("Otra revisión", delOtro.Items[0].Observaciones);

            var unDia = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(
                    escenario.Coordinador,
                    Desde: new DateOnly(2031, 3, 11),
                    Hasta: new DateOnly(2031, 3, 11)),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(enA, Assert.Single(unDia.Items).HorarioId);

            var porPrograma = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(
                    escenario.Coordinador, ProgramaId: escenario.ProgramaB),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(enB, Assert.Single(porPrograma.Items).HorarioId);

            var segundaPagina = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(escenario.Coordinador),
                PageRequest.Create(2, 2), CancellationToken.None);
            Assert.Equal(enC, Assert.Single(segundaPagina.Items).HorarioId);

            // El alcance es del actor que consulta, no del coordinador filtrado.
            var vigente = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(
                    escenario.Coordinador,
                    Alcance: new AlcanceReporte(escenario.Coordinador, Vigencia)),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(2, vigente.TotalItems);
            Assert.DoesNotContain(vigente.Items, item => item.HorarioId == enC);

            var enPlazo = await repositorio.ListarHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(
                    escenario.Coordinador,
                    Alcance: new AlcanceReporte(
                        escenario.Coordinador, new DateOnly(2031, 3, 3))),
                PageRequest.Default, CancellationToken.None);
            Assert.Equal(3, enPlazo.TotalItems);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task ComparacionProgramas_AgregaSoloHorariosFinalesYEvaluEquilibrioConLosParametros()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            // A: un horario equilibrado, otro con proporciones incumplidas y otro sin parámetros.
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(4, .5m, .25m, .25m, NivelComplejidad.Medio),
                Veces(escenario.TeoriaA, 10, 11)
                    .Concat(Veces(escenario.PracticaA, 12))
                    .Concat(Veces(escenario.LaboratorioA, 13))
                    .ToArray(),
                Creacion, aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(2, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 14), .. Veces(escenario.PracticaA, 15)],
                Creacion.AddMinutes(1), aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                null, [.. Veces(escenario.TeoriaA, 16)],
                Creacion.AddMinutes(2), aprobado: true, limpieza);
            // Un horario no final no entra en la comparación.
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 17)],
                Creacion.AddMinutes(3), aprobado: false, limpieza);

            // B: un único horario equilibrado.
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaB,
                Parametros(2, .5m, .5m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaB, 10), .. Veces(escenario.PracticaB, 11)],
                Creacion, aprobado: true, limpieza);

            // C: solo se ve con la autorización vigente.
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaC,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaC, 2)],
                new DateTimeOffset(2031, 3, 2, 12, 0, 0, TimeSpan.Zero), aprobado: true, limpieza);

            var repositorio = new ReportesRepository(db);
            IReadOnlyList<ComparacionProgramaReporte> comparacion =
                await repositorio.CompararProgramasAsync(
                    new ReporteComparacionProgramasFilter(
                        [escenario.ProgramaB, escenario.ProgramaA]),
                    CancellationToken.None);

            Assert.Equal([escenario.ProgramaB, escenario.ProgramaA],
                comparacion.Select(programa => programa.ProgramaId).ToArray());

            ComparacionProgramaReporte b = comparacion[0];
            Assert.Equal(1, b.HorariosConsiderados);
            Assert.Equal(2, b.Imparticiones);
            Assert.Equal(1, b.Teoria);
            Assert.Equal(1, b.Practica);
            Assert.Equal(0, b.Laboratorio);
            Assert.Equal(2m, b.ComplejidadPromedio);
            Assert.Equal(NivelComplejidad.Medio, b.NivelComplejidad);
            Assert.True(b.Equilibrio.Equilibrado);
            Assert.Equal(1, b.Equilibrio.HorariosEvaluados);
            Assert.Equal(0, b.Equilibrio.HorariosSinParametros);
            Assert.Equal(1, b.Equilibrio.HorariosEnEquilibrio);
            DistribucionAsignaturaReporte asignaturaB = Assert.Single(b.PorAsignatura);
            Assert.Equal(escenario.AsignaturaB, asignaturaB.AsignaturaId);
            Assert.Equal(2, asignaturaB.Imparticiones);
            Assert.Equal(2, asignaturaB.BloquesDistintos);

            ComparacionProgramaReporte a = comparacion[1];
            Assert.Equal(3, a.HorariosConsiderados);
            Assert.Equal(7, a.Imparticiones);
            Assert.Equal(4, a.Teoria);
            Assert.Equal(2, a.Practica);
            Assert.Equal(1, a.Laboratorio);
            Assert.Equal(1.57m, a.ComplejidadPromedio);
            Assert.Equal(NivelComplejidad.Medio, a.NivelComplejidad);
            Assert.False(a.Equilibrio.Equilibrado);
            Assert.Equal(2, a.Equilibrio.HorariosEvaluados);
            Assert.Equal(1, a.Equilibrio.HorariosSinParametros);
            Assert.Equal(1, a.Equilibrio.HorariosConProporcionesCumplidas);
            Assert.Equal(2, a.Equilibrio.HorariosConComplejidadCumplida);
            Assert.Equal(1, a.Equilibrio.HorariosEnEquilibrio);
            Assert.Equal(4, a.PorComplejidad.Single(n => n.NivelComplejidad == NivelComplejidad.Bajo).Imparticiones);
            Assert.Equal(2, a.PorComplejidad.Single(n => n.NivelComplejidad == NivelComplejidad.Medio).Imparticiones);
            Assert.Equal(1, a.PorComplejidad.Single(n => n.NivelComplejidad == NivelComplejidad.Alto).Imparticiones);
            DistribucionAsignaturaReporte asignaturaA = Assert.Single(a.PorAsignatura);
            Assert.Equal(escenario.AsignaturaA, asignaturaA.AsignaturaId);
            Assert.Equal(7, asignaturaA.Imparticiones);
            Assert.Equal(3, asignaturaA.BloquesDistintos);

            // Con la autorización de C vencida, sus datos no se agregan.
            IReadOnlyList<ComparacionProgramaReporte> conAlcance =
                await repositorio.CompararProgramasAsync(
                    new ReporteComparacionProgramasFilter(
                        [escenario.ProgramaA, escenario.ProgramaC],
                        Alcance: new AlcanceReporte(escenario.Coordinador, Vigencia)),
                    CancellationToken.None);
            ComparacionProgramaReporte c = conAlcance[1];
            Assert.Equal(escenario.ProgramaC, c.ProgramaId);
            Assert.Equal(0, c.HorariosConsiderados);
            Assert.Equal(0, c.Imparticiones);
            Assert.Null(c.ComplejidadPromedio);
            Assert.Null(c.NivelComplejidad);
            Assert.False(c.Equilibrio.Equilibrado);

            // Con la autorización en plazo, el horario de C sí aparece.
            IReadOnlyList<ComparacionProgramaReporte> enPlazo =
                await repositorio.CompararProgramasAsync(
                    new ReporteComparacionProgramasFilter(
                        [escenario.ProgramaA, escenario.ProgramaC],
                        Alcance: new AlcanceReporte(
                            escenario.Coordinador, new DateOnly(2031, 3, 3))),
                    CancellationToken.None);
            Assert.Equal(1, enPlazo[1].HorariosConsiderados);
            Assert.Equal(1, enPlazo[1].Imparticiones);
            Assert.True(enPlazo[1].Equilibrio.Equilibrado);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    // ---- M6-24: ordenación (RF44) y conteos para gráficos (RF43) ---------------------------

    [PostgreSqlFact]
    public async Task HorariosGenerados_OrdenaCadaColumnaSobreTodoElConjuntoAntesDePaginar()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(4, .5m, .25m, .25m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 10), .. Veces(escenario.PracticaA, 11)],
                Creacion, aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(2, 1m, 0m, 0m, NivelComplejidad.Bajo),
                [.. Veces(escenario.TeoriaA, 14)], Creacion.AddMinutes(1), aprobado: true, limpieza);
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 0m, 1m, 0m, NivelComplejidad.Alto),
                [.. Veces(escenario.PracticaA, 16)], Creacion.AddMinutes(2), aprobado: false, limpieza);
            Guid cancelado = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(3, .25m, .25m, .5m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 17)], Creacion.AddMinutes(3), aprobado: false, limpieza);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'CANCELADO' WHERE \"idHorario\" = {cancelado}");
            db.ChangeTracker.Clear();

            var repositorio = new ReportesRepository(db);
            var sinOrden = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA), PageRequest.Default, CancellationToken.None);
            Assert.Equal(4, sinOrden.TotalItems);

            // Clave de cada columna calculada en memoria sobre los mismos datos. Los textos son
            // iguales en todas las filas, así que el orden lo deciden los empates (fecha desc, id).
            var claves = new Dictionary<string, Func<HorarioGeneradoReporte, IComparable>>
            {
                ["programaNombre"] = h => h.ProgramaNombre.Length,
                ["creadorNombre"] = h => h.CreadorNombre.Length,
                ["fechaCreacion"] = h => h.FechaCreacion,
                ["periodoAcademico"] = h => h.PeriodoAcademico.Length,
                ["estado"] = h => (int)h.Estado,
                ["parametros.cantidadImparticiones"] = h => h.CantidadImparticiones,
                ["parametros.proporciones.teoria"] = h => h.ProporcionTeoria,
                ["parametros.proporciones.practica"] = h => h.ProporcionPractica,
                ["parametros.proporciones.laboratorio"] = h => h.ProporcionLaboratorio,
                ["parametros.coberturaMinima"] = h => h.Cobertura,
                ["parametros.nivelComplejidad"] = h => (int)h.NivelComplejidad
            };
            Assert.Equal(ReporteColumnas.HorariosGenerados.Order().ToArray(), claves.Keys.Order().ToArray());

            foreach (string columna in ReporteColumnas.HorariosGenerados)
            {
                foreach (bool descendente in new[] { false, true })
                {
                    var resultado = await repositorio.ListarHorariosGeneradosAsync(
                        new ReporteHorariosGeneradosFilter(escenario.ProgramaA, Orden: new ReporteOrden(columna, descendente)),
                        PageRequest.Default, CancellationToken.None);

                    Func<HorarioGeneradoReporte, IComparable> clave = claves[columna];
                    IOrderedEnumerable<HorarioGeneradoReporte> primero = descendente
                        ? sinOrden.Items.OrderByDescending(clave)
                        : sinOrden.Items.OrderBy(clave);
                    Guid[] esperado = (columna == "fechaCreacion"
                            ? primero.ThenBy(h => h.HorarioId)
                            : primero.ThenByDescending(h => h.FechaCreacion).ThenBy(h => h.HorarioId))
                        .Select(h => h.HorarioId).ToArray();

                    Assert.Equal(esperado, resultado.Items.Select(h => h.HorarioId).ToArray());
                    Assert.Equal(4, resultado.TotalItems);
                }
            }

            // Las páginas de una en una reconstruyen el orden completo, sin huecos ni duplicados.
            var orden = new ReporteOrden("estado", true);
            var completo = await repositorio.ListarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA, Orden: orden),
                PageRequest.Default, CancellationToken.None);
            var porPaginas = new List<Guid>();
            for (int pagina = 1; pagina <= 4; pagina++)
            {
                var una = await repositorio.ListarHorariosGeneradosAsync(
                    new ReporteHorariosGeneradosFilter(escenario.ProgramaA, Orden: orden),
                    PageRequest.Create(pagina, 1), CancellationToken.None);
                porPaginas.AddRange(una.Items.Select(h => h.HorarioId));
            }
            Assert.Equal(completo.Items.Select(h => h.HorarioId).ToArray(), porPaginas.ToArray());

            // Los conteos de los gráficos cubren todo el conjunto filtrado.
            ResumenHorariosGenerados resumen = await repositorio.ObtenerResumenHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA), CancellationToken.None);
            Assert.Equal(4, resumen.PorEstado.Values.Sum());
            Assert.Equal(1, resumen.PorEstado[EstadoHorario.Cancelado]);
            Assert.Equal(4, resumen.PorComplejidad.Values.Sum());
            Assert.Equal(2, resumen.PorComplejidad[NivelComplejidad.Medio]);
            Assert.Equal(1, resumen.PorComplejidad[NivelComplejidad.Bajo]);
            Assert.Equal(1, resumen.PorComplejidad[NivelComplejidad.Alto]);

            ResumenHorariosGenerados soloCancelados = await repositorio.ObtenerResumenHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(escenario.ProgramaA, Estado: EstadoHorario.Cancelado),
                CancellationToken.None);
            Assert.Equal(1, soloCancelados.PorEstado.Values.Sum());

            // El alcance se aplica antes de contar: sin autorización vigente no hay nada que agregar.
            ResumenHorariosGenerados sinAcceso = await repositorio.ObtenerResumenHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(
                    escenario.ProgramaA,
                    Alcance: new AlcanceReporte(Guid.NewGuid(), Vigencia)),
                CancellationToken.None);
            Assert.Empty(sinAcceso.PorEstado);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task HorariosValidados_OrdenaConNulosAlFinalYAgregaPorMesYPrograma()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            Guid enA = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 10)], Creacion, aprobado: true, limpieza);
            Guid enB = await SembrarHorarioAsync(db, escenario, escenario.ProgramaB,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaB, 11)], Creacion.AddMinutes(1), aprobado: true, limpieza);
            Guid otroEnA = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 12)], Creacion.AddMinutes(2), aprobado: true, limpieza);

            await SembrarValidacionAsync(db, enA, escenario.ProgramaA, escenario.Coordinador,
                new DateTimeOffset(2031, 3, 11, 9, 0, 0, TimeSpan.Zero), "Beta");
            await SembrarValidacionAsync(db, enB, escenario.ProgramaB, escenario.Coordinador,
                new DateTimeOffset(2031, 3, 12, 9, 0, 0, TimeSpan.Zero), null);
            await SembrarValidacionAsync(db, otroEnA, escenario.ProgramaA, escenario.Coordinador,
                new DateTimeOffset(2031, 4, 2, 9, 0, 0, TimeSpan.Zero), "Alfa");

            var repositorio = new ReportesRepository(db);
            async Task<Guid[]> Ids(ReporteOrden? orden) =>
                (await repositorio.ListarHorariosValidadosAsync(
                    new ReporteHorariosValidadosFilter(escenario.Coordinador, Orden: orden),
                    PageRequest.Default, CancellationToken.None)).Items.Select(i => i.HorarioId).ToArray();

            Assert.Equal([otroEnA, enB, enA], await Ids(null));
            Assert.Equal([enA, enB, otroEnA], await Ids(new ReporteOrden("fechaValidacion", false)));
            // Las observaciones nulas van al final en ambas direcciones.
            Assert.Equal([otroEnA, enA, enB], await Ids(new ReporteOrden("observaciones", false)));
            Assert.Equal([enA, otroEnA, enB], await Ids(new ReporteOrden("observaciones", true)));
            // Informática A y Informática B se ordenan por nombre; el empate, por fecha descendente.
            Assert.Equal([otroEnA, enA, enB], await Ids(new ReporteOrden("programaNombre", false)));
            Assert.Equal([enB, otroEnA, enA], await Ids(new ReporteOrden("programaNombre", true)));

            ResumenHorariosValidados resumen = await repositorio.ObtenerResumenHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(escenario.Coordinador), CancellationToken.None);
            Assert.Equal(
                ["2031-3:2", "2031-4:1"],
                resumen.PorMes.Select(m => $"{m.Anio}-{m.Mes}:{m.Cantidad}").ToArray());
            Assert.Equal(2, resumen.PorPrograma.Count);
            Assert.Equal(3, resumen.PorPrograma.Sum(p => p.Cantidad));

            // Alcance antes de agregar: un coordinador sin autorización vigente no cuenta nada.
            ResumenHorariosValidados sinAcceso = await repositorio.ObtenerResumenHorariosValidadosAsync(
                new ReporteHorariosValidadosFilter(
                    escenario.Coordinador, Alcance: new AlcanceReporte(Guid.NewGuid(), Vigencia)),
                CancellationToken.None);
            Assert.Empty(sinAcceso.PorMes);
            Assert.Empty(sinAcceso.PorPrograma);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task ReportesAsistencia_ConsultasPostgreSqlYFiltraPorAutorizacionAntesDeAgregar()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        try
        {
            await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, 20)], Creacion, aprobado: false, limpieza);
            db.ChangeTracker.Clear();

            var repository = new ReportesAsistenciaRepository(db);
            var filtro = new FiltroReporteAsistencia(escenario.ProgramaA,
                Alcance: new AlcanceReporte(escenario.CoordinadorSinPermisos, Vigencia));
            var celdas = await repository.ObtenerCeldasAsync(filtro, CancellationToken.None);
            var grupos = await repository.CompararSolicitantesAsync(filtro, CancellationToken.None);

            // El horario no tiene imparticiones completas ni solicitudes. La consulta real
            // devuelve vacío y no agrega información de programas fuera del alcance.
            Assert.Empty(celdas);
            Assert.Empty(grupos);
        }
        finally
        {
            await LimpiarAsync(escenario, limpieza);
        }
    }

    [PostgreSqlFact]
    public async Task FuenteAnalitica_AgrupaAsistenciaPorImparticionYSeparaSinRegistro()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        Escenario escenario = await CrearEscenarioAsync(db);
        Guid aulaId = Guid.NewGuid();
        Guid estudiantePresente = Guid.Empty, estudianteSinRegistro = Guid.Empty;
        DateOnly fecha = new(2031, 3, 20);
        Guid horarioId = Guid.Empty;
        try
        {
            horarioId = await SembrarHorarioAsync(db, escenario, escenario.ProgramaA,
                Parametros(1, 1m, 0m, 0m, NivelComplejidad.Medio),
                [.. Veces(escenario.TeoriaA, fecha.Day)], Creacion, aprobado: false, limpieza);

            db.Aulas.Add(new AulaRecord { IdAula = aulaId, Edificio = "Edificio analitica", Capacidad = 30 });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "BLOQUE_EN_HORARIO"
                SET "horaInicio" = {new TimeOnly(8, 0)},
                    "horaFin" = {new TimeOnly(9, 30)},
                    "periodoImp" = {Periodo.ToString()},
                    "idAula" = {aulaId}
                WHERE "idHorario" = {horarioId}
                  AND "idBloque" = {escenario.TeoriaA.Id}
                  AND "fecha" = {fecha}
                """);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'EN_REVISION' WHERE \"idHorario\" = {horarioId}");
            db.ChangeTracker.Clear();
            await new RevisionRepository(db).RegistrarAsync(
                Revision.Crear(Guid.NewGuid(), horarioId, escenario.Jefe, Creacion.AddHours(1),
                    DecisionRevision.Aprobado, "Aprobado para prueba analitica", null),
                CancellationToken.None);

            var personas = new PersonasService(new PersonaRepository(db));
            estudiantePresente = (await personas.CrearAsync(new CrearPersonaCommand(
                "Estudiante presente analitica",
                new PerfilEstudianteCrearCommand(20, "ANL-A", escenario.Coordinador)), CancellationToken.None)).Id;
            estudianteSinRegistro = (await personas.CrearAsync(new CrearPersonaCommand(
                "Estudiante sin registro analitica",
                new PerfilEstudianteCrearCommand(21, "ANL-A", escenario.Coordinador)), CancellationToken.None)).Id;
            db.Matriculas.AddRange(
                new Matricula(estudiantePresente, escenario.ProgramaA),
                new Matricula(estudianteSinRegistro, escenario.ProgramaA));
            await db.SaveChangesAsync();

            DateTimeOffset inicioAsignacion = new(fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            db.Asignaciones.AddRange(
                AsignacionHorario.Crear(estudiantePresente, horarioId, inicioAsignacion),
                AsignacionHorario.Crear(estudianteSinRegistro, horarioId, inicioAsignacion));
            await db.SaveChangesAsync();
            db.Asistencias.Add(Asistencia.Crear(estudiantePresente, horarioId, escenario.TeoriaA.Id,
                fecha, EstadoAsistencia.Presente, Creacion));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var fuente = new FuenteAnaliticaRepository(db);
            var filas = new List<RegistroAsistenciaOcupacion>();
            await foreach (RegistroAsistenciaOcupacion fila in fuente.LeerImparticionesAsync(CancellationToken.None))
            {
                if (fila.IdHorario == horarioId) filas.Add(fila);
            }
            RegistroAsistenciaOcupacion registro = Assert.Single(filas);

            Assert.Equal(escenario.ProgramaA, registro.IdPrograma);
            Assert.Equal(horarioId, registro.IdHorario);
            Assert.Equal(escenario.TeoriaA.Id, registro.IdBloque);
            Assert.Equal(aulaId, registro.IdAula);
            Assert.Equal("Edificio analitica", registro.Edificio);
            Assert.Equal(fecha, registro.Fecha);
            Assert.Equal(Periodo.Inicio, registro.PeriodoInicio);
            Assert.Equal(Periodo.Fin, registro.PeriodoFin);
            Assert.Equal(480, registro.HoraInicioMinuto);
            Assert.Equal(570, registro.HoraFinMinuto);
            Assert.Equal(2, registro.EstudiantesAsignados);
            Assert.Equal(1, registro.Presentes);
            Assert.Equal(0, registro.Ausentes);
            Assert.Equal(1, registro.SinRegistro);
            Assert.Equal(0, registro.Tardanzas);
            Assert.Equal(0, registro.AusenciasJustificadas);
        }
        finally
        {
            if (horarioId != Guid.Empty)
            {
                await db.Asistencias.Where(a => a.HorarioId == horarioId).ExecuteDeleteAsync();
                await db.Asignaciones.Where(a => a.HorarioId == horarioId).ExecuteDeleteAsync();
            }
            Guid[] estudiantes = new[] { estudiantePresente, estudianteSinRegistro }
                .Where(id => id != Guid.Empty).ToArray();
            if (estudiantes.Length > 0)
            {
                await db.Matriculas.Where(m => estudiantes.Contains(m.EstudianteId)).ExecuteDeleteAsync();
                await db.Estudiantes.Where(e => estudiantes.Contains(e.IdEstudiante)).ExecuteDeleteAsync();
                await db.Personas.Where(p => estudiantes.Contains(p.IdPersona)).ExecuteDeleteAsync();
            }
            await LimpiarAsync(escenario, limpieza);
            await db.Aulas.Where(a => a.IdAula == aulaId).ExecuteDeleteAsync();
        }
    }
}
