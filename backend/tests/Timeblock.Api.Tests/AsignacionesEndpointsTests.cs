using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Tests.Asignaciones;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Tests;

public sealed class AsignacionesEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeAsignacionRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly HorarioAsignable _horario;

    public AsignacionesEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _repositorio.Coordinadores.Add(_coordinador);
        _repositorio.Autorizaciones.Add(new AutorizacionCoordinador(
            _coordinador, _programa, new DateOnly(2026, 9, 1), null, false, true));
        _horario = _repositorio.AgregarHorario(_programa);
    }

    private HttpClient CrearCliente(DateTimeOffset? ahora = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IAsignacionRepository>(_ => _repositorio));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(ahora ?? Ahora)));
            }))
            .CreateClient();

    private string CuerpoAsignar(params Guid[] estudiantes) =>
        JsonSerializer.Serialize(new { coordinadorId = _coordinador, estudiantesIds = estudiantes });

    private Task<HttpResponseMessage> Asignar(HttpClient cliente, Guid horarioId, string cuerpo) =>
        cliente.PostAsync($"/api/horarios/{horarioId}/asignaciones", RespuestaExtensions.Json(cuerpo));

    [Fact]
    public async Task Asignar_Responde200ConElResultadoDeCadaEstudiante()
    {
        Guid matriculado = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid inexistente = Guid.NewGuid();
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta =
            await Asignar(cliente, _horario.Id, CuerpoAsignar(matriculado, inexistente));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(1, json.GetProperty("asignados").GetInt32());
        Assert.Equal(1, json.GetProperty("rechazados").GetInt32());
        JsonElement[] resultados = json.GetProperty("resultados").EnumerateArray().ToArray();
        Assert.True(resultados[0].GetProperty("asignado").GetBoolean());
        Assert.Equal("2026-11-02T09:30:00Z", resultados[0].GetProperty("fechaAsignacion").GetString());
        Assert.Equal(JsonValueKind.Null, resultados[0].GetProperty("motivo").ValueKind);
        Assert.False(resultados[1].GetProperty("asignado").GetBoolean());
        Assert.Equal(AsignacionesService.MotivoEstudianteInexistente, resultados[1].GetProperty("motivo").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"coordinadorId":"00000000-0000-0000-0000-000000000000","estudiantesIds":["6a1d7a4e-2c1b-4f7e-9a3e-1b2c3d4e5f60"]}""")]
    [InlineData("""{"coordinadorId":"6a1d7a4e-2c1b-4f7e-9a3e-1b2c3d4e5f60","estudiantesIds":[]}""")]
    public async Task Asignar_SolicitudInvalida_Responde400(string cuerpo)
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Asignar(cliente, _horario.Id, cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Asignar_HorarioNoAprobado_Responde409()
    {
        HorarioAsignable generado = _repositorio.AgregarHorario(_programa, estado: EstadoHorario.Generado);
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Asignar(cliente, generado.Id, CuerpoAsignar(estudiante));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
    }

    [Fact]
    public async Task Asignar_CoordinadorSinAutorizacion_Responde403()
    {
        Guid otro = Guid.NewGuid();
        _repositorio.Coordinadores.Add(otro);
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Asignar(cliente, _horario.Id,
            JsonSerializer.Serialize(new { coordinadorId = otro, estudiantesIds = new[] { estudiante } }));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Asignar_HorarioInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta =
            await Asignar(cliente, Guid.NewGuid(), CuerpoAsignar(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task CerrarYListar_DevuelveLaAsignacionCerradaYFiltraVigentes()
    {
        Guid ana = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid luis = _repositorio.AgregarEstudianteMatriculado(_programa);
        using (HttpClient cliente = CrearCliente())
        {
            using HttpResponseMessage asignada = await Asignar(cliente, _horario.Id, CuerpoAsignar(ana, luis));
            Assert.Equal(HttpStatusCode.OK, asignada.StatusCode);
        }

        using HttpClient despues = CrearCliente(Ahora.AddDays(3));
        using HttpResponseMessage cierre = await despues.PostAsync(
            $"/api/horarios/{_horario.Id}/asignaciones/{luis}/cierre",
            RespuestaExtensions.Json(JsonSerializer.Serialize(new { coordinadorId = _coordinador })));
        using HttpResponseMessage vigentes =
            await despues.GetAsync($"/api/horarios/{_horario.Id}/asignaciones?vigentes=true");
        using HttpResponseMessage historial = await despues.GetAsync($"/api/estudiantes/{luis}/asignaciones");

        Assert.Equal(HttpStatusCode.OK, cierre.StatusCode);
        JsonElement cerrada = await cierre.LeerJsonAsync();
        Assert.Equal("2026-11-05T09:30:00Z", cerrada.GetProperty("fechaFinAsignacion").GetString());
        Assert.False(cerrada.GetProperty("vigente").GetBoolean());
        Assert.Equal(_programa, cerrada.GetProperty("programaId").GetGuid());
        Assert.Equal("2026-2027", cerrada.GetProperty("periodoAcademico").GetString());

        JsonElement pagina = await vigentes.LeerJsonAsync();
        Assert.Equal(1, pagina.GetProperty("totalItems").GetInt32());
        Assert.Equal(ana, pagina.GetProperty("items")[0].GetProperty("estudianteId").GetGuid());

        JsonElement propio = await historial.LeerJsonAsync();
        Assert.Equal(1, propio.GetProperty("totalItems").GetInt32());
        Assert.False(propio.GetProperty("items")[0].GetProperty("vigente").GetBoolean());
    }

    [Fact]
    public async Task Cerrar_SinAsignacionAbierta_Responde404()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            $"/api/horarios/{_horario.Id}/asignaciones/{estudiante}/cierre",
            RespuestaExtensions.Json(JsonSerializer.Serialize(new { coordinadorId = _coordinador })));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Listar_EstudianteInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/estudiantes/{Guid.NewGuid()}/asignaciones");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
