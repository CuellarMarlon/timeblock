import { afterEach, describe, expect, it, vi } from "vitest";
import { apiClient } from "./client";
import {
  listarAsistenciaImparticion,
  listarAsistencias,
  obtenerAsistenciaImparticion,
  registrarAsistencia,
} from "./asistencias";

afterEach(() => vi.restoreAllMocks());

describe("API de asistencia", () => {
  it("consulta los estudiantes de una impartición con paginación", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({ items: [] });
    const signal = new AbortController().signal;

    await listarAsistenciaImparticion(
      { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
      { page: 2, pageSize: 50 },
      signal,
    );

    expect(get).toHaveBeenCalledWith("/api/horarios/h1/imparticiones/b1/2026-12-15/asistencias", {
      query: { page: 2, pageSize: 50 },
      signal,
    });
  });

  it("consulta directamente el estado de un estudiante en una impartición", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({});
    const signal = new AbortController().signal;

    await obtenerAsistenciaImparticion(
      { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
      "e1",
      signal,
    );

    expect(get).toHaveBeenCalledWith(
      "/api/horarios/h1/imparticiones/b1/2026-12-15/asistencias/e1",
      { signal },
    );
  });

  it("registra o modifica el estado de un estudiante mediante PUT", async () => {
    const put = vi.spyOn(apiClient, "put").mockResolvedValue({});

    await registrarAsistencia(
      { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
      "e1",
      "presente",
    );

    expect(put).toHaveBeenCalledWith(
      "/api/horarios/h1/imparticiones/b1/2026-12-15/asistencias/e1",
      { estado: "presente" },
    );
  });

  it("consulta el listado general con filtros y paginación", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({ items: [] });

    await listarAsistencias(
      {
        estudianteId: "e1",
        horarioId: "h1",
        bloqueId: "b1",
        desde: "2026-12-01",
        hasta: "2026-12-15",
      },
      { page: 1, pageSize: 20 },
    );

    expect(get).toHaveBeenCalledWith("/api/asistencias", {
      query: {
        estudianteId: "e1",
        horarioId: "h1",
        bloqueId: "b1",
        desde: "2026-12-01",
        hasta: "2026-12-15",
        page: 1,
        pageSize: 20,
      },
      signal: undefined,
    });
  });
});
