import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { GestionSolicitudCambio } from "./GestionSolicitudCambio";

const mocks = vi.hoisted(() => ({
  aprobar: vi.fn(),
  cancelar: vi.fn(),
  revision: vi.fn(),
  rechazar: vi.fn(),
  get: vi.fn(),
  listarApoyo: vi.fn(),
  cambiarApoyo: vi.fn(),
}));

vi.mock("../../api/solicitudesCambio", async () => {
  const actual = await vi.importActual<typeof import("../../api/solicitudesCambio")>(
    "../../api/solicitudesCambio",
  );
  return {
    ...actual,
    aprobarSolicitudCambio: mocks.aprobar,
    cancelarSolicitudCambio: mocks.cancelar,
    ponerSolicitudEnRevision: mocks.revision,
    rechazarSolicitudCambio: mocks.rechazar,
    listarCoordinadoresApoyo: mocks.listarApoyo,
    cambiarApoyoSolicitud: mocks.cambiarApoyo,
  };
});
vi.mock("../../api/client", async () => {
  const actual = await vi.importActual<typeof import("../../api/client")>("../../api/client");
  return { ...actual, apiClient: { ...actual.apiClient, get: mocks.get } };
});

afterEach(() => vi.clearAllMocks());
beforeEach(() => {
  mocks.aprobar.mockResolvedValue({});
  mocks.cancelar.mockResolvedValue({});
  mocks.revision.mockResolvedValue({});
  mocks.rechazar.mockResolvedValue({});
  mocks.listarApoyo.mockResolvedValue([
    { id: "c2", nombre: "Laura Pérez", especialidad: "Matemáticas" },
  ]);
  mocks.cambiarApoyo.mockResolvedValue({});
  mocks.get.mockResolvedValue({
    items: [
      {
        id: "h2",
        programaId: "p1",
        periodoAcademico: "2026-2027",
        estado: "aprobado",
        cantTotalBloques: 18,
      },
    ],
    page: 1,
    pageSize: 100,
    totalItems: 1,
  });
});

const solicitud = {
  id: "s1",
  estudianteId: "e1",
  nombreEstudiante: "Ana Pérez",
  horarioOriginalId: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  fechaSolicitud: "2026-12-15T10:00:00Z",
  estado: "pendiente" as const,
  motivo: "Choque de horarios",
  coordinadorApoyo: null,
  fechaResolucion: null,
  resultado: null,
  horarioNuevoId: null,
  coordinadorResolutorId: null,
};

describe("acciones de solicitudes de cambio", () => {
  it.each([null, { id: "c1", nombre: "Ana" }])(
    "permite elegir o cambiar el apoyo de una solicitud activa",
    async (apoyo) => {
      const user = userEvent.setup();
      const onUpdated = vi.fn();
      render(
        <GestionSolicitudCambio
          solicitud={{ ...solicitud, estado: "enRevision", coordinadorApoyo: apoyo }}
          modo="estudiante"
          onUpdated={onUpdated}
        />,
      );
      await user.click(
        screen.getByRole("button", {
          name: apoyo ? "Cambiar coordinador de apoyo" : "Elegir coordinador de apoyo",
        }),
      );
      await user.selectOptions(await screen.findByLabelText("Selecciona un coordinador"), "c2");
      await user.click(screen.getByRole("button", { name: "Guardar apoyo" }));
      expect(mocks.listarApoyo).toHaveBeenCalledWith("h1", expect.any(AbortSignal));
      expect(mocks.cambiarApoyo).toHaveBeenCalledWith("s1", { coordinadorApoyoId: "c2" });
      expect(onUpdated).toHaveBeenCalledOnce();
    },
  );
  it("permite al coordinador iniciar la revisión", async () => {
    const user = userEvent.setup();
    const onUpdated = vi.fn();
    render(
      <GestionSolicitudCambio solicitud={solicitud} modo="coordinador" onUpdated={onUpdated} />,
    );
    await user.click(screen.getByRole("button", { name: "Iniciar revisión" }));
    expect(mocks.revision).toHaveBeenCalledWith("s1");
    expect(onUpdated).toHaveBeenCalledOnce();
  });

  it("aprueba con un horario del mismo programa y período", async () => {
    const user = userEvent.setup();
    const onUpdated = vi.fn();
    render(
      <GestionSolicitudCambio solicitud={solicitud} modo="coordinador" onUpdated={onUpdated} />,
    );
    await user.click(screen.getByRole("button", { name: "Aprobar" }));
    await user.selectOptions(await screen.findByLabelText("Horario nuevo"), "h2");
    await user.type(
      screen.getByLabelText("Resultado o indicaciones (opcional)"),
      "Cambio autorizado",
    );
    await user.click(screen.getByRole("button", { name: "Confirmar aprobación" }));
    expect(mocks.get).toHaveBeenCalledWith("/api/horarios", {
      query: {
        programaId: "p1",
        periodoAcademico: "2026-2027",
        estado: "aprobado",
        page: 1,
        pageSize: 100,
      },
      signal: expect.any(AbortSignal),
    });
    expect(mocks.aprobar).toHaveBeenCalledWith("s1", {
      horarioNuevoId: "h2",
      resultado: "Cambio autorizado",
    });
    expect(onUpdated).toHaveBeenCalledOnce();
  });

  it("exige un resultado antes de rechazar", async () => {
    const user = userEvent.setup();
    const onUpdated = vi.fn();
    render(
      <GestionSolicitudCambio solicitud={solicitud} modo="coordinador" onUpdated={onUpdated} />,
    );
    await user.click(screen.getByRole("button", { name: "Rechazar" }));
    expect(screen.getByRole("button", { name: "Confirmar rechazo" })).toBeDisabled();
    await user.type(screen.getByLabelText("Motivo del rechazo"), "No hay plazas disponibles");
    await user.click(screen.getByRole("button", { name: "Confirmar rechazo" }));
    expect(mocks.rechazar).toHaveBeenCalledWith("s1", { resultado: "No hay plazas disponibles" });
    expect(onUpdated).toHaveBeenCalledOnce();
  });

  it("exige el motivo al cancelar como coordinador", async () => {
    const user = userEvent.setup();
    const onUpdated = vi.fn();
    render(
      <GestionSolicitudCambio solicitud={solicitud} modo="coordinador" onUpdated={onUpdated} />,
    );
    await user.click(screen.getByRole("button", { name: "Cancelar como coordinador" }));
    await user.type(screen.getByLabelText("Motivo de cancelación"), "Duplicada");
    await user.click(screen.getByRole("button", { name: "Confirmar cancelación" }));
    expect(mocks.cancelar).toHaveBeenCalledWith("s1", { motivo: "Duplicada" });
    expect(onUpdated).toHaveBeenCalledOnce();
  });

  it("permite al estudiante confirmar la cancelación sin cuerpo", async () => {
    const user = userEvent.setup();
    const onUpdated = vi.fn();
    render(
      <GestionSolicitudCambio solicitud={solicitud} modo="estudiante" onUpdated={onUpdated} />,
    );
    await user.click(screen.getByRole("button", { name: "Cancelar solicitud" }));
    await user.click(screen.getByRole("button", { name: "Sí, cancelar solicitud" }));
    expect(mocks.cancelar).toHaveBeenCalledWith("s1");
    expect(onUpdated).toHaveBeenCalledOnce();
  });

  it("no muestra acciones para una solicitud concluida", () => {
    render(
      <GestionSolicitudCambio
        solicitud={{ ...solicitud, estado: "aprobada" as const }}
        modo="coordinador"
        onUpdated={vi.fn()}
      />,
    );
    expect(screen.queryByRole("button", { name: "Aprobar" })).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Cancelar como coordinador" }),
    ).not.toBeInTheDocument();
  });
});
