import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import type { Horario } from "../../api/horarios";
import type { Sesion } from "../../api/sesion";
import { AsignacionesHorario } from "./AsignacionesHorario";

const mocks = vi.hoisted(() => ({
  listarAsignacionesDeHorario: vi.fn(),
  asignarHorario: vi.fn(),
  cerrarAsignacion: vi.fn(),
  listarMatriculasDePrograma: vi.fn(),
  listarPersonas: vi.fn(),
}));

vi.mock("../../api/asignaciones", () => ({
  listarAsignacionesDeHorario: mocks.listarAsignacionesDeHorario,
  asignarHorario: mocks.asignarHorario,
  cerrarAsignacion: mocks.cerrarAsignacion,
}));
vi.mock("../../api/enrollments", () => ({
  listarMatriculasDePrograma: mocks.listarMatriculasDePrograma,
}));
vi.mock("../../api/persons", () => ({ listarPersonas: mocks.listarPersonas }));

const horario: Horario = {
  id: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-09-01",
  fechaCreacion: "2026-10-01T12:00:00Z",
  estado: "aprobado",
  cantTotalBloques: 1,
  bloques: [],
};

const sesion: Sesion = {
  cuentaId: "s1",
  usuario: "ana",
  rol: "coordinador",
  personaId: "c1",
  nombre: "Ana",
};

const luis = { id: "e1", nombre: "Luis", perfil: { tipo: "estudiante" } };
const eva = { id: "e2", nombre: "Eva", perfil: { tipo: "estudiante" } };

const asignacionDeLuis = {
  estudianteId: "e1",
  horarioId: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  fechaAsignacion: "2026-11-02T09:30:00Z",
  fechaFinAsignacion: null,
  vigente: true,
};

function pagina(items: unknown[]) {
  return { items, page: 1, pageSize: 100, totalItems: items.length };
}

function renderComponente() {
  return render(<AsignacionesHorario horario={horario} sesion={sesion} />);
}

describe("AsignacionesHorario", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.listarPersonas.mockResolvedValue(pagina([luis, eva]));
    mocks.listarMatriculasDePrograma.mockResolvedValue(
      pagina([
        { estudianteId: "e1", programaId: "p1" },
        { estudianteId: "e2", programaId: "p1" },
      ]),
    );
    mocks.listarAsignacionesDeHorario.mockResolvedValue(pagina([asignacionDeLuis]));
  });

  it("lista las asignaciones del horario con su estado", async () => {
    renderComponente();

    const fila = await screen.findByRole("row", { name: /Luis/ });
    expect(fila).toHaveTextContent("Vigente");
  });

  it("muestra el estado vacío si no hay asignaciones", async () => {
    mocks.listarAsignacionesDeHorario.mockResolvedValue(pagina([]));
    renderComponente();

    expect(
      await screen.findByText("Este horario todavía no está asignado a ningún estudiante."),
    ).toBeInTheDocument();
  });

  it("muestra el error de la API al listar y permite reintentar", async () => {
    const user = userEvent.setup();
    mocks.listarAsignacionesDeHorario
      .mockRejectedValueOnce(new ApiError(403))
      .mockResolvedValueOnce(pagina([asignacionDeLuis]));
    renderComponente();

    expect(await screen.findByText("La operación no está permitida.")).toBeInTheDocument();
    await user.click(screen.getAllByRole("button", { name: "Reintentar" })[0]);

    expect(await screen.findByRole("row", { name: /Luis/ })).toBeInTheDocument();
  });

  it("ofrece solo a los matriculados que no tienen el horario vigente", async () => {
    renderComponente();

    expect(await screen.findByLabelText("Eva")).toBeInTheDocument();
    expect(screen.queryByLabelText("Luis")).not.toBeInTheDocument();
  });

  it("exige seleccionar al menos un estudiante", async () => {
    const user = userEvent.setup();
    renderComponente();

    await user.click(await screen.findByRole("button", { name: "Asignar horario" }));

    expect(screen.getByText("Selecciona al menos un estudiante.")).toBeInTheDocument();
    expect(mocks.asignarHorario).not.toHaveBeenCalled();
  });

  it("asigna con el coordinador de la sesión e informa del resultado", async () => {
    const user = userEvent.setup();
    mocks.asignarHorario.mockResolvedValue({
      asignados: 1,
      rechazados: 0,
      resultados: [
        {
          estudianteId: "e2",
          asignado: true,
          fechaAsignacion: "2026-11-03T10:00:00Z",
          motivo: null,
        },
      ],
    });
    renderComponente();

    await user.click(await screen.findByLabelText("Eva"));
    await user.click(screen.getByRole("button", { name: "Asignar horario" }));

    expect(mocks.asignarHorario).toHaveBeenCalledWith("h1", "c1", ["e2"]);
    expect(await screen.findByText("Asignados: 1. Rechazados: 0.")).toBeInTheDocument();
    expect(screen.getByText(/Eva: asignado/)).toBeInTheDocument();
  });

  it("muestra el motivo de los estudiantes rechazados", async () => {
    const user = userEvent.setup();
    mocks.asignarHorario.mockResolvedValue({
      asignados: 0,
      rechazados: 1,
      resultados: [
        {
          estudianteId: "e2",
          asignado: false,
          fechaAsignacion: null,
          motivo: "Ya tiene un horario vigente que se solapa.",
        },
      ],
    });
    renderComponente();

    await user.click(await screen.findByLabelText("Eva"));
    await user.click(screen.getByRole("button", { name: "Asignar horario" }));

    expect(
      await screen.findByText(/Eva: no asignado\. Ya tiene un horario vigente que se solapa\./),
    ).toBeInTheDocument();
  });

  it("muestra el error de la API al asignar (409 horario no aprobado)", async () => {
    const user = userEvent.setup();
    mocks.asignarHorario.mockRejectedValue(
      new ApiError(409, { status: 409, detail: "El horario no está aprobado." }),
    );
    renderComponente();

    await user.click(await screen.findByLabelText("Eva"));
    await user.click(screen.getByRole("button", { name: "Asignar horario" }));

    expect(await screen.findByText("El horario no está aprobado.")).toBeInTheDocument();
  });

  it("pide confirmación y cierra una asignación abierta", async () => {
    const user = userEvent.setup();
    mocks.cerrarAsignacion.mockResolvedValue({
      ...asignacionDeLuis,
      fechaFinAsignacion: "2026-11-05T09:30:00Z",
      vigente: false,
    });
    renderComponente();

    await user.click(await screen.findByRole("button", { name: "Cerrar la asignación de Luis" }));
    expect(mocks.cerrarAsignacion).not.toHaveBeenCalled();
    await user.click(screen.getByRole("button", { name: "Confirmar cierre" }));

    expect(mocks.cerrarAsignacion).toHaveBeenCalledWith("h1", "e1");
    expect(await screen.findByText("Asignación de Luis cerrada.")).toBeInTheDocument();
  });

  it("no ofrece cerrar una asignación ya cerrada", async () => {
    mocks.listarAsignacionesDeHorario.mockResolvedValue(
      pagina([{ ...asignacionDeLuis, fechaFinAsignacion: "2026-11-05T09:30:00Z", vigente: false }]),
    );
    renderComponente();

    const fila = await screen.findByRole("row", { name: /Luis/ });
    expect(fila).toHaveTextContent("Cerrada");
    expect(screen.queryByRole("button", { name: /Cerrar la asignación/ })).not.toBeInTheDocument();
  });
});
