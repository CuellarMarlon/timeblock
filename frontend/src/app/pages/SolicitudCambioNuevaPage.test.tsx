import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SolicitudCambioNuevaPage } from "./SolicitudCambioNuevaPage";

const mocks = vi.hoisted(() => ({
  sesion: vi.fn(),
  listarAsignaciones: vi.fn(),
  listarCoordinadores: vi.fn(),
  crear: vi.fn(),
}));

vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/asignaciones", () => ({
  listarAsignacionesEstudiante: mocks.listarAsignaciones,
}));
vi.mock("../../api/solicitudesCambio", () => ({
  crearSolicitudCambio: mocks.crear,
  listarCoordinadoresApoyo: mocks.listarCoordinadores,
}));

afterEach(() => vi.clearAllMocks());

function renderPage() {
  return render(
    <MemoryRouter>
      <SolicitudCambioNuevaPage />
    </MemoryRouter>,
  );
}

describe("pantalla de creación de solicitudes de cambio", () => {
  it("no consulta asignaciones cuando la sesión no pertenece a un estudiante", () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: {
        cuentaId: "cu1",
        usuario: "coord",
        rol: "coordinador",
        personaId: "c1",
        nombre: "Coordinador",
      },
    });
    renderPage();
    expect(
      screen.getByText("Esta pantalla está disponible únicamente para estudiantes."),
    ).toBeInTheDocument();
    expect(mocks.listarAsignaciones).not.toHaveBeenCalled();
  });

  it("muestra el formulario al estudiante y consulta sus asignaciones", async () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { cuentaId: "cu1", usuario: "ana", rol: "estudiante", personaId: "e1", nombre: "Ana" },
    });
    mocks.listarAsignaciones.mockResolvedValue({
      items: [
        {
          estudianteId: "e1",
          horarioId: "h1",
          programaId: "p1",
          periodoAcademico: "2026-2027",
          fechaAsignacion: "2026-08-01T00:00:00Z",
          fechaFinAsignacion: null,
          vigente: true,
        },
      ],
      page: 1,
      pageSize: 100,
      totalItems: 1,
    });
    mocks.listarCoordinadores.mockResolvedValue([]);
    renderPage();
    expect(
      await screen.findByRole("heading", { name: "Solicitar cambio de horario" }),
    ).toBeInTheDocument();
    expect(await screen.findByRole("option", { name: /2026-2027/ })).toBeInTheDocument();
    expect(mocks.listarAsignaciones).toHaveBeenCalledWith(
      "e1",
      true,
      { page: 1, pageSize: 100 },
      expect.any(AbortSignal),
    );
  });
});
