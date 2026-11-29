using Microsoft.EntityFrameworkCore;
using Timeblock.Api.Configuration;
using Timeblock.Api.Errors;
using Timeblock.Application;
using Timeblock.Application.Catalogo;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Bloques;
using Timeblock.Application.Horarios;
using Timeblock.Application.Matriculas;
using Timeblock.Application.Personas;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Seguridad;

var builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString("Timeblock")
    ?? throw new InvalidOperationException(
        "No se configuró la cadena de conexión ConnectionStrings:Timeblock.");

builder.Services.AddDbContext<TimeblockDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<ICatalogoRepository, CatalogoRepository>();
builder.Services.AddScoped<ICuentaRepository, CuentaRepository>();
builder.Services.AddScoped<IContrasenas, Contrasenas>();
builder.Services.AddScoped<IBloqueRepository, BloqueRepository>();
builder.Services.AddScoped<IPersonaRepository, PersonaRepository>();
builder.Services.AddScoped<IHorarioRepository, HorarioRepository>();
builder.Services.AddScoped<PersonasService>();
builder.Services.AddScoped<IMatriculaRepository, MatriculaRepository>();

builder.Services.AddApplication();
builder.Services.AddControllers();
builder.Services.AddAuthorization();

builder.Services.AddTimeblockJson();
builder.Services.AddTimeblockProblemDetails();
builder.Services.AddTimeblockCors(builder.Configuration);
builder.Services.AddTimeblockOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors(CorsConfiguration.PolicyName);
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
