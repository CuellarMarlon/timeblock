import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import { AsistenciaCoordinadorPage } from "./AsistenciaCoordinadorPage";

const mocks = vi.hoisted(() => ({
  sesion: vi.fn(),
  listarHorarios: vi.fn(),
  listarAsistenciaImparticion: vi.fn(),
  registrarAsistencia: vi.fn(),
}));

vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/horarios", () => ({ listarHorarios: mocks.listarHorarios }));
vi.mock("../../api/asistencias", () => ({
  listarAsistenciaImparticion: mocks.listarAsistenciaImparticion,
  registrarAsistencia: mocks.registrarAsistencia,
}));

afterEach(() => vi.clearAllMocks());

const horario = {
  id: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-08-01",
  fechaCreacion: "2026-08-01T10:00:00Z",
  estado: "generado" as const,
  cantTotalBloques: 1,
  bloques: [
    {
      bloqueId: "b1",
      descripcion: "Anatomía · Bloque 1",
      asignaturaId: "a1",
      tipoActividad: "teoria" as const,
      nivelComplejidad: "medio" as const,
      fecha: "2026-12-15",
      horaInicio: "08:00",
      horaFin: "10:00",
      periodoImp: null,
      aulaId: null,
    },
  ],
};

const estudiantes = {
  items: [
    { estudianteId: "e1", nombreEstudiante: "Ana Pérez", estado: "ausente" as const },
    { estudianteId: "e2", nombreEstudiante: "Luis Gómez", estado: null },
  ],
  page: 1,
  pageSize: 100,
  totalItems: 2,
};

function preparar(rol = "coordinador") {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { cuentaId: "cu1", usuario: "coord", rol, personaId: "c1", nombre: "Coordinador" },
  });
  mocks.listarHorarios.mockResolvedValue({
    items: [horario],
    page: 1,
    pageSize: 100,
    totalItems: 1,
  });
  mocks.listarAsistenciaImparticion.mockResolvedValue(estudiantes);
}

describe("AsistenciaCoordinadorPage", () => {
  it("distingue una ausencia confirmada de una asistencia sin registrar", async () => {
    preparar();
    render(<AsistenciaCoordinadorPage />);

    const filaAna = (await screen.findByText("Ana Pérez")).closest("tr")!;
    const filaLuis = screen.getByText("Luis Gómez").closest("tr")!;
    expect(within(filaAna).getByText("Ausente", { selector: ".badge" })).toBeInTheDocument();
    expect(within(filaLuis).getByText("Sin registrar", { selector: ".badge" })).toBeInTheDocument();
    expect(screen.getByText("Anatomía · Bloque 1 · 2026-12-15")).toBeInTheDocument();
  });

  it("permite registrar la asistencia y vuelve a consultar la impartición", async () => {
    const user = userEvent.setup();
    preparar();
    mocks.registrarAsistencia.mockResolvedValue({
      horarioId: "h1",
      bloqueId: "b1",
      fecha: "2026-12-15",
      estudianteId: "e2",
      estado: "presente",
    });
    render(<AsistenciaCoordinadorPage />);

    const selector = await screen.findByRole("combobox", { name: "Estado para Luis Gómez" });
    await user.selectOptions(selector, "presente");
    await user.click(screen.getByRole("button", { name: "Registrar" }));

    await waitFor(() =>
      expect(mocks.registrarAsistencia).toHaveBeenCalledWith(
        { horarioId: "h1", bloqueId: "b1", fecha: "2026-12-15" },
        "e2",
        "presente",
      ),
    );
    expect(await screen.findByRole("status")).toHaveTextContent("guardada correctamente");
    expect(mocks.listarAsistenciaImparticion).toHaveBeenCalledTimes(2);
  });

  it.each([
    [403, "no está permitida"],
    [409, "conflicto"],
  ])("muestra el error %i en la fila afectada", async (status, mensaje) => {
    const user = userEvent.setup();
    preparar();
    mocks.registrarAsistencia.mockRejectedValue(new ApiError(status));
    render(<AsistenciaCoordinadorPage />);

    const selector = await screen.findByRole("combobox", { name: "Estado para Luis Gómez" });
    await user.selectOptions(selector, "presente");
    await user.click(screen.getByRole("button", { name: "Registrar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(mensaje);
  });

  it("bloquea el acceso de perfiles distintos al coordinador", () => {
    preparar("estudiante");
    render(<AsistenciaCoordinadorPage />);
    expect(screen.getByRole("alert")).toHaveTextContent("no está permitida");
  });
});
