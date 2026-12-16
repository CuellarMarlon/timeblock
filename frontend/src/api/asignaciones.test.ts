import { afterEach, describe, expect, it, vi } from "vitest";
import { apiClient } from "./client";
import { listarAsignacionesEstudiante } from "./asignaciones";

describe("servicio API de asignaciones del estudiante", () => {
  afterEach(() => vi.restoreAllMocks());

  it("consulta las asignaciones vigentes del estudiante autenticado", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({ items: [] });
    const signal = new AbortController().signal;

    await listarAsignacionesEstudiante("estudiante-1", true, { page: 1, pageSize: 100 }, signal);

    expect(get).toHaveBeenCalledWith("/api/estudiantes/estudiante-1/asignaciones", {
      query: { vigentes: true, page: 1, pageSize: 100 },
      signal,
    });
  });
});
