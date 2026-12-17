using Microsoft.EntityFrameworkCore;
using Timeblock.Api.Authentication;
using Timeblock.Api.BackgroundServices;
using Timeblock.Api.Configuration;
using Timeblock.Api.Commands;
using Timeblock.Api.Errors;
using Timeblock.Application;
using Timeblock.Application.Analitica;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Solicitudes;
using Timeblock.Application.Asistencias;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Disponibilidad;
using Timeblock.Application.Aulas;
using Timeblock.Application.Catalogo;
using Timeblock.Application.Bloques;
using Timeblock.Application.Horarios;
using Timeblock.Application.Revisiones;
using Timeblock.Application.Reportes;
using Timeblock.Application.Exportaciones;
using Timeblock.Application.Matriculas;
using Timeblock.Application.Personas;
using Timeblock.Application.Seguridad;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Analitica;
using Timeblock.Infrastructure.Pdf;
using Timeblock.Infrastructure.Seguridad;

bool comandoAdministradora = args.Length > 0 && args[0].StartsWith("admin-", StringComparison.Ordinal);
if (comandoAdministradora && (args.Length != 1 || !AdministradoraCommand.EsComando(args[0])))
{
    Console.Error.WriteLine("Comando administrativo inválido o con argumentos adicionales.");
    Environment.ExitCode = 1;
    return;
}

var builder = WebApplication.CreateBuilder(comandoAdministradora ? [] : args);

string connectionString = builder.Configuration.GetConnectionString("Timeblock")
    ?? throw new InvalidOperationException(
        "No se configuró la cadena de conexión ConnectionStrings:Timeblock.");

builder.Services.AddDbContext<TimeblockDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<ICuentaRepository, CuentaRepository>();
builder.Services.AddScoped<IContrasenas, Contrasenas>();
builder.Services.AddScoped<IAccesoRepository, AccesoRepository>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IActorActual, ActorActual>();
builder.Services.AddScoped<ICatalogoRepository, CatalogoRepository>();
builder.Services.AddScoped<IAulaRepository, AulaRepository>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IDisponibilidadRepository, DisponibilidadRepository>();
builder.Services.AddScoped<IBloqueRepository, BloqueRepository>();
builder.Services.AddScoped<IPersonaRepository, PersonaRepository>();
builder.Services.AddScoped<IPanelCuentasRepository, PersonaRepository>();
builder.Services.AddScoped<IHorarioRepository, HorarioRepository>();
builder.Services.AddScoped<IValidacionHorarioRepository, ValidacionHorarioRepository>();
builder.Services.AddScoped<IRevisionRepository, RevisionRepository>();
builder.Services.AddScoped<IReportesRepository, ReportesRepository>();
builder.Services.AddScoped<IReportesAsistenciaRepository, ReportesAsistenciaRepository>();
builder.Services.AddHttpClient<ReportesAsistenciaClickHouseRepository>(client =>
    client.Timeout = TimeSpan.FromMinutes(2));
builder.Services.AddScoped<IRepositorioAsistenciaAnalitica>(servicios =>
    servicios.GetRequiredService<ReportesAsistenciaClickHouseRepository>());
builder.Services.AddScoped<ReportesAsistenciaService>();
builder.Services.AddScoped<AccesoReportes>();
builder.Services.AddSingleton<IGeneradorPdf, GeneradorPdfBasico>();
builder.Services.AddScoped<PersonasService>();
builder.Services.AddScoped<IMatriculaRepository, MatriculaRepository>();
builder.Services.AddScoped<IAsignacionRepository, AsignacionRepository>();
builder.Services.AddScoped<ISolicitudCambioRepository, SolicitudCambioRepository>();
builder.Services.AddScoped<IAsistenciaRepository, AsistenciaRepository>();

var clickHouse = builder.Configuration.GetSection("ClickHouse").Get<ClickHouseOptions>() ?? new ClickHouseOptions();
var sincronizacionAnalitica = builder.Configuration
    .GetSection("Analitica:Sincronizacion")
    .Get<OpcionesSincronizacionAnalitica>() ?? new OpcionesSincronizacionAnalitica();
builder.Services.AddSingleton(clickHouse);
builder.Services.AddSingleton(sincronizacionAnalitica);
builder.Services.AddScoped<IFuenteAnalitica, FuenteAnaliticaRepository>();
builder.Services.AddScoped<IEstadoSincronizacionAnalitica, SincronizacionAnaliticaRepository>();
builder.Services.AddHttpClient<AlmacenAnaliticoClickHouse>(client =>
    client.Timeout = TimeSpan.FromMinutes(10));
builder.Services.AddScoped<IAlmacenAnalitico>(servicios =>
    servicios.GetRequiredService<AlmacenAnaliticoClickHouse>());
builder.Services.AddScoped<SincronizacionAnaliticaService>();
builder.Services.AddHostedService<SincronizacionAnaliticaHostedService>();

builder.Services.AddApplication();
builder.Services.AddControllers();
builder.Services.AddTimeblockAutenticacion(builder.Environment);
builder.Services.AddAuthorization();

builder.Services.AddTimeblockJson();
builder.Services.AddTimeblockProblemDetails();
builder.Services.AddTimeblockCors(builder.Configuration);
builder.Services.AddTimeblockOpenApi();

var app = builder.Build();

if (comandoAdministradora)
{
    using var scope = app.Services.CreateScope();
    var administradora = scope.ServiceProvider.GetRequiredService<AdministradoraService>();
    Environment.ExitCode = await AdministradoraCommand.EjecutarAsync(
        args[0], administradora, app.Configuration, Console.Out, Console.Error, CancellationToken.None);
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors(CorsConfiguration.PolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
