import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { DisponibilidadPage } from "./DisponibilidadPage";

const mocks = vi.hoisted(() => ({ aulas: vi.fn(), horarios: vi.fn(), permisos: vi.fn() }));
vi.mock("../../api/disponibilidad", () => ({
  consultarDisponibilidadAulas: mocks.aulas,
  consultarDisponibilidadHorarios: mocks.horarios,
}));
vi.mock("../permisosAulas", () => ({ usePermisosAulas: mocks.permisos }));

describe("DisponibilidadPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.permisos.mockReturnValue({ cargando: false, sinSesion: false, puedeConsultar: true });
    mocks.aulas.mockResolvedValue({
      items: [{ aulaId: "a", edificio: "Norte", capacidad: 30, ocupada: false, ocupaciones: [] }],
      page: 1,
      pageSize: 20,
      totalItems: 1,
    });
    mocks.horarios.mockResolvedValue({
      items: [
        {
          horarioId: "h",
          programaId: "p",
          programaNombre: "Informática",
          periodo: "período",
          estado: "GENERADO",
          clases: [],
        },
      ],
      page: 1,
      pageSize: 20,
      totalItems: 1,
    });
  });

  it("valida la franja y consulta aulas y horarios", async () => {
    const user = userEvent.setup();
    render(<DisponibilidadPage />);
    await user.click(screen.getByRole("button", { name: "Consultar" }));
    expect(screen.getByText("La fecha es obligatoria.")).toBeInTheDocument();
    expect(mocks.aulas).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText("Fecha"), "2026-09-14");
    await user.type(screen.getByLabelText("Hora de inicio"), "08:00");
    await user.type(screen.getByLabelText("Hora de fin"), "09:30");
    await user.click(screen.getByRole("button", { name: "Consultar" }));
    expect(await screen.findByText("Norte")).toBeInTheDocument();
    expect(mocks.aulas).toHaveBeenCalledWith(
      expect.objectContaining({ fecha: "2026-09-14", horaInicio: "08:00", horaFin: "09:30" }),
      { page: 1, pageSize: 20 },
      expect.any(AbortSignal),
    );
    await user.click(screen.getByRole("tab", { name: "Horarios" }));
    expect(await screen.findByText("Informática")).toBeInTheDocument();
    expect(within(screen.getByRole("table")).getByText("GENERADO")).toBeInTheDocument();
    expect(mocks.horarios).toHaveBeenCalled();
  });

  it("no consulta ni muestra el formulario sin sesión", () => {
    mocks.permisos.mockReturnValue({ cargando: false, sinSesion: true, puedeConsultar: false });
    render(<DisponibilidadPage />);
    expect(screen.queryByRole("button", { name: "Consultar" })).not.toBeInTheDocument();
    expect(mocks.aulas).not.toHaveBeenCalled();
  });
});
