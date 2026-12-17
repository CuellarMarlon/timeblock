import { afterEach, describe, expect, it, vi } from "vitest";
import { exportarReportePdf, exportarListadoPdf, exportarMisDatosPdf } from "./exportaciones";

afterEach(() => vi.unstubAllGlobals());

describe("exportaciones PDF", () => {
  it("envía todos los programas de una comparación como parámetros repetidos", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(new Blob(["pdf"]), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    await exportarReportePdf("comparacion-programas", { programaIds: ["p1", "p2"] });
    const url = new URL(fetchMock.mock.calls[0][0]);
    expect(url.searchParams.getAll("programaIds")).toEqual(["p1", "p2"]);
  });

  it("envía los filtros del informe de asistencia al PDF", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(new Blob(["pdf"]), { status: 200 }));
    vi.stubGlobal("fetch", fetchMock);
    await exportarReportePdf("asistencia-desempeno", {
      programaId: "p1",
      periodoAcademico: "2026-2027",
      horarioId: "h1",
      desde: "2026-09-01",
      hasta: "2026-12-31",
      incluirGraficos: true,
    });
    const url = new URL(fetchMock.mock.calls[0][0]);
    expect(url.pathname).toBe("/api/exportaciones/reportes/asistencia-desempeno");
    expect(url.searchParams.get("programaId")).toBe("p1");
    expect(url.searchParams.get("horarioId")).toBe("h1");
    expect(url.searchParams.get("incluirGraficos")).toBe("true");
  });
  it("envía filtros, orden y paginación con la sesión de usuario", async () => {
    const fetchMock = vi.fn().mockImplementation(() =>
      Promise.resolve(
        new Response(new Blob(["pdf"]), {
          status: 200,
          headers: {
            "Content-Type": "application/pdf",
            "Content-Disposition": 'attachment; filename="horarios.pdf"',
          },
        }),
      ),
    );

    vi.stubGlobal("fetch", fetchMock);

    const resultado = await exportarReportePdf("horarios-generados", {
      programaId: "p-1",
      ordenarPor: "estado",
      direccion: "desc",
      page: 2,
      pageSize: 20,
      incluirGraficos: true,
    });

    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining("/api/exportaciones/reportes/horarios-generados?"),
      expect.objectContaining({ credentials: "include" }),
    );
    expect(resultado.nombre).toBe("horarios.pdf");
    expect(resultado.blob).toBeInstanceOf(Blob);
  });

  it("muestra el detalle Problem Details cuando el servidor rechaza la descarga", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(
        new Response(
          JSON.stringify({
            title: "Solicitud inválida",
            detail: "Reduce los filtros para exportar.",
          }),
          {
            status: 400,
            headers: { "Content-Type": "application/problem+json" },
          },
        ),
      ),
    );

    await expect(exportarReportePdf("horarios-generados", {})).rejects.toThrow(
      "Reduce los filtros para exportar.",
    );
  });

  it("utiliza los endpoints de listados y datos personales", async () => {
    const fetchMock = vi
      .fn()
      .mockImplementation(() => Promise.resolve(new Response(new Blob(["pdf"]), { status: 200 })));

    vi.stubGlobal("fetch", fetchMock);

    await exportarListadoPdf("personas", { tipoPerfil: "coordinador" });
    await exportarMisDatosPdf();

    expect(fetchMock.mock.calls[0][0]).toContain(
      "/api/exportaciones/listados/personas?tipoPerfil=coordinador",
    );
    expect(fetchMock.mock.calls[1][0]).toContain("/api/exportaciones/mis-datos");
  });
});
