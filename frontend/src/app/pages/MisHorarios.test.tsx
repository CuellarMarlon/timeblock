import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import { MisHorariosPage } from "./MisHorariosPage";

const mocks = vi.hoisted(() => ({
  listarAsignacionesDeEstudiante: vi.fn(),
  obtenerMiHorario: vi.fn(),
  sesion: vi.fn(),
}));

vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/asignaciones", () => ({
  listarAsignacionesDeEstudiante: mocks.listarAsignacionesDeEstudiante,
  obtenerMiHorario: mocks.obtenerMiHorario,
}));

const asignacion = {
  estudianteId: "e1",
  horarioId: "h1",
  programaId: "p1",
  programaNombre: "Medicina",
  periodoAcademico: "2026-2027",
  fechaAsignacion: "2026-11-02T09:30:00Z",
  fechaFinAsignacion: null,
  vigente: true,
};

function pagina(items: unknown[]) {
  return { items, page: 1, pageSize: 20, totalItems: items.length };
}

function sesionDe(rol: string) {
  mocks.sesion.mockReturnValue({ status: "success", data: { rol, personaId: "e1" } });
}

describe("MisHorariosPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    sesionDe("estudiante");
    mocks.listarAsignacionesDeEstudiante.mockResolvedValue(pagina([asignacion]));
    mocks.obtenerMiHorario.mockResolvedValue({
      id: "h1",
      programaNombre: "Medicina",
      periodoAcademico: "2026-2027",
      clases: [
        {
          bloque: "Anatomía",
          asignatura: "Ciencias",
          fecha: "2026-12-15",
          horaInicio: "08:00",
          horaFin: "10:00",
          aulaId: "a1",
          edificio: "Principal",
        },
      ],
    });
  });

  it("muestra los horarios asignados al estudiante de la sesión", async () => {
    render(<MisHorariosPage />);

    const fila = await screen.findByRole("row", { name: /2026-2027/ });
    expect(fila).toHaveTextContent("Vigente");
    expect(fila).toHaveTextContent("Medicina");
    expect(mocks.listarAsignacionesDeEstudiante.mock.calls[0][0]).toBe("e1");
  });

  it("consulta el detalle del horario seleccionado", async () => {
    const user = userEvent.setup();
    render(<MisHorariosPage />);
    await user.click(await screen.findByRole("button", { name: "Ver horario" }));
    expect(await screen.findByRole("region", { name: "Detalle de mi horario" })).toHaveTextContent(
      "Ciencias",
    );
    expect(screen.getByText("Anatomía")).toBeInTheDocument();
    expect(screen.getByText("Principal · a1")).toBeInTheDocument();
    expect(mocks.obtenerMiHorario).toHaveBeenCalledWith("h1", expect.any(AbortSignal));
  });

  it("muestra el estado vacío", async () => {
    mocks.listarAsignacionesDeEstudiante.mockResolvedValue(pagina([]));
    render(<MisHorariosPage />);

    expect(await screen.findByText("Todavía no tienes horarios asignados.")).toBeInTheDocument();
  });

  it("muestra el error de la API y permite reintentar", async () => {
    const user = userEvent.setup();
    mocks.listarAsignacionesDeEstudiante
      .mockRejectedValueOnce(new ApiError(500))
      .mockResolvedValueOnce(pagina([asignacion]));
    render(<MisHorariosPage />);

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Reintentar" }));

    expect(await screen.findByRole("row", { name: /2026-2027/ })).toBeInTheDocument();
  });

  it.each(["coordinador", "administrador", "jefeDepartamento"])(
    "al rol %s le muestra que la operación no está permitida y no consulta",
    (rol) => {
      sesionDe(rol);
      render(<MisHorariosPage />);

      expect(screen.getByRole("alert")).toHaveTextContent("La operación no está permitida.");
      expect(mocks.listarAsignacionesDeEstudiante).not.toHaveBeenCalled();
    },
  );

  it("muestra que se están comprobando los permisos", () => {
    mocks.sesion.mockReturnValue({ status: "loading" });
    render(<MisHorariosPage />);

    expect(screen.getByText("Comprobando permisos…")).toBeInTheDocument();
  });
});
