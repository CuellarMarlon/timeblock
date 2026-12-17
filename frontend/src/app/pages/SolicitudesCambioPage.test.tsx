import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { SolicitudesCambioPage } from "./SolicitudesCambioPage";

const mocks = vi.hoisted(() => ({ sesion: vi.fn(), listar: vi.fn(), obtener: vi.fn() }));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/asignaciones", () => ({
  obtenerMiHorario: vi.fn(async () => ({
    id: "h1",
    programaNombre: "Medicina",
    periodoAcademico: "2026-2027",
    clases: [],
  })),
}));
vi.mock("../../api/solicitudesCambio", async () => {
  const actual = await vi.importActual<typeof import("../../api/solicitudesCambio")>(
    "../../api/solicitudesCambio",
  );
  return { ...actual, listarMisSolicitudes: mocks.listar, obtenerSolicitudCambio: mocks.obtener };
});
afterEach(() => vi.clearAllMocks());

const solicitud = {
  id: "s1",
  estudianteId: "e1",
  nombreEstudiante: "Ana Pérez",
  horarioOriginalId: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  fechaSolicitud: "2026-12-15T10:00:00Z",
  estado: "enRevision" as const,
  motivo: "Choque con el horario de trabajo.",
  coordinadorApoyo: { id: "c1", nombre: "Luis Gómez" },
  fechaResolucion: null,
  resultado: null,
  horarioNuevoId: null,
  coordinadorResolutorId: null,
};
function preparar() {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: {
      cuentaId: "cu1",
      usuario: "ana",
      rol: "estudiante",
      personaId: "e1",
      nombre: "Ana Pérez",
    },
  });
  mocks.listar.mockResolvedValue({ items: [solicitud], page: 1, pageSize: 10, totalItems: 1 });
  mocks.obtener.mockResolvedValue(solicitud);
}
function renderPage() {
  return render(
    <MemoryRouter>
      <SolicitudesCambioPage />
    </MemoryRouter>,
  );
}

describe("pantalla de mis solicitudes de cambio", () => {
  it("muestra las solicitudes propias y permite filtrar por estado", async () => {
    preparar();
    renderPage();
    expect(await screen.findByText("Choque con el horario de trabajo.")).toBeInTheDocument();
    expect(screen.getAllByText("En revisión").length).toBeGreaterThan(0);
    fireEvent.change(screen.getByLabelText("Filtrar por estado"), {
      target: { value: "enRevision" },
    });
    expect(mocks.listar).toHaveBeenLastCalledWith(
      { estado: "enRevision", page: 1, pageSize: 10 },
      expect.any(AbortSignal),
    );
  });

  it("consulta y muestra el detalle de una solicitud", async () => {
    preparar();
    renderPage();
    const boton = await screen.findByRole("button", { name: "Ver detalle →" });
    fireEvent.click(boton);
    expect(await screen.findByText("Seguimiento y resultado")).toBeInTheDocument();
    expect(await screen.findByText("Luis Gómez")).toBeInTheDocument();
    expect(await screen.findByText("Medicina")).toBeInTheDocument();
    expect(mocks.obtener).toHaveBeenCalledWith("s1", expect.any(AbortSignal));
  });

  it("restringe la pantalla al perfil estudiante", () => {
    preparar();
    mocks.sesion.mockReturnValue({ status: "success", data: { rol: "coordinador" } });
    renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("únicamente para estudiantes");
    expect(mocks.listar).not.toHaveBeenCalled();
  });
});
