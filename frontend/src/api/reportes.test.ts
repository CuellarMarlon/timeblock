import { afterEach, describe, expect, it, vi } from "vitest";
import { apiClient } from "./client";
import { listarReporte, obtenerGraficosReporte, obtenerReporteAsistencia } from "./reportes";

describe("servicio de reportes", () => {
  afterEach(() => vi.restoreAllMocks());

  it("consulta una página con filtros y ordenación en el servidor", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({
      items: [],
      page: 2,
      pageSize: 20,
      totalItems: 0,
    });
    const signal = new AbortController().signal;

    await listarReporte(
      "horarios-generados",
      {
        programaId: "programa-1",
        estado: "validado",
        page: 2,
        pageSize: 20,
        ordenarPor: "fechaCreacion",
        direccion: "desc",
      },
      signal,
    );

    expect(get).toHaveBeenCalledWith("/api/reportes/horarios-generados", {
      query: {
        programaId: "programa-1",
        estado: "validado",
        page: 2,
        pageSize: 20,
        ordenarPor: "fechaCreacion",
        direccion: "desc",
      },
      signal,
    });
  });

  it("solicita gráficos con filtros y sin parámetros de página u orden", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({ graficos: [] });

    await obtenerGraficosReporte("bloques-mas-impartidos", {
      programaId: "programa-2",
      limite: 10,
    });

    expect(get).toHaveBeenCalledWith("/api/reportes/bloques-mas-impartidos/graficos", {
      query: { programaId: "programa-2", limite: 10 },
      signal: undefined,
    });
  });

  it.each(["bloques-mas-impartidos", "comparacion-programas"] as const)(
    "adapta la lista real de %s sin perder filas",
    async (reporte) => {
      vi.spyOn(apiClient, "get").mockResolvedValue([
        { programaNombre: "A" },
        { programaNombre: "B" },
      ]);
      const resultado = await listarReporte(reporte);
      expect(resultado.items).toHaveLength(2);
      expect(resultado.totalItems).toBe(2);
    },
  );

  it("consulta asistencia/desempeño con filtros", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({
      desempenoHorarios: [],
      correlaciones: [],
      diezBloquesMayorInasistencia: [],
      comparacionSolicitantes: [],
    });
    const filtros = {
      programaId: "p1",
      periodoAcademico: "2026-2027",
      horarioId: "h1",
      desde: "2026-09-01",
      hasta: "2026-12-31",
    };
    await obtenerReporteAsistencia(filtros);
    expect(get).toHaveBeenCalledWith("/api/reportes/asistencia-desempeno", {
      query: filtros,
      signal: undefined,
    });
  });
});
