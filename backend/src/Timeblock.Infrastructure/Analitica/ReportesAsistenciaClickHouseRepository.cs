using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Analitica;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Analitica;

/// <summary>
/// Ejecuta sumas, top-N y correlaciones sobre ClickHouse. PostgreSQL solo aporta
/// nombres de dimensiones y la comparación transaccional de solicitantes (RF42).
/// </summary>
public sealed class ReportesAsistenciaClickHouseRepository(
    HttpClient http, ClickHouseOptions options, TimeblockDbContext db) : IRepositorioAsistenciaAnalitica
{
    public async Task<ReportesAsistenciaResultado> ObtenerReportesAsync(
        FiltroReporteAsistencia filtro, CancellationToken ct)
    {
        string where = ConstruirFiltro(filtro);
        IReadOnlyList<JsonElement> porComplejidad = await ConsultarAsync($"""
            SELECT toString(id_programa) AS programa_id, toString(id_horario) AS horario_id,
                   toString(periodo_inicio) AS inicio_texto, toString(periodo_fin) AS fin_texto,
                   nivel_complejidad, count() AS imparticiones,
                   sum(estudiantes_asignados) AS elegibles, sum(presentes) AS presentes,
                   sum(ausentes) AS ausentes, sum(tardanzas) AS tardanzas,
                   sum(ausencias_justificadas) AS justificadas
            FROM fact_asistencia_ocupacion FINAL
            WHERE {where}
            GROUP BY id_programa, id_horario, periodo_inicio, periodo_fin, nivel_complejidad
            ORDER BY periodo_inicio, id_horario, nivel_complejidad
            FORMAT JSONEachRow
            """, ct);

        IReadOnlyList<JsonElement> correlacionesRaw = await ConsultarAsync($"""
            SELECT toString(id_programa) AS programa_id, toString(periodo_inicio) AS inicio_texto,
                   toString(periodo_fin) AS fin_texto,
                   countIf(presentes + ausentes + tardanzas + ausencias_justificadas > 0) AS imparticiones_evaluadas,
                   sum(estudiantes_asignados) AS elegibles,
                   corr(multiIf(nivel_complejidad = 'bajo', 1., nivel_complejidad = 'medio', 2., 3.),
                        if(presentes + ausentes + tardanzas + ausencias_justificadas = 0, NULL,
                           (presentes + tardanzas) * 100. / (presentes + ausentes + tardanzas + ausencias_justificadas))) AS pearson
            FROM fact_asistencia_ocupacion FINAL
            WHERE {where}
            GROUP BY id_programa, periodo_inicio, periodo_fin
            ORDER BY periodo_inicio, id_programa
            FORMAT JSONEachRow
            """, ct);

        IReadOnlyList<JsonElement> bloquesRaw = await ConsultarAsync($"""
            SELECT programa_id, inicio_texto, fin_texto, bloque_id, nivel_complejidad, creador_id,
                   imparticiones, elegibles, total_presentes AS presentes, total_ausentes AS ausentes,
                   total_tardanzas AS tardanzas, total_justificadas AS justificadas,
                   if(total_presentes + total_ausentes + total_tardanzas + total_justificadas = 0, NULL,
                      total_ausentes * 100. / (total_presentes + total_ausentes + total_tardanzas + total_justificadas)) AS tasa_inasistencia
            FROM
            (
                SELECT toString(id_programa) AS programa_id, toString(periodo_inicio) AS inicio_texto,
                       toString(periodo_fin) AS fin_texto, toString(id_bloque) AS bloque_id,
                       nivel_complejidad, toString(id_coordinador_creador) AS creador_id,
                       count() AS imparticiones, sum(estudiantes_asignados) AS elegibles,
                       sum(presentes) AS total_presentes, sum(ausentes) AS total_ausentes,
                       sum(tardanzas) AS total_tardanzas, sum(ausencias_justificadas) AS total_justificadas
                FROM fact_asistencia_ocupacion FINAL
                WHERE {where}
                GROUP BY id_programa, periodo_inicio, periodo_fin, id_bloque, nivel_complejidad, id_coordinador_creador
            ) AS resumen
            WHERE total_presentes + total_ausentes + total_tardanzas + total_justificadas > 0
            ORDER BY tasa_inasistencia DESC, ausentes DESC, bloque_id
            LIMIT 10
            FORMAT JSONEachRow
            """, ct);

        List<FilaDesempeno> filas = porComplejidad.Select(LeerDesempeno).ToList();
        Guid[] programaIds = filas.Select(x => x.ProgramaId)
            .Concat(correlacionesRaw.Select(x => Guid.Parse(Valor(x, "programa_id"))))
            .Concat(bloquesRaw.Select(x => Guid.Parse(Valor(x, "programa_id")))).Distinct().ToArray();
        Guid[] bloqueIds = bloquesRaw.Select(x => Guid.Parse(Valor(x, "bloque_id"))).Distinct().ToArray();
        Guid[] creadorIds = bloquesRaw.Select(x => Guid.Parse(Valor(x, "creador_id"))).Distinct().ToArray();
        Dictionary<Guid, string> programas = await db.Programas.AsNoTracking().Where(x => programaIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Nombre, ct);
        Dictionary<Guid, string> descripciones = await db.Bloques.AsNoTracking().Where(x => bloqueIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Descripcion, ct);
        Dictionary<Guid, string> creadores = await db.Personas.AsNoTracking().Where(x => creadorIds.Contains(x.IdPersona))
            .ToDictionaryAsync(x => x.IdPersona, x => x.NombrePersona, ct);

        var desempenoHorarios = filas.GroupBy(x => (x.ProgramaId, x.HorarioId, x.Inicio, x.Fin))
            .Select(g => new DesempenoHorarioReporte(g.Key.ProgramaId, Nombre(programas, g.Key.ProgramaId),
                g.Key.HorarioId, Periodo(g.Key.Inicio, g.Key.Fin), g.OrderBy(x => x.Nivel)
                    .Select(x => CrearComplejidad(x.Nivel, x.Imparticiones, x.Elegibles, x.Presentes,
                        x.Ausentes, x.Tardanzas, x.Justificadas)).ToArray()))
            .OrderBy(x => x.PeriodoAcademico).ThenBy(x => x.HorarioId).ToArray();

        var porComplejidadPrograma = filas.GroupBy(x => (x.ProgramaId, x.Inicio, x.Fin, x.Nivel))
            .ToDictionary(g => g.Key, g => CrearComplejidad(g.Key.Nivel, g.Sum(x => x.Imparticiones),
                g.Sum(x => x.Elegibles), g.Sum(x => x.Presentes), g.Sum(x => x.Ausentes),
                g.Sum(x => x.Tardanzas), g.Sum(x => x.Justificadas)));
        var correlaciones = correlacionesRaw.Select(x =>
        {
            Guid programaId = Guid.Parse(Valor(x, "programa_id"));
            DateOnly inicio = Fecha(x, "inicio_texto"), fin = Fecha(x, "fin_texto");
            double? pearson = x.GetProperty("pearson").ValueKind == JsonValueKind.Null
                ? null : x.GetProperty("pearson").GetDouble();
            var niveles = Enum.GetValues<NivelComplejidad>()
                .Where(n => porComplejidadPrograma.ContainsKey((programaId, inicio, fin, n)))
                .Select(n => porComplejidadPrograma[(programaId, inicio, fin, n)]).ToArray();
            return new CorrelacionProgramaReporte(programaId, Nombre(programas, programaId), Periodo(inicio, fin),
                Entero(x, "imparticiones_evaluadas"), Entero(x, "elegibles"), pearson, niveles);
        }).ToArray();

        var topBloques = bloquesRaw.Select(x =>
        {
            Guid programaId = Guid.Parse(Valor(x, "programa_id"));
            Guid bloqueId = Guid.Parse(Valor(x, "bloque_id"));
            Guid creadorId = Guid.Parse(Valor(x, "creador_id"));
            int presentes = Entero(x, "presentes"), ausentes = Entero(x, "ausentes");
            int tardanzas = Entero(x, "tardanzas"), justificadas = Entero(x, "justificadas");
            int registrados = presentes + ausentes + tardanzas + justificadas;
            int elegibles = Entero(x, "elegibles");
            return new BloqueConInasistenciaReporte(programaId, Nombre(programas, programaId),
                Periodo(Fecha(x, "inicio_texto"), Fecha(x, "fin_texto")), bloqueId,
                Nombre(descripciones, bloqueId), Enum.Parse<NivelComplejidad>(Valor(x, "nivel_complejidad"), true),
                creadorId, Nombre(creadores, creadorId), Entero(x, "imparticiones"), elegibles,
                presentes, ausentes, tardanzas, justificadas, Math.Max(0, elegibles - registrados),
                x.GetProperty("tasa_inasistencia").ValueKind == JsonValueKind.Null
                    ? null : x.GetProperty("tasa_inasistencia").GetDecimal());
        }).ToArray();

        return new ReportesAsistenciaResultado(desempenoHorarios, correlaciones, topBloques, []);
    }

    private async Task<IReadOnlyList<JsonElement>> ConsultarAsync(string consulta, CancellationToken ct)
    {
        var endpoint = new Uri(options.Endpoint.TrimEnd('/') + "/");
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{endpoint}?database={Uri.EscapeDataString(options.Database)}&query={Uri.EscapeDataString(consulta)}")
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "text/plain")
        };
        string credenciales = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Username}:{options.Password}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credenciales);
        using HttpResponseMessage response = await http.SendAsync(request, ct);
        string resultado = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"ClickHouse respondió {(int)response.StatusCode}: {resultado}", null, response.StatusCode);
        return resultado.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(linea => { using JsonDocument doc = JsonDocument.Parse(linea); return doc.RootElement.Clone(); }).ToArray();
    }

    private string ConstruirFiltro(FiltroReporteAsistencia filtro)
    {
        var condiciones = new List<string> { $"id_programa = toUUID('{filtro.ProgramaId}')" };
        if (filtro.HorarioId is { } horario) condiciones.Add($"id_horario = toUUID('{horario}')");
        if (filtro.Desde is { } desde) condiciones.Add($"fecha >= toDate('{desde:yyyy-MM-dd}')");
        if (filtro.Hasta is { } hasta) condiciones.Add($"fecha <= toDate('{hasta:yyyy-MM-dd}')");
        if (filtro.PeriodoAcademico is { } periodoTexto)
        {
            PeriodoAcademico periodo = PeriodoAcademico.Parse(periodoTexto);
            condiciones.Add($"periodo_inicio = toDate('{periodo.Inicio:yyyy-MM-dd}')");
            condiciones.Add($"periodo_fin = toDate('{periodo.Fin:yyyy-MM-dd}')");
        }
        return string.Join(" AND ", condiciones);
    }

    private static FilaDesempeno LeerDesempeno(JsonElement x) => new(
        Guid.Parse(Valor(x, "programa_id")), Guid.Parse(Valor(x, "horario_id")),
        Fecha(x, "inicio_texto"), Fecha(x, "fin_texto"),
        Enum.Parse<NivelComplejidad>(Valor(x, "nivel_complejidad"), true),
        Entero(x, "imparticiones"), Entero(x, "elegibles"), Entero(x, "presentes"),
        Entero(x, "ausentes"), Entero(x, "tardanzas"), Entero(x, "justificadas"));

    private static DesempenoComplejidadReporte CrearComplejidad(
        NivelComplejidad nivel, int imparticiones, int elegibles, int presentes, int ausentes, int tardanzas, int justificadas)
    {
        int registrados = presentes + ausentes + tardanzas + justificadas;
        return new DesempenoComplejidadReporte(nivel, imparticiones, elegibles, presentes, ausentes, tardanzas,
            justificadas, Math.Max(0, elegibles - registrados),
            registrados == 0 ? null : 100m * (presentes + tardanzas) / registrados,
            registrados == 0 ? null : 100m * ausentes / registrados);
    }

    private static string Valor(JsonElement x, string property) => x.GetProperty(property).GetString()!;
    private static int Entero(JsonElement x, string property) => checked((int)x.GetProperty(property).GetInt64());
    private static DateOnly Fecha(JsonElement x, string property) =>
        DateOnly.ParseExact(Valor(x, property), "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Periodo(DateOnly inicio, DateOnly fin) => new PeriodoAcademico(inicio, fin).ToString();
    private static string Nombre(IReadOnlyDictionary<Guid, string> nombres, Guid id) => nombres.GetValueOrDefault(id, id.ToString());

    private sealed record FilaDesempeno(
        Guid ProgramaId, Guid HorarioId, DateOnly Inicio, DateOnly Fin, NivelComplejidad Nivel,
        int Imparticiones, int Elegibles, int Presentes, int Ausentes, int Tardanzas, int Justificadas);
}
