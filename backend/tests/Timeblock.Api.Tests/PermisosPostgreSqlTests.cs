using System.Net;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Timeblock.Api.Tests.Support;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Matriculas;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Api.Tests;

public sealed class PermisosPostgreSqlTests
{
    [Fact]
    public async Task SinSesion_LosModulosExistentesResponden401()
    {
        using var factory = TimeblockApiFactory.ConSesionReal();
        using HttpClient cliente = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

        foreach (string ruta in new[]
        {
            "/api/personas", "/api/programas", "/api/asignaturas", "/api/matriculas",
            "/api/bloques", "/api/horarios", "/api/aulas", $"/api/coordinadores/{Guid.NewGuid()}/autorizaciones"
        })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync(ruta)).StatusCode);
        }
    }

    [PostgreSqlSesionFact]
    public async Task Permisos_RealesRespetanIdentidadProgramaYFiltrosAntesDePaginar()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        string esquema = $"permisos_{Guid.NewGuid():N}";
        await using var conexionBase = new NpgsqlConnection(conexion);
        await conexionBase.OpenAsync();
        await using (var crear = new NpgsqlCommand($"CREATE SCHEMA \"{esquema}\"", conexionBase))
            await crear.ExecuteNonQueryAsync();

        try
        {
            var cadena = new NpgsqlConnectionStringBuilder(conexion) { SearchPath = esquema };
            var opciones = new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(cadena.ConnectionString).Options;
            Guid coordinador = Guid.NewGuid(), otroCoordinador = Guid.NewGuid();
            Guid estudiante = Guid.NewGuid(), otroEstudiante = Guid.NewGuid(), jefe = Guid.NewGuid();
            Guid asignaturaId = Guid.NewGuid();
            var p1 = ProgramaAcademico.Crear(Guid.NewGuid(), "Programa A", "Plan");
            var p2 = ProgramaAcademico.Crear(Guid.NewGuid(), "Programa B", "Plan");
            p1.AsociarAsignatura(asignaturaId);
            p2.AsociarAsignatura(asignaturaId);
            DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var a1 = new AutorizacionCoordinador(coordinador, p1.Id, hoy.AddDays(-10), null, false, false);
            var aVencida = new AutorizacionCoordinador(coordinador, p2.Id, hoy.AddDays(-10), hoy.AddDays(-1), false, false);
            var aOtro1 = new AutorizacionCoordinador(otroCoordinador, p1.Id, hoy.AddDays(-10), null, true, true);
            var aOtro2 = new AutorizacionCoordinador(otroCoordinador, p2.Id, hoy.AddDays(-10), null, true, false);
            var hasher = new Contrasenas();
            Guid aulaDisponibilidad = Guid.NewGuid();
            string edificioDisponibilidad = $"Perf-{Guid.NewGuid():N}";
            Guid horario1 = Guid.NewGuid(), horario2 = Guid.NewGuid();
            var bloque1 = BloqueContenido.Crear(Guid.NewGuid(), "Bloque visible", TipoActividad.Teoria, NivelComplejidad.Bajo, asignaturaId, otroCoordinador);
            var bloque2 = BloqueContenido.Crear(Guid.NewGuid(), "Bloque privado", TipoActividad.Practica, NivelComplejidad.Medio, asignaturaId, otroCoordinador);
            var propio = BloqueContenido.Crear(Guid.NewGuid(), "Bloque propio", TipoActividad.Laboratorio, NivelComplejidad.Alto, asignaturaId, coordinador);
            bloque1.AsociarPrograma(p1);
            bloque2.AsociarPrograma(p2);

            await using (var db = new TimeblockDbContext(opciones))
            {
                await db.Database.MigrateAsync();
                db.Personas.AddRange(
                    new PersonaRecord { IdPersona = coordinador, NombrePersona = "Coordinador A" },
                    new PersonaRecord { IdPersona = otroCoordinador, NombrePersona = "Coordinador B" },
                    new PersonaRecord { IdPersona = estudiante, NombrePersona = "Estudiante A" },
                    new PersonaRecord { IdPersona = otroEstudiante, NombrePersona = "Estudiante B" },
                    new PersonaRecord { IdPersona = jefe, NombrePersona = "Jefa" });
                db.Coordinadores.AddRange(
                    new CoordinadorPerfilRecord { IdCoordinador = coordinador, Especialidad = "Sistemas" },
                    new CoordinadorPerfilRecord { IdCoordinador = otroCoordinador, Especialidad = "Sistemas" });
                db.JefesDepartamento.Add(new JefeDepartamentoPerfilRecord { IdJefeDepartamento = jefe });
                db.Asignaturas.Add(Asignatura.Crear(asignaturaId, "Asignatura"));
                db.Programas.AddRange(p1, p2);
                await db.SaveChangesAsync();

                db.Estudiantes.AddRange(
                    new EstudiantePerfilRecord { IdEstudiante = estudiante, Edad = 20, Grupo = "A", CoordinadorAsignadoId = coordinador },
                    new EstudiantePerfilRecord { IdEstudiante = otroEstudiante, Edad = 21, Grupo = "B", CoordinadorAsignadoId = otroCoordinador });
                db.Autorizaciones.AddRange(a1, aVencida, aOtro1, aOtro2);
                db.Matriculas.AddRange(new Matricula(estudiante, p1.Id), new Matricula(estudiante, p2.Id), new Matricula(otroEstudiante, p2.Id));
                db.Cuentas.AddRange(
                    Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", hasher.GenerarHash("clave")),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "coord", hasher.GenerarHash("clave"), coordinador),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "otro", hasher.GenerarHash("clave"), otroCoordinador),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "estudiante", hasher.GenerarHash("clave"), estudiante),
                    Cuenta.CrearParaPersona(Guid.NewGuid(), "jefe", hasher.GenerarHash("clave"), jefe));
                await db.SaveChangesAsync();

                db.Bloques.AddRange(bloque1, bloque2, propio);
                db.Aulas.Add(new AulaRecord { IdAula = aulaDisponibilidad, Edificio = edificioDisponibilidad, Capacidad = 30 });
                db.Aulas.AddRange(Enumerable.Range(0, 200).Select(i => new AulaRecord
                    { IdAula = Guid.NewGuid(), Edificio = edificioDisponibilidad, Capacidad = 50 + i }));
                await db.SaveChangesAsync();
                Horario h1 = Horario.Crear(horario1, DateTimeOffset.UtcNow,
                    new PeriodoAcademico(hoy, hoy.AddDays(30)).ToString(), p1.Id, otroCoordinador, aOtro1);
                Horario h2 = Horario.Crear(horario2, DateTimeOffset.UtcNow, "2026", p2.Id, otroCoordinador, aOtro2);
                h1.AgregarBloque(bloque1, hoy.AddDays(1), new ProgramacionImparticion(new TimeOnly(8, 0), new TimeOnly(10, 0), aulaDisponibilidad));
                h2.AgregarBloque(bloque2, hoy.AddDays(1));
                db.Horarios.AddRange(h1, h2);
                await db.SaveChangesAsync();
            }

            using var factory = TimeblockApiFactory.ConSesionReal();
            using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeblockDbContext>();
                services.AddScoped(_ => new TimeblockDbContext(opciones));
            }));
            using HttpClient cliente = app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
            });

            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/horarios")).StatusCode);
            string admin = await EntrarAsync(cliente, "admin");
            string coord = await EntrarAsync(cliente, "coord");
            string otro = await EntrarAsync(cliente, "otro");
            string alumno = await EntrarAsync(cliente, "estudiante");
            string jefa = await EntrarAsync(cliente, "jefe");

            // La identidad del actor proviene de la sesión y la validación se
            // registra junto a su autorización real, incluso si el cuerpo intenta suplantarla.
            string enviar = $"/api/horarios/{horario1}/enviar-validacion";
            string validar = $"/api/horarios/{horario1}/validar";
            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsync(enviar, null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, enviar, alumno)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, enviar, coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Post, $"/api/horarios/{horario2}/enviar-validacion", otro)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await PedirAsync(cliente, HttpMethod.Post, enviar, otro)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await PedirAsync(cliente, HttpMethod.Post, $"/api/horarios/{horario1}/devolver-correccion", otro)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await PedirAsync(cliente, HttpMethod.Post, enviar, otro)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await PedirAsync(cliente, HttpMethod.Post, $"/api/horarios/{horario2}/cancelar", otro)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Post, $"/api/horarios/{horario2}/cancelar", otro)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, validar, coord, new { observaciones = "sin permiso" })).StatusCode);
            HttpResponseMessage validado = await PedirAsync(cliente, HttpMethod.Post, validar, otro,
                new { coordinadorId = coordinador, observaciones = "Validado" });
            Assert.Equal(HttpStatusCode.OK, validado.StatusCode);
            using (JsonDocument respuestaValidacion = JsonDocument.Parse(await validado.Content.ReadAsStringAsync()))
                Assert.Equal(otroCoordinador, respuestaValidacion.RootElement.GetProperty("coordinadorId").GetGuid());
            string consultaValidacion = $"/api/horarios/{horario1}/validacion";
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, consultaValidacion, alumno)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, consultaValidacion, admin)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, consultaValidacion, coord)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, consultaValidacion, jefa)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario2}/validacion", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario2}/validacion", otro)).StatusCode);
            HttpResponseMessage horarioValidado = await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario1}", otro);
            using (JsonDocument detalleValidado = JsonDocument.Parse(await horarioValidado.Content.ReadAsStringAsync()))
                Assert.Equal("enRevision", detalleValidado.RootElement.GetProperty("estado").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Post, validar, otro, new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Post, $"/api/horarios/{horario1}/cancelar", otro)).StatusCode);

            // RF27: todos los perfiles consultan ocupación general sin datos personales.
            string rutaDisponibilidad = $"/api/disponibilidad/aulas?fecha={hoy.AddDays(1):yyyy-MM-dd}&horaInicio=08:00&horaFin=10:00&edificio={edificioDisponibilidad}";
            foreach (string cookie in new[] { admin, coord, alumno, jefa })
            {
                HttpResponseMessage vista = await PedirAsync(cliente, HttpMethod.Get, rutaDisponibilidad, cookie);
                Assert.Equal(HttpStatusCode.OK, vista.StatusCode);
                string texto = await vista.Content.ReadAsStringAsync();
                Assert.Contains("Programa A", texto);
                Assert.DoesNotContain("Estudiante A", texto);
                Assert.DoesNotContain("Coordinador B", texto);
                Assert.DoesNotContain("asistencia", texto, StringComparison.OrdinalIgnoreCase);
            }
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get,
                $"/api/disponibilidad/horarios?fecha={hoy.AddDays(1):yyyy-MM-dd}&horaInicio=08:00&horaFin=10:00", alumno)).StatusCode);

            // Medición HTTP con API, sesiones reales y PostgreSQL, diez clientes concurrentes.
            async Task<double[]> MedirDisponibilidad(bool caliente)
            {
                var tiempos = new List<double>();
                for (int lote = 0; lote < 10; lote++)
                {
                    var grupo = await Task.WhenAll(Enumerable.Range(0, 10).Select(async i =>
                    {
                        int n = lote * 10 + i;
                        DateOnly fecha = caliente ? hoy.AddDays(1) : hoy.AddDays(2 + n);
                        string ruta = $"/api/disponibilidad/aulas?fecha={fecha:yyyy-MM-dd}&horaInicio=08:00&horaFin=10:00&edificio={edificioDisponibilidad}";
                        var reloj = Stopwatch.StartNew();
                        using HttpResponseMessage respuesta = await PedirAsync(cliente, HttpMethod.Get, ruta, alumno);
                        await respuesta.Content.LoadIntoBufferAsync();
                        reloj.Stop();
                        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
                        return reloj.Elapsed.TotalMilliseconds;
                    }));
                    tiempos.AddRange(grupo);
                }
                return tiempos.Order().ToArray();
            }
            double[] sinCache = await MedirDisponibilidad(false);
            double[] conCache = await MedirDisponibilidad(true);
            Console.WriteLine($"DISPONIBILIDAD HTTP sin-cache: n=100 concurrencia=10 p50={sinCache[49]:F1}ms p95={sinCache[94]:F1}ms max={sinCache[^1]:F1}ms");
            Console.WriteLine($"DISPONIBILIDAD HTTP con-cache: n=100 concurrencia=10 p50={conCache[49]:F1}ms p95={conCache[94]:F1}ms max={conCache[^1]:F1}ms");

            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, "/api/horarios", admin)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/bloques", admin, new { })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, "/api/personas", admin)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/programas", coord, new { nombre = "No autorizado", planEstudio = "Plan" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/aulas", coord, new { edificio = "A", capacidad = 10 })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, "/api/aulas", alumno)).StatusCode);
            Assert.Equal(2, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/horarios?pageSize=1", jefa)));
            HttpResponseMessage paginaHorarios = await PedirAsync(cliente, HttpMethod.Get, "/api/horarios?pageSize=1", coord);
            using (JsonDocument pagina = JsonDocument.Parse(await paginaHorarios.Content.ReadAsStringAsync()))
            {
                Assert.Equal(HttpStatusCode.OK, paginaHorarios.StatusCode);
                Assert.Equal(1, pagina.RootElement.GetProperty("totalItems").GetInt32());
                Assert.Equal(horario1, pagina.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid());
            }
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario1}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario2}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios?programaId={p2.Id}", coord)).StatusCode);
            object Generacion(Guid actor) => new
            {
                programaId = p1.Id, coordinadorId = actor, fechaInicio = hoy, fechaFin = hoy.AddDays(30),
                franjas = new[] { new { diaSemana = "lunes", horaInicio = "08:00", horaFin = "09:00" } },
                bloqueIds = new[] { bloque1.Id }, cantidadImparticiones = 1,
                proporciones = new { teoria = 100, practica = 0, laboratorio = 0 },
                coberturaMinima = 100, nivelComplejidad = "bajo"
            };
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/horarios/generar", coord,
                Generacion(otroCoordinador))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/horarios/generar", coord,
                Generacion(coordinador))).StatusCode);
            Assert.Equal(2, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/bloques?pageSize=1", coord)));
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, $"/api/bloques/{bloque1.Id}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/bloques/{bloque2.Id}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Put, $"/api/bloques/{bloque1.Id}", coord, new { descripcion = "Ajeno" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Put, $"/api/bloques/{propio.Id}/programas/{p2.Id}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/bloques", coord,
                new { descripcion = "Suplantación", tipoActividad = "teoria", nivelComplejidad = "bajo", asignaturaId, coordinadorId = otroCoordinador })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Post, "/api/bloques", coord,
                new { descripcion = "Fuera de programa", tipoActividad = "teoria", nivelComplejidad = "bajo", asignaturaId, coordinadorId = coordinador, programasIds = new[] { p2.Id } })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/coordinadores/{otroCoordinador}/autorizaciones", coord)).StatusCode);
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/personas?tipoPerfil=estudiante&pageSize=1", coord)));
            Assert.Equal(2, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/personas?tipoPerfil=coordinador&pageSize=1", coord)));
            Assert.Equal(2, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/personas?tipoPerfil=coordinador&pageSize=1", jefa)));
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, "/api/personas", jefa)).StatusCode);
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/programas?pageSize=1", coord)));
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/programas/{p2.Id}", coord)).StatusCode);
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, $"/api/estudiantes/{estudiante}/matriculas?pageSize=1", coord)));
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/matriculas?pageSize=1", coord)));
            Assert.Equal(0, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, $"/api/matriculas?estudianteId={otroEstudiante}", coord)));
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/personas/{otroEstudiante}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, $"/api/personas/{estudiante}", alumno)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/personas/{otroEstudiante}", alumno)).StatusCode);
            Assert.Equal(2, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/matriculas?pageSize=1", alumno)));
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/matriculas?estudianteId={otroEstudiante}", alumno)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, "/api/horarios", alumno)).StatusCode);

            // Una autorización vigente no se puede borrar para saltarse la vigencia hasta hoy.
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Delete,
                $"/api/coordinadores/{coordinador}/autorizaciones/{p1.Id}/{a1.FechaInicio:yyyy-MM-dd}", admin)).StatusCode);

            // El extremo final de vigencia es inclusivo.
            await using (var db = new TimeblockDbContext(opciones))
            {
                AutorizacionCoordinador autorizacion = await db.Autorizaciones.SingleAsync(a => a.CoordinadorId == coordinador && a.ProgramaId == p1.Id);
                autorizacion.Actualizar(hoy, false, false);
                await db.SaveChangesAsync();
            }
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/horarios", coord)));

            // La revocación de la vigencia afecta a la siguiente petición.
            await using (var db = new TimeblockDbContext(opciones))
            {
                AutorizacionCoordinador autorizacion = await db.Autorizaciones.SingleAsync(a => a.CoordinadorId == coordinador && a.ProgramaId == p1.Id);
                autorizacion.Actualizar(hoy.AddDays(-1), false, false);
                await db.SaveChangesAsync();
            }
            Assert.Equal(0, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/horarios", coord)));
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/horarios/{horario1}", coord)).StatusCode);
            Assert.Equal(0, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/programas", coord)));
            Assert.Equal(0, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/matriculas", coord)));
            Assert.Equal(0, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/personas?tipoPerfil=estudiante", coord)));
            Assert.Equal(1, await TotalAsync(await PedirAsync(cliente, HttpMethod.Get, "/api/bloques", coord)));
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(cliente, HttpMethod.Get, $"/api/bloques/{propio.Id}", coord)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Get, $"/api/bloques/{bloque1.Id}", coord)).StatusCode);

            string rutaAutorizacion = $"/api/coordinadores/{otroCoordinador}/autorizaciones/{p1.Id}/{aOtro1.FechaInicio:yyyy-MM-dd}";
            object nuevosPermisos = new { fechaFin = (DateOnly?)null, puedeGenerar = false, puedeValidar = true };
            Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync(cliente, HttpMethod.Put, rutaAutorizacion, coord, nuevosPermisos)).StatusCode);
            HttpResponseMessage cambio = await PedirAsync(cliente, HttpMethod.Put, rutaAutorizacion, admin, nuevosPermisos);
            Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
            using (JsonDocument respuesta = JsonDocument.Parse(await cambio.Content.ReadAsStringAsync()))
            {
                Assert.Equal(hoy.AddDays(1).ToString("yyyy-MM-dd"), respuesta.RootElement.GetProperty("fechaInicio").GetString());
                Assert.False(respuesta.RootElement.GetProperty("puedeGenerar").GetBoolean());
                Assert.True(respuesta.RootElement.GetProperty("puedeValidar").GetBoolean());
            }
            Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(cliente, HttpMethod.Post,
                $"/api/coordinadores/{otroCoordinador}/autorizaciones", admin,
                new { programaId = p1.Id, fechaInicio = hoy.AddDays(2), fechaFin = (DateOnly?)null, puedeGenerar = true, puedeValidar = false })).StatusCode);

            await using (var db = new TimeblockDbContext(opciones))
            {
                AutorizacionCoordinador original = await db.Autorizaciones.AsNoTracking().SingleAsync(a =>
                    a.CoordinadorId == otroCoordinador && a.ProgramaId == p1.Id && a.FechaInicio == aOtro1.FechaInicio);
                Assert.Equal(hoy, original.FechaFin);
                Assert.True(original.PuedeGenerar);
                Assert.Equal(aOtro1.FechaInicio, (await db.Horarios.AsNoTracking().SingleAsync(h => h.Id == horario1)).FechaInicioAutorizacion);
            }
        }
        finally
        {
            await using var eliminar = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{esquema}\" CASCADE", conexionBase);
            await eliminar.ExecuteNonQueryAsync();
        }
    }

    private static async Task<string> EntrarAsync(HttpClient cliente, string usuario)
    {
        HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/sesion", new { usuario, contrasena = "clave" });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return respuesta.Headers.GetValues("Set-Cookie").Single(valor => valor.StartsWith("timeblock.sesion=", StringComparison.Ordinal)).Split(';')[0];
    }

    private static async Task<HttpResponseMessage> PedirAsync(HttpClient cliente, HttpMethod metodo, string ruta, string cookie, object? cuerpo = null)
    {
        using var request = new HttpRequestMessage(metodo, ruta);
        request.Headers.Add("Cookie", cookie);
        if (cuerpo is not null) request.Content = JsonContent.Create(cuerpo);
        return await cliente.SendAsync(request);
    }

    private static async Task<int> TotalAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using JsonDocument json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("totalItems").GetInt32();
    }
}
