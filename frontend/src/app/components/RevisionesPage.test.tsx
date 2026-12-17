import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { RevisionesPage } from "../pages/RevisionesPage";

const mocks = vi.hoisted(() => ({
  cargarCatalogos: vi.fn(),
  listarRevisiones: vi.fn(),
  listarHorarios: vi.fn(),
  sesion: vi.fn(),
}));

vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/catalogos", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/catalogos")>()),
  cargarCatalogos: mocks.cargarCatalogos,
}));
vi.mock("../../api/revisiones", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/revisiones")>()),
  listarRevisiones: mocks.listarRevisiones,
}));
vi.mock("../../api/horarios", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/horarios")>()),
  listarHorarios: mocks.listarHorarios,
}));

const catalogos = {
  programas: [{ id: "p1", nombre: "Ingeniería Informática", planEstudio: "2024" }],
  asignaturas: [],
  coordinadores: [],
};

const pendiente = {
  id: "r1",
  horarioId: "h1",
  programaId: "p1",
  jefeDepartamentoId: "j1",
  fechaRevision: "2026-10-12T14:30:00Z",
  decision: "solicitarNuevaGeneracion",
  observaciones: null,
  criteriosNuevaGeneracion: "Más práctica",
  estadoHorario: "requiereRegeneracion",
  horarioSustitutoId: null,
};

function pagina(items: unknown[]) {
  return { items, page: 1, pageSize: 20, totalItems: items.length };
}

function sesionDe(rol: string) {
  mocks.sesion.mockReturnValue({ status: "success", data: { rol, personaId: "x" } });
}

function renderPagina() {
  return render(
    <MemoryRouter>
      <RevisionesPage />
    </MemoryRouter>,
  );
}

describe("RevisionesPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.cargarCatalogos.mockResolvedValue(catalogos);
    mocks.listarRevisiones.mockResolvedValue(pagina([pendiente]));
    mocks.listarHorarios.mockResolvedValue(pagina([]));
    sesionDe("coordinador");
  });

  it("muestra la carga y después las revisiones con su programa", async () => {
    renderPagina();

    expect(screen.getByText("Cargando revisiones…")).toBeInTheDocument();
    const fila = await screen.findByRole("row", { name: /Ingeniería Informática/ });
    expect(fila).toHaveTextContent("Nueva generación");
    expect(fila).toHaveTextContent("requiereRegeneracion");
  });

  it("pide por defecto solo las pendientes de regenerar", async () => {
    renderPagina();
    await screen.findByRole("row", { name: /Ingeniería Informática/ });

    const [filtros, paginacion] = mocks.listarRevisiones.mock.lastCall ?? [];
    expect(filtros).toEqual({ pendienteRegeneracion: true });
    expect(paginacion).toEqual({ page: 1, pageSize: 20 });
  });

  it("quita el filtro de pendientes", async () => {
    const user = userEvent.setup();
    renderPagina();
    await screen.findByRole("row", { name: /Ingeniería Informática/ });

    await user.click(screen.getByLabelText("Solo pendientes de regenerar"));

    const [filtros] = mocks.listarRevisiones.mock.lastCall ?? [];
    expect(filtros).toEqual({ pendienteRegeneracion: undefined });
  });

  it("muestra el estado vacío", async () => {
    mocks.listarRevisiones.mockResolvedValue(pagina([]));
    renderPagina();

    expect(await screen.findByText("No hay horarios pendientes de regenerar.")).toBeInTheDocument();
  });

  it("muestra el error de la API y permite reintentar", async () => {
    const user = userEvent.setup();
    mocks.listarRevisiones
      .mockRejectedValueOnce(new ApiError(500))
      .mockResolvedValueOnce(pagina([pendiente]));
    renderPagina();

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Reintentar" }));

    expect(await screen.findByRole("row", { name: /Ingeniería Informática/ })).toBeInTheDocument();
  });

  it("ofrece generar el sustituto al coordinador", async () => {
    renderPagina();

    expect(await screen.findByRole("link", { name: "Generar sustituto" })).toHaveAttribute(
      "href",
      "/revisiones/r1/regenerar",
    );
    expect(screen.getByRole("link", { name: "Ver horario" })).toHaveAttribute(
      "href",
      "/horarios/h1",
    );
  });

  it("no ofrece generar el sustituto al jefe", async () => {
    sesionDe("jefeDepartamento");
    renderPagina();

    await screen.findByRole("row", { name: /Ingeniería Informática/ });
    expect(screen.queryByRole("link", { name: "Generar sustituto" })).not.toBeInTheDocument();
    expect(screen.getByLabelText("Solo pendientes de regenerar")).not.toBeChecked();
    expect(mocks.listarRevisiones.mock.lastCall?.[0]).toEqual({ pendienteRegeneracion: undefined });
  });

  it("ofrece a jefatura los horarios pendientes de revisión con enlace al detalle", async () => {
    sesionDe("jefeDepartamento");
    mocks.listarHorarios.mockResolvedValue(
      pagina([{ id: "h2", programaId: "p1", coordinadorId: "c1", periodoAcademico: "2026-2027" }]),
    );
    renderPagina();

    expect(await screen.findByRole("link", { name: /Revisar horario 2026-2027/ })).toHaveAttribute(
      "href",
      "/horarios/h2",
    );
    expect(mocks.listarHorarios).toHaveBeenCalledWith(
      { estado: "enRevision" },
      { page: 1, pageSize: 20 },
      expect.any(AbortSignal),
    );
  });

  it("enlaza al sustituto cuando ya existe y no ofrece generarlo otra vez", async () => {
    mocks.listarRevisiones.mockResolvedValue(
      pagina([{ ...pendiente, horarioSustitutoId: "h2", estadoHorario: "rechazado" }]),
    );
    renderPagina();

    expect(await screen.findByRole("link", { name: "Ver sustituto" })).toHaveAttribute(
      "href",
      "/horarios/h2",
    );
    expect(screen.queryByRole("link", { name: "Generar sustituto" })).not.toBeInTheDocument();
  });
});
