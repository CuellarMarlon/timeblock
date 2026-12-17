import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import { MiAsistenciaPage, ConsultaAsistenciaPage } from "./AsistenciaConsultaPage";

const mocks = vi.hoisted(() => ({
  sesion: vi.fn(),
  listarAsistencias: vi.fn(),
  listarAsistenciaImparticion: vi.fn(),
  obtenerAsistenciaImparticion: vi.fn(),
  listarAsignaciones: vi.fn(),
}));

vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/asistencias", () => ({
  listarAsistencias: mocks.listarAsistencias,
  listarAsistenciaImparticion: mocks.listarAsistenciaImparticion,
  obtenerAsistenciaImparticion: mocks.obtenerAsistenciaImparticion,
}));
vi.mock("../../api/asignaciones", () => ({
  listarAsignacionesDeEstudiante: mocks.listarAsignaciones,
}));

afterEach(() => vi.clearAllMocks());

const paginaVacia = { items: [], page: 1, pageSize: 100, totalItems: 0 };

function preparar(rol: "estudiante" | "jefeDepartamento") {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { cuentaId: "cu1", usuario: rol, rol, personaId: "e1", nombre: "Ana Pérez" },
  });
  mocks.listarAsistencias.mockResolvedValue({
    items: [
      {
        horarioId: "h1",
        bloqueId: "b1",
        fecha: "2026-12-15",
        estudianteId: "e1",
        estado: "presente",
      },
    ],
    page: 1,
    pageSize: 100,
    totalItems: 1,
  });
  mocks.listarAsistenciaImparticion.mockResolvedValue(paginaVacia);
  mocks.listarAsignaciones.mockResolvedValue({
    items: [
      { horarioId: "h1", programaNombre: "Medicina", periodoAcademico: "2026-2027", vigente: true },
    ],
    page: 1,
    pageSize: 20,
    totalItems: 1,
  });
  mocks.obtenerAsistenciaImparticion.mockResolvedValue({
    horarioId: "h1",
    bloqueId: "b1",
    fecha: "2026-12-15",
    estudianteId: "e1",
    estado: null,
  });
}

describe("pantallas de consulta de asistencia", () => {
  it("permite al estudiante consultar únicamente sus registros", async () => {
    preparar("estudiante");
    render(<MiAsistenciaPage />);

    expect(await screen.findByText("2026-12-15")).toBeInTheDocument();
    expect(within(screen.getByRole("table")).getByText("Presente")).toBeInTheDocument();
    expect(screen.queryByLabelText("Identificador del estudiante")).not.toBeInTheDocument();
    expect(mocks.listarAsistencias).toHaveBeenCalledWith(
      {},
      { page: 1, pageSize: 100 },
      expect.any(AbortSignal),
    );
  });

  it("conserva el control de paginación al cambiar de página de horarios", async () => {
    const user = userEvent.setup();
    preparar("estudiante");
    mocks.listarAsignaciones.mockImplementation(async (_id, _filtros, { page }) => ({
      items: [
        {
          horarioId: `h${page}`,
          programaNombre: "Medicina",
          periodoAcademico: "2026-2027",
          vigente: true,
        },
      ],
      page,
      pageSize: 20,
      totalItems: 41,
    }));
    render(<MiAsistenciaPage />);
    const paginacion = await screen.findByRole("navigation", {
      name: "Paginación de horarios para asistencia",
    });
    const siguiente = within(paginacion).getByRole("button", { name: "Siguiente" });
    await user.click(siguiente);
    expect(siguiente).toHaveFocus();
    expect(await screen.findByText("Página 2 de 3")).toBeInTheDocument();
    expect(siguiente).toHaveFocus();
  });

  it.each(["", "presente"])(
    "mantiene la consulta personal con horario, bloque, fecha y estado %s",
    async (estado) => {
      const user = userEvent.setup();
      preparar("estudiante");
      render(<MiAsistenciaPage />);
      await screen.findByText("2026-12-15");
      await screen.findByRole("option", { name: "Medicina · 2026-2027 · Vigente" });
      await user.selectOptions(screen.getByLabelText("Horario"), "h1");
      await user.click(screen.getByText("Filtro avanzado por bloque"));
      await user.type(screen.getByLabelText("Identificador del bloque"), "b1");
      fireEvent.change(screen.getByLabelText("Fecha exacta"), { target: { value: "2026-12-15" } });
      if (estado) await user.selectOptions(screen.getByLabelText("Estado de asistencia"), estado);
      await user.click(screen.getByRole("button", { name: "Consultar" }));
      expect(mocks.listarAsistencias).toHaveBeenLastCalledWith(
        expect.objectContaining({
          horarioId: "h1",
          bloqueId: "b1",
          fecha: "2026-12-15",
          estado: estado || undefined,
        }),
        { page: 1, pageSize: 100 },
        expect.any(AbortSignal),
      );
      expect(mocks.listarAsistenciaImparticion).not.toHaveBeenCalled();
      expect(mocks.obtenerAsistenciaImparticion).not.toHaveBeenCalled();
    },
  );

  it("permite al jefe consultar una impartición y distingue los registros faltantes", async () => {
    const user = userEvent.setup();
    preparar("jefeDepartamento");
    mocks.listarAsistenciaImparticion.mockResolvedValue({
      items: [
        { estudianteId: "e1", nombreEstudiante: "Ana Pérez", estado: "ausente" },
        { estudianteId: "e2", nombreEstudiante: "Luis Gómez", estado: null },
      ],
      page: 1,
      pageSize: 100,
      totalItems: 2,
    });
    render(<ConsultaAsistenciaPage />);

    await user.type(screen.getByLabelText("Identificador del horario"), "h1");
    await user.type(screen.getByLabelText("Identificador del bloque"), "b1");
    fireEvent.change(screen.getByLabelText("Fecha exacta"), {
      target: { value: "2026-12-15" },
    });
    await user.click(screen.getByRole("button", { name: "Consultar" }));

    expect(await screen.findByText("Ana Pérez")).toBeInTheDocument();
    expect(
      within(screen.getByRole("row", { name: /Ana Pérez/ })).getByText("Ausente"),
    ).toBeInTheDocument();
    expect(
      within(screen.getByRole("row", { name: /Luis Gómez/ })).getByText("Sin registrar"),
    ).toBeInTheDocument();
    expect(mocks.listarAsistenciaImparticion).toHaveBeenCalledWith(
      { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
      { page: 1, pageSize: 100 },
      expect.any(AbortSignal),
    );
  });

  it("permite al jefe consultar un estudiante concreto aunque no tenga registro", async () => {
    const user = userEvent.setup();
    preparar("jefeDepartamento");
    render(<ConsultaAsistenciaPage />);

    await user.type(screen.getByLabelText("Identificador del estudiante"), "e1");
    await user.type(screen.getByLabelText("Identificador del horario"), "h1");
    await user.type(screen.getByLabelText("Identificador del bloque"), "b1");
    fireEvent.change(screen.getByLabelText("Fecha exacta"), {
      target: { value: "2026-12-15" },
    });
    await user.click(screen.getByRole("button", { name: "Consultar" }));

    expect(await screen.findByText("Sin registrar")).toBeInTheDocument();
    expect(mocks.obtenerAsistenciaImparticion).toHaveBeenCalledWith(
      { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
      "e1",
      expect.any(AbortSignal),
    );
  });

  it("exige criterios de búsqueda al jefe de departamento", async () => {
    const user = userEvent.setup();
    preparar("jefeDepartamento");
    render(<ConsultaAsistenciaPage />);

    await user.click(screen.getByRole("button", { name: "Consultar" }));
    expect(screen.getByRole("alert")).toHaveTextContent("al menos un criterio");
    expect(mocks.listarAsistencias).not.toHaveBeenCalled();
  });

  it("valida que la fecha exacta no se combine con un rango", async () => {
    const user = userEvent.setup();
    preparar("jefeDepartamento");
    render(<ConsultaAsistenciaPage />);

    fireEvent.change(screen.getByLabelText("Fecha exacta"), {
      target: { value: "2026-12-15" },
    });
    fireEvent.change(screen.getByLabelText("Fecha desde"), {
      target: { value: "2026-12-01" },
    });
    await user.click(screen.getByRole("button", { name: "Consultar" }));

    expect(screen.getByRole("alert")).toHaveTextContent("no se puede combinar");
    expect(mocks.listarAsistencias).not.toHaveBeenCalled();
  });

  it("muestra los errores devueltos por el servidor", async () => {
    preparar("estudiante");
    mocks.listarAsistencias.mockRejectedValue(new ApiError(403));
    render(<MiAsistenciaPage />);
    expect(await screen.findByRole("alert")).toHaveTextContent("no está permitida");
  });

  it("rechaza el acceso a la consulta global para un estudiante", () => {
    preparar("estudiante");
    render(<ConsultaAsistenciaPage />);
    expect(screen.getByRole("alert")).toHaveTextContent("no está permitida");
  });
});
