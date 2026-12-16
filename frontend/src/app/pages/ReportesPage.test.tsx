import { describe, expect, it, vi } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { listarReporte, obtenerGraficosReporte } from "../../api/reportes";
import { ReportesPage } from "./ReportesPage";

const mocks = vi.hoisted(() => ({ listar: vi.fn(), graficos: vi.fn(), sesion: vi.fn() }));
vi.mock("../../api/reportes", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../../api/reportes")>();
  return { ...actual, listarReporte: mocks.listar, obtenerGraficosReporte: mocks.graficos };
});
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));

function renderPage() {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { rol: "coordinador", personaId: "c1", nombre: "Ana" },
  });
  mocks.listar.mockResolvedValue({
    items: [{ id: "h1", programa: "Medicina", estado: "validado" }],
    page: 1,
    pageSize: 20,
    totalItems: 1,
  });
  mocks.graficos.mockResolvedValue({
    graficos: [
      {
        id: "horariosPorEstado",
        titulo: "Horarios por estado",
        tipo: "barras",
        ejeX: "Estado",
        ejeY: "Cantidad",
        series: [
          {
            nombre: "Horarios",
            puntos: [
              { clave: "validado", etiqueta: "Validados", valor: 4 },
              { clave: "pendiente", etiqueta: "Pendientes", valor: null },
            ],
          },
        ],
      },
    ],
  });
  return render(
    <MemoryRouter>
      <ReportesPage />
    </MemoryRouter>,
  );
}

describe("ReportesPage", () => {
  it("consulta y presenta el primer reporte", async () => {
    renderPage();
    expect(await screen.findByText("Medicina")).toBeInTheDocument();
    expect(listarReporte).toHaveBeenCalledWith(
      "horarios-generados",
      { page: 1, pageSize: 20 },
      expect.any(AbortSignal),
    );
  });

  it("permite cambiar de reporte y aplicar filtros", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText("Medicina");
    await user.click(screen.getByRole("tab", { name: /Bloques más impartidos/ }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenCalledWith(
        "bloques-mas-impartidos",
        expect.objectContaining({ page: 1, pageSize: 20 }),
        expect.any(AbortSignal),
      ),
    );
    await user.clear(screen.getByLabelText("Programa / ID de programa"));
    await user.type(screen.getByLabelText("Programa / ID de programa"), "p-2");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "bloques-mas-impartidos",
        expect.objectContaining({ programaId: "p-2", limite: 10, page: 1 }),
        expect.any(AbortSignal),
      ),
    );
  });

  it("oculta los reportes a perfiles sin permiso", () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "estudiante", personaId: "e1", nombre: "Luis" },
    });
    render(
      <MemoryRouter>
        <ReportesPage />
      </MemoryRouter>,
    );
    expect(
      screen.getByText("Tu perfil no tiene acceso a los reportes académicos."),
    ).toBeInTheDocument();
  });
});

describe("ordenación de reportes", () => {
  it("ordena en el servidor y reinicia la paginación al cambiar de columna", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText("Medicina");

    await user.click(screen.getByRole("button", { name: /Ordenar por Estado/ }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ ordenarPor: "estado", direccion: "asc", page: 1 }),
        expect.any(AbortSignal),
      ),
    );

    await user.click(screen.getByRole("button", { name: /Ordenar por Estado/ }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ ordenarPor: "estado", direccion: "desc", page: 1 }),
        expect.any(AbortSignal),
      ),
    );
  });
});

describe("gráficos de reportes", () => {
  it("presenta los indicadores y diferencia los valores sin datos", async () => {
    renderPage();
    expect(await screen.findByRole("heading", { name: "Horarios por estado" })).toBeInTheDocument();
    expect(screen.getByLabelText("Pendientes: sin datos")).toBeInTheDocument();
    expect(obtenerGraficosReporte).toHaveBeenCalledWith(
      "horarios-generados",
      {},
      expect.any(AbortSignal),
    );
  });

  it("consulta nuevamente los gráficos cuando cambian los filtros", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("heading", { name: "Horarios por estado" });
    await user.clear(screen.getByLabelText("Programa / ID de programa"));
    await user.type(screen.getByLabelText("Programa / ID de programa"), "p-3");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(obtenerGraficosReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ programaId: "p-3" }),
        expect.any(AbortSignal),
      ),
    );
  });
});
