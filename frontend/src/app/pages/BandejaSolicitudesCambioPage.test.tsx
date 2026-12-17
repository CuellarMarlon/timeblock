import { afterEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen } from "@testing-library/react";
import { BandejaSolicitudesCambioPage } from "./BandejaSolicitudesCambioPage";

const mocks = vi.hoisted(() => ({ sesion: vi.fn(), listar: vi.fn(), obtener: vi.fn() }));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/program", () => ({
  obtenerPrograma: vi.fn(async () => ({ id: "p1", nombre: "Medicina", planEstudio: "Plan" })),
}));
vi.mock("../../api/solicitudesCambio", async () => {
  const actual = await vi.importActual<typeof import("../../api/solicitudesCambio")>(
    "../../api/solicitudesCambio",
  );
  return {
    ...actual,
    listarBandejaSolicitudes: mocks.listar,
    obtenerSolicitudCambio: mocks.obtener,
  };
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
  estado: "pendiente" as const,
  motivo: "Choque con el horario de trabajo.",
  coordinadorApoyo: { id: "c2", nombre: "Luis Gómez" },
  fechaResolucion: null,
  resultado: null,
  horarioNuevoId: null,
  coordinadorResolutorId: null,
};
function preparar(rol = "coordinador") {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { cuentaId: "cu1", usuario: "coord", rol, personaId: "c1", nombre: "Coordinador" },
  });
  mocks.listar.mockResolvedValue({ items: [solicitud], page: 1, pageSize: 10, totalItems: 1 });
  mocks.obtener.mockResolvedValue(solicitud);
}

describe("bandeja de solicitudes de cambio del coordinador", () => {
  it("muestra las solicitudes disponibles para el coordinador", async () => {
    preparar();
    render(<BandejaSolicitudesCambioPage />);
    expect(await screen.findByText("Ana Pérez")).toBeInTheDocument();
    expect(screen.getByText("Choque con el horario de trabajo.")).toBeInTheDocument();
    expect(mocks.listar).toHaveBeenCalledWith({ page: 1, pageSize: 10 }, expect.any(AbortSignal));
  });

  it("permite filtrar la bandeja por estado", async () => {
    preparar();
    render(<BandejaSolicitudesCambioPage />);
    await screen.findByText("Ana Pérez");
    fireEvent.change(screen.getByLabelText("Filtrar por estado"), {
      target: { value: "enRevision" },
    });
    expect(mocks.listar).toHaveBeenLastCalledWith(
      { estado: "enRevision", page: 1, pageSize: 10 },
      expect.any(AbortSignal),
    );
  });

  it("consulta y muestra el expediente de una solicitud", async () => {
    preparar();
    render(<BandejaSolicitudesCambioPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Revisar →" }));
    expect(await screen.findByText("Información para revisión")).toBeInTheDocument();
    expect(await screen.findByText("Luis Gómez")).toBeInTheDocument();
    expect(await screen.findByText("Medicina")).toBeInTheDocument();
    expect(mocks.obtener).toHaveBeenCalledWith("s1", expect.any(AbortSignal));
  });

  it("restringe el acceso y no consulta la bandeja para otros perfiles", () => {
    preparar("estudiante");
    render(<BandejaSolicitudesCambioPage />);
    expect(screen.getByRole("alert")).toHaveTextContent("únicamente para coordinadores");
    expect(mocks.listar).not.toHaveBeenCalled();
  });
});
