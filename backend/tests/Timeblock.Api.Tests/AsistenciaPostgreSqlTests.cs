using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Timeblock.Application.Analitica;
using Timeblock.Application.Reportes;
using Timeblock.Api.Tests.Support;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Matriculas;
using Timeblock.Domain.Personas;
using Timeblock.Domain.Solicitudes;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Analitica;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Api.Tests;

public sealed class AsistenciaPostgreSqlTests
{
    [PostgreSqlSesionFact]
    public async Task SesionesReales_RespetanAlcanceRII05EstadosYFaltaDeRegistro()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        string esquema = $"asistencia_{Guid.NewGuid():N}";
        await using var conexionBase = new NpgsqlConnection(conexion);
        await conexionBase.OpenAsync();
        await using (var crear = new NpgsqlCommand($"CREATE SCHEMA \"{esquema}\"", conexionBase)) await crear.ExecuteNonQueryAsync();
        try
        {
            var cadena = new NpgsqlConnectionStringBuilder(conexion) { SearchPath = esquema };
            var opciones = new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(cadena.ConnectionString).Options;
            Guid c1 = Guid.NewGuid(), c2 = Guid.NewGuid(), jefe = Guid.NewGuid();
            Guid e1 = Guid.NewGuid(), e2 = Guid.NewGuid(), sinRegistro = Guid.NewGuid();
            Guid a1 = Guid.NewGuid(), a2 = Guid.NewGuid(), aula1 = Guid.NewGuid(), aula2 = Guid.NewGuid();
            DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow), fecha = hoy.AddDays(5);
            var p1 = ProgramaAcademico.Crear(Guid.NewGuid(), "Programa uno", "Plan");
            var p2 = ProgramaAcademico.Crear(Guid.NewGuid(), "Programa dos", "Plan");
            p1.AsociarAsignatura(a1); p2.AsociarAsignatura(a2);
            var aut1 = new AutorizacionCoordinador(c1, p1.Id, hoy.AddDays(-1), null, true, false);
            var aut2 = new AutorizacionCoordinador(c2, p2.Id, hoy.AddDays(-1), null, true, false);
            var b1 = BloqueContenido.Crear("Bloque uno", TipoActividad.Teoria, NivelComplejidad.Medio, a1, c1);
            var b2 = BloqueContenido.Crear("Bloque dos", TipoActividad.Teoria, NivelComplejidad.Medio, a2, c2);
            b1.AsociarPrograma(p1); b2.AsociarPrograma(p2);
            Guid h1 = Guid.NewGuid(), h2 = Guid.NewGuid();
            var hasher = new Contrasenas();

            await using (var db = new TimeblockDbContext(opciones))
            {
                await db.Database.MigrateAsync();
                foreach ((Guid id, string nombre, Perfil perfil) in new (Guid, string, Perfil)[]
                {
                    (c1, "Coordinador uno", new PerfilCoordinador("Sistemas")),
                    (c2, "Coordinador dos", new PerfilCoordinador("Sistemas")),
                    (jefe, "Jefe", new PerfilJefeDepartamento()),
                    (e1, "Estudiante uno", new PerfilEstudiante(20, "A", c1)),
                    (e2, "Estudiante dos", new PerfilEstudiante(21, "B", c2)),
                    (sinRegistro, "Sin registro", new PerfilEstudiante(22, "A", c1)),
                })
                {
                    PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(Persona.Crear(id, nombre, perfil));
                    db.Personas.Add(filas.Persona);
                    if (filas.Coordinador is not null) db.Coordinadores.Add(filas.Coordinador);
                    if (filas.Estudiante is not null) db.Estudiantes.Add(filas.Estudiante);
                    if (filas.JefeDepartamento is not null) db.JefesDepartamento.Add(filas.JefeDepartamento);
                }
                db.Asignaturas.AddRange(Asignatura.Crear(a1, "Asignatura uno"), Asignatura.Crear(a2, "Asignatura dos"));
                db.Programas.AddRange(p1, p2);
                await db.SaveChangesAsync();
                db.Autorizaciones.AddRange(aut1, aut2);
                db.Matriculas.AddRange(new Matricula(e1, p1.Id), new Matricula(sinRegistro, p1.Id), new Matricula(e2, p2.Id));
                db.Cuentas.AddRange(Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", hasher.GenerarHash("clave")),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "coord1", hasher.GenerarHash("clave"), c1),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "coord2", hasher.GenerarHash("clave"), c2),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "alumno1", hasher.GenerarHash("clave"), e1),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "alumno2", hasher.GenerarHash("clave"), e2),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "jefe", hasher.GenerarHash("clave"), jefe));
                db.Aulas.AddRange(new AulaRecord { IdAula = aula1, Edificio = "A", Capacidad = 20 },
                    new AulaRecord { IdAula = aula2, Edificio = "B", Capacidad = 20 });
                await db.SaveChangesAsync();
                db.Bloques.AddRange(b1, b2);
                await db.SaveChangesAsync();
                string periodo = new PeriodoAcademico(fecha, fecha).ToString();
                var horario1 = Horario.Crear(h1, DateTimeOffset.UtcNow, periodo, p1.Id, c1, aut1);
                var horario2 = Horario.Crear(h2, DateTimeOffset.UtcNow, periodo, p2.Id, c2, aut2);
                horario1.AgregarBloque(b1, fecha, new ProgramacionImparticion(new TimeOnly(8, 0), new TimeOnly(9, 0), aula1));
                horario2.AgregarBloque(b2, fecha, new ProgramacionImparticion(new TimeOnly(8, 0), new TimeOnly(9, 0), aula2));
                db.Horarios.AddRange(horario1, horario2);
                await db.SaveChangesAsync();
                Guid[] ids = [h1, h2];
                await db.Horarios.Where(h => ids.Contains(h.Id))
                    .ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.EnRevision));
                db.ChangeTracker.Clear();
                var revisiones = new RevisionRepository(db);
                foreach (Guid id in ids)
                {
                    await revisiones.RegistrarAsync(
                        Revision.Crear(Guid.NewGuid(), id, jefe, DateTimeOffset.UtcNow,
                            DecisionRevision.Aprobado, "Aprobado para asistencia", null),
                        CancellationToken.None);
                }
                DateTimeOffset alta = new(fecha.ToDateTime(new TimeOnly(14, 0)), TimeSpan.Zero);
                db.Asignaciones.AddRange(AsignacionHorario.Crear(e1, h1, alta), AsignacionHorario.Crear(sinRegistro, h1, alta),
                    AsignacionHorario.Crear(e2, h2, alta));
                db.SolicitudesCambio.Add(SolicitudCambio.Crear(Guid.NewGuid(), e1, h1, alta, "Motivo propio", null));
                db.SolicitudesCambio.Add(SolicitudCambio.Crear(Guid.NewGuid(), e2, h2, alta, "Motivo ajeno", null));
                await db.SaveChangesAsync();
            }

            using var factory = TimeblockApiFactory.ConSesionReal();
            using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeblockDbContext>();
                services.AddScoped(_ => new TimeblockDbContext(opciones));
            }));
            using HttpClient cliente = app.CreateClient(new WebApplicationFactoryClientOptions
                { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });
            string coord1 = await EntrarAsync(cliente, "coord1"), coord2 = await EntrarAsync(cliente, "coord2");
            string alumno1 = await EntrarAsync(cliente, "alumno1"), alumno2 = await EntrarAsync(cliente, "alumno2");
            string jefeCookie = await EntrarAsync(cliente, "jefe"), admin = await EntrarAsync(cliente, "admin");
            foreach (string rutaPdf in new[] { "/api/exportaciones/mis-datos", "/api/exportaciones/listados/aulas", "/api/exportaciones/listados/matriculas" })
            {
                using HttpResponseMessage pdf = await EnviarAsync(cliente, HttpMethod.Get, rutaPdf, alumno1);
                Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
                Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            }
            Assert.Equal(HttpStatusCode.Forbidden,
                (await EnviarAsync(cliente, HttpMethod.Get, "/api/exportaciones/listados/personas", alumno1)).StatusCode);
            using (HttpResponseMessage pdfAdmin = await EnviarAsync(cliente, HttpMethod.Get, "/api/exportaciones/listados/cuentas", admin))
                Assert.Equal(HttpStatusCode.OK, pdfAdmin.StatusCode);
            string baseRuta = $"/api/horarios/{h1}/imparticiones/{b1.Id}/{fecha:yyyy-MM-dd}/asistencias";
            string ruta = $"{baseRuta}/{e1}";

            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync($"/api/mis-horarios/{h1}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/mis-horarios/{h1}", alumno2)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/mis-horarios/{h1}", coord1)).StatusCode);
            using (HttpResponseMessage propio = await EnviarAsync(cliente, HttpMethod.Get, $"/api/mis-horarios/{h1}", alumno1))
            using (JsonDocument json = JsonDocument.Parse(await propio.Content.ReadAsStringAsync()))
            {
                Assert.Equal(HttpStatusCode.OK, propio.StatusCode);
                Assert.Equal("Programa uno", json.RootElement.GetProperty("programaNombre").GetString());
                JsonElement clase = Assert.Single(json.RootElement.GetProperty("clases").EnumerateArray());
                Assert.Equal("Asignatura uno", clase.GetProperty("asignatura").GetString());
                Assert.Equal("A", clase.GetProperty("edificio").GetString());
                Assert.False(json.RootElement.TryGetProperty("estudiantes", out _));
                Assert.False(json.RootElement.TryGetProperty("asistencia", out _));
            }
            using (HttpResponseMessage listado = await EnviarAsync(cliente, HttpMethod.Get, $"/api/estudiantes/{e1}/asignaciones", alumno1))
            using (JsonDocument json = JsonDocument.Parse(await listado.Content.ReadAsStringAsync()))
                Assert.Equal("Programa uno", Assert.Single(json.RootElement.GetProperty("items").EnumerateArray()).GetProperty("programaNombre").GetString());

            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync(ruta)).StatusCode);
            using (HttpResponseMessage sin = await EnviarAsync(cliente, HttpMethod.Get, ruta, alumno1))
            using (JsonDocument json = JsonDocument.Parse(await sin.Content.ReadAsStringAsync()))
                Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("estado").ValueKind);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, ruta, alumno2)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, baseRuta, alumno1)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Put, ruta, admin, new { estado = "presente" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Put, ruta, coord2, new { estado = "presente" })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(cliente, HttpMethod.Put, $"{baseRuta}/{e2}", coord1, new { estado = "presente" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(cliente, HttpMethod.Put, ruta, coord1, new { estado = "otro" })).StatusCode);

            using HttpResponseMessage creada = await EnviarAsync(cliente, HttpMethod.Put, ruta, coord1,
                new { estado = "justificada", coordinadorId = c2 });
            Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
            Assert.NotNull(creada.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, creada.Headers.Location!.ToString(), alumno1)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Put, ruta, coord1, new { estado = "justificada" })).StatusCode);
            using (HttpResponseMessage pdf = await EnviarAsync(cliente, HttpMethod.Get, "/api/exportaciones/mis-datos", alumno1))
            {
                Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
                string contenido = System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync());
                Assert.Contains("Bloque uno", contenido);
                Assert.Contains("Asignatura uno", contenido);
                Assert.Contains("Motivo propio", contenido);
                Assert.Contains("AusenciaJustificada", contenido);
                Assert.DoesNotContain("Bloque dos", contenido);
                Assert.DoesNotContain("Motivo ajeno", contenido);
            }
            using (HttpResponseMessage lista = await EnviarAsync(cliente, HttpMethod.Get, baseRuta + "?pageSize=1", coord1))
            using (JsonDocument json = JsonDocument.Parse(await lista.Content.ReadAsStringAsync()))
                Assert.Equal(2, json.RootElement.GetProperty("totalItems").GetInt32());
            using (HttpResponseMessage lista = await EnviarAsync(cliente, HttpMethod.Get, baseRuta, coord1))
            using (JsonDocument json = JsonDocument.Parse(await lista.Content.ReadAsStringAsync()))
            {
                JsonElement sinRegistroJson = json.RootElement.GetProperty("items").EnumerateArray()
                    .Single(item => item.GetProperty("estudianteId").GetGuid() == sinRegistro);
                Assert.Equal(JsonValueKind.Null, sinRegistroJson.GetProperty("estado").ValueKind);
            }
            using (HttpResponseMessage consulta = await EnviarAsync(cliente, HttpMethod.Get, ruta, jefeCookie))
            using (JsonDocument json = JsonDocument.Parse(await consulta.Content.ReadAsStringAsync()))
                Assert.Equal("justificada", json.RootElement.GetProperty("estado").GetString());
            string otraRuta = $"/api/horarios/{h2}/imparticiones/{b2.Id}/{fecha:yyyy-MM-dd}/asistencias/{e2}";
            Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(cliente, HttpMethod.Put, otraRuta, coord2, new { estado = "ausente" })).StatusCode);
            using (HttpResponseMessage listado = await EnviarAsync(cliente, HttpMethod.Get, "/api/asistencias?pageSize=1", coord1))
            using (JsonDocument json = JsonDocument.Parse(await listado.Content.ReadAsStringAsync()))
                Assert.Equal(1, json.RootElement.GetProperty("totalItems").GetInt32());
            using (HttpResponseMessage listado = await EnviarAsync(cliente, HttpMethod.Get, "/api/asistencias?pageSize=1", jefeCookie))
            using (JsonDocument json = JsonDocument.Parse(await listado.Content.ReadAsStringAsync()))
                Assert.Equal(2, json.RootElement.GetProperty("totalItems").GetInt32());
            using (HttpResponseMessage listado = await EnviarAsync(cliente, HttpMethod.Get, "/api/asistencias?estado=ausente", alumno1))
            using (JsonDocument json = JsonDocument.Parse(await listado.Content.ReadAsStringAsync()))
                Assert.Equal(0, json.RootElement.GetProperty("totalItems").GetInt32());
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/asistencias?estudianteId={e2}", alumno1)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/asistencias?horarioId={h2}", coord1)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(cliente, HttpMethod.Get,
                $"/api/asistencias?fecha={fecha:yyyy-MM-dd}&desde={fecha:yyyy-MM-dd}", jefeCookie)).StatusCode);

            await using (var db = new TimeblockDbContext(opciones))
            {
                var asignacion = await db.Asignaciones.SingleAsync(a => a.EstudianteId == e1 && a.HorarioId == h1);
                asignacion.Cerrar(asignacion.FechaAsignacion.AddDays(1));
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/mis-horarios/{h1}", alumno1)).StatusCode);

            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_DATABASE")))
            {
                await VerificarSincronizacionRealAsync(opciones, h1, h2, p1.Id, a1, c1, fecha);
                var clickHouseOptions = new ClickHouseOptions
                {
                    Endpoint = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_ENDPOINT")!,
                    Database = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_DATABASE")!,
                    Username = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_USERNAME")!,
                    Password = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_PASSWORD")!,
                };
                using (var http = new HttpClient())
                await using (var contextoAnalitico = new TimeblockDbContext(opciones))
                {
                    var lectorClickHouse = new ReportesAsistenciaClickHouseRepository(http, clickHouseOptions, contextoAnalitico);
                    var datosAnaliticos = await lectorClickHouse.ObtenerReportesAsync(
                        new FiltroReporteAsistencia(p1.Id, new PeriodoAcademico(fecha, fecha).ToString(), h1, fecha, fecha),
                        CancellationToken.None);
                    Assert.Equal("Programa uno", Assert.Single(datosAnaliticos.DesempenoHorarios).ProgramaNombre);
                    Assert.Single(datosAnaliticos.Correlaciones);
                    Assert.Single(datosAnaliticos.BloquesConInasistencia);
                }
                using HttpResponseMessage reporte = await EnviarAsync(cliente, HttpMethod.Get,
                    $"/api/reportes/asistencia-desempeno?programaId={p1.Id}&periodoAcademico={Uri.EscapeDataString(new PeriodoAcademico(fecha, fecha).ToString())}&horarioId={h1}&desde={fecha:yyyy-MM-dd}&hasta={fecha:yyyy-MM-dd}", coord1);
                Assert.True(reporte.StatusCode == HttpStatusCode.OK,
                    $"El reporte desde ClickHouse respondió {(int)reporte.StatusCode}: {await reporte.Content.ReadAsStringAsync()}");
                using JsonDocument datos = JsonDocument.Parse(await reporte.Content.ReadAsStringAsync());
                JsonElement desempeno = Assert.Single(datos.RootElement.GetProperty("desempenoHorarios").EnumerateArray());
                Assert.Equal("Programa uno", desempeno.GetProperty("programaNombre").GetString());
                JsonElement complejidad = Assert.Single(desempeno.GetProperty("porComplejidad").EnumerateArray());
                Assert.Equal(2, complejidad.GetProperty("estudiantesEvaluados").GetInt32());
                Assert.Equal(1, complejidad.GetProperty("sinRegistro").GetInt32());
                JsonElement correlacion = Assert.Single(datos.RootElement.GetProperty("correlaciones").EnumerateArray());
                Assert.Equal(JsonValueKind.Null, correlacion.GetProperty("correlacionPearson").ValueKind);
                JsonElement top = Assert.Single(datos.RootElement.GetProperty("diezBloquesMayorInasistencia").EnumerateArray());
                Assert.Equal("Bloque uno", top.GetProperty("descripcion").GetString());
                Assert.Equal(0m, top.GetProperty("tasaInasistencia").GetDecimal());
                Assert.Empty(datos.RootElement.GetProperty("comparacionSolicitantes").EnumerateArray());
                using HttpResponseMessage filtroHorario = await EnviarAsync(cliente, HttpMethod.Get,
                    $"/api/reportes/asistencia-desempeno?programaId={p1.Id}&horarioId={Guid.NewGuid()}", coord1);
                using JsonDocument filtrado = JsonDocument.Parse(await filtroHorario.Content.ReadAsStringAsync());
                Assert.Empty(filtrado.RootElement.GetProperty("desempenoHorarios").EnumerateArray());
            }
        }
        finally
        {
            await using var borrar = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{esquema}\" CASCADE", conexionBase);
            await borrar.ExecuteNonQueryAsync();
        }
    }

    private static async Task<string> EntrarAsync(HttpClient cliente, string usuario)
    {
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/sesion", new { usuario, contrasena = "clave" });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return respuesta.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("timeblock.sesion=", StringComparison.Ordinal)).Split(';')[0];
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, HttpMethod metodo, string ruta, string cookie, object? cuerpo = null)
    {
        using var request = new HttpRequestMessage(metodo, ruta);
        request.Headers.Add("Cookie", cookie);
        if (cuerpo is not null) request.Content = JsonContent.Create(cuerpo);
        return await cliente.SendAsync(request);
    }

    private static async Task VerificarSincronizacionRealAsync(
        DbContextOptions<TimeblockDbContext> opciones, Guid h1, Guid h2,
        Guid programaId, Guid asignaturaId, Guid coordinadorId, DateOnly fecha)
    {
        var almacenOptions = new ClickHouseOptions
        {
            Endpoint = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_ENDPOINT") ?? "http://localhost:8123",
            Database = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_DATABASE")!,
            Username = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_USERNAME") ?? "default",
            Password = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CLICKHOUSE_PASSWORD") ?? string.Empty,
            MaxReintentos = 1,
        };
        using var clienteClickHouse = new HttpClient();
        var almacen = new AlmacenAnaliticoClickHouse(clienteClickHouse, almacenOptions);
        await using var db = new TimeblockDbContext(opciones);
        var fuente = new FuenteAnaliticaRepository(db);
        var estado = new SincronizacionAnaliticaRepository(db);
        var servicio = new SincronizacionAnaliticaService(
            fuente, almacen, estado, new OpcionesSincronizacionAnalitica { FilasPorLote = 1 });

        var primera = await servicio.SincronizarAsync(CancellationToken.None);
        Assert.NotNull(primera);
        Assert.Equal(2, primera.Filas);
        string consulta = $"SELECT concat(toString(count()), '|', toString(sum(estudiantes_asignados)), '|', toString(sum(ausentes)), '|', toString(sum(ausencias_justificadas)), '|', toString(sum(sin_registro))) FROM fact_asistencia_ocupacion FINAL WHERE id_horario IN (toUUID('{h1}'), toUUID('{h2}')) FORMAT TabSeparated";
        Assert.Equal("2|3|1|1|1", (await ConsultarClickHouseAsync(almacenOptions, consulta)).Trim());

        var almacenCaido = new AlmacenAnaliticoClickHouse(clienteClickHouse,
            new ClickHouseOptions { Endpoint = "http://127.0.0.1:1", Database = almacenOptions.Database, MaxReintentos = 1 });
        var servicioConFallo = new SincronizacionAnaliticaService(
            fuente, almacenCaido, estado, new OpcionesSincronizacionAnalitica { FilasPorLote = 1 });
        await Assert.ThrowsAsync<HttpRequestException>(() => servicioConFallo.SincronizarAsync(CancellationToken.None));
        var estadoFallido = await LeerEstadoAsync(db.Database.GetConnectionString()!);
        Assert.Equal("error", estadoFallido.Estado);
        Assert.False(string.IsNullOrWhiteSpace(estadoFallido.Error));
        Assert.Equal("2|3|1|1|1", (await ConsultarClickHouseAsync(almacenOptions, consulta)).Trim());

        Guid bloqueSintetico = Guid.NewGuid();
        string insertar = $"""
            INSERT INTO fact_asistencia_ocupacion
            (id_programa, id_horario, id_bloque, id_asignatura, id_coordinador_creador,
             fecha, periodo_inicio, periodo_fin, id_aula, edificio, capacidad_aula,
             hora_inicio_minuto, hora_fin_minuto, tipo_actividad, nivel_complejidad,
             estudiantes_asignados, presentes, ausentes, tardanzas, ausencias_justificadas,
             sin_registro, version_snapshot)
            VALUES (toUUID('{programaId}'), toUUID('{h1}'), toUUID('{bloqueSintetico}'),
                toUUID('{asignaturaId}'), toUUID('{coordinadorId}'), toDate('{fecha:yyyy-MM-dd}'),
                toDate('{fecha:yyyy-MM-dd}'), toDate('{fecha:yyyy-MM-dd}'), toUUID('{Guid.NewGuid()}'),
                'Aula analítica', 20, 600, 660, 'teoria', 'alto', 2, 2, 0, 0, 0, 0, 1)
            """;
        await ConsultarClickHouseAsync(almacenOptions, insertar);
        var lectorAnalitico = new ReportesAsistenciaClickHouseRepository(
            clienteClickHouse, almacenOptions, db);
        var reportePearson = await lectorAnalitico.ObtenerReportesAsync(
            new FiltroReporteAsistencia(programaId, new PeriodoAcademico(fecha, fecha).ToString(), h1, fecha, fecha),
            CancellationToken.None);
        Assert.Equal(2, Assert.Single(reportePearson.DesempenoHorarios).PorComplejidad.Count);
        double? pearson = Assert.Single(reportePearson.Correlaciones).CorrelacionPearson;
        Assert.NotNull(pearson);
        Assert.Equal(1d, pearson.Value, 10);

        var recuperacion = await servicio.SincronizarAsync(CancellationToken.None);
        Assert.NotNull(recuperacion);
        Assert.True(recuperacion.Version > primera.Version);
        Assert.Equal("2|3|1|1|1", (await ConsultarClickHouseAsync(almacenOptions, consulta)).Trim());
        var estadoFinal = await LeerEstadoAsync(db.Database.GetConnectionString()!);
        Assert.Equal("correcto", estadoFinal.Estado);
        Assert.Equal(2L, estadoFinal.Filas);
        Assert.Null(estadoFinal.Error);
        Assert.Equal(recuperacion.Version, estadoFinal.Version);
    }

    private static async Task<(string Estado, long Filas, string? Error, long Version)> LeerEstadoAsync(string cadena)
    {
        await using var control = new NpgsqlConnection(cadena);
        await control.OpenAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT \"estado\", \"filasUltimaCarga\", \"ultimoError\", \"ultimaVersion\" FROM \"SINCRONIZACION_ANALITICA\" WHERE \"id\" = 1", control);
        await using var lector = await comando.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        return (lector.GetString(0), lector.GetInt64(1), lector.IsDBNull(2) ? null : lector.GetString(2), lector.GetInt64(3));
    }

    private static async Task<string> ConsultarClickHouseAsync(ClickHouseOptions options, string consulta)
    {
        using var mensaje = new HttpRequestMessage(HttpMethod.Post,
            $"{options.Endpoint.TrimEnd('/')}/?database={Uri.EscapeDataString(options.Database)}&query={Uri.EscapeDataString(consulta)}");
        string credenciales = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{options.Username}:{options.Password}"));
        mensaje.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credenciales);
        using var cliente = new HttpClient();
        using HttpResponseMessage respuesta = await cliente.SendAsync(mensaje);
        respuesta.EnsureSuccessStatusCode();
        return await respuesta.Content.ReadAsStringAsync();
    }
}
