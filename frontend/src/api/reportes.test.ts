import { afterEach, describe, expect, it, vi } from "vitest";
import { apiClient } from "./client";
import { listarReporte, obtenerGraficosReporte } from "./reportes";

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
});
