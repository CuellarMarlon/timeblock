import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { ApiError } from "../../api/errors";
import { ValidacionRegistrada } from "./ValidacionRegistrada";

const mocks = vi.hoisted(() => ({ obtenerValidacion: vi.fn() }));

vi.mock("../../api/horarios", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/horarios")>()),
  obtenerValidacion: mocks.obtenerValidacion,
}));

const catalogos = {
  programas: [],
  asignaturas: [],
  coordinadores: [{ id: "c1", nombre: "Ana Pérez" }],
};

const validacion = {
  id: "v1",
  horarioId: "h1",
  programaId: "p1",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-09-01",
  fechaValidacion: "2026-10-10T08:00:00Z",
  observaciones: "Revisado",
};

describe("ValidacionRegistrada", () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it("muestra quién validó el horario y sus observaciones", async () => {
    mocks.obtenerValidacion.mockResolvedValue(validacion);
    render(<ValidacionRegistrada horarioId="h1" catalogos={catalogos} />);

    expect(await screen.findByText("Ana Pérez")).toBeInTheDocument();
    expect(screen.getByText("Revisado")).toBeInTheDocument();
    expect(screen.getByText("2026-09-01")).toBeInTheDocument();
  });

  it("indica cuando no hay observaciones", async () => {
    mocks.obtenerValidacion.mockResolvedValue({ ...validacion, observaciones: null });
    render(<ValidacionRegistrada horarioId="h1" catalogos={catalogos} />);

    expect(await screen.findByText("Sin observaciones")).toBeInTheDocument();
  });

  it("no muestra nada si el horario aún no tiene validación (404)", async () => {
    mocks.obtenerValidacion.mockRejectedValue(new ApiError(404));
    const { container } = render(<ValidacionRegistrada horarioId="h1" catalogos={catalogos} />);

    await vi.waitFor(() => expect(mocks.obtenerValidacion).toHaveBeenCalled());
    await screen.findByText("Cargando la validación…").catch(() => undefined);
    expect(container).toBeEmptyDOMElement();
  });

  it("muestra otros errores de la API", async () => {
    mocks.obtenerValidacion.mockRejectedValue(new ApiError(403));
    render(<ValidacionRegistrada horarioId="h1" catalogos={catalogos} />);

    expect(await screen.findByRole("alert")).toHaveTextContent("La operación no está permitida.");
  });
});
